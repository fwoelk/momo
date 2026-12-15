#!/usr/bin/env bash
# Sources tools/openclaw-server-ssh.sh in a fake copy of the repo: the environment variable wins over
# UserSettings/OpenClawGatewaySsh.txt, the file is read when the variable is empty, $OPENCLAW_HOME follows the user of the
# target, and with neither the sourcing script stops with a message that names both (#324, ADR 0030).
#   tools/test/openclaw-server-ssh-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
fake=$(mktemp -d); trap 'rm -rf "$fake"' EXIT
mkdir -p "$fake/tools" "$fake/UserSettings"
cp "$repo/tools/openclaw-server-ssh.sh" "$fake/tools/"
printf '#!/usr/bin/env bash\nsource "$(dirname "${BASH_SOURCE[0]}")/tools/openclaw-server-ssh.sh"\necho "$OPENCLAW_GATEWAY_SSH $OPENCLAW_HOME"\n' > "$fake/caller.sh"
chmod +x "$fake/caller.sh"

pass=0 fail=0
# check <name> <expected exit> <expected stdout> <expected stderr regex> <file content or -> [VAR=value ...]
check() {
    local name=$1 code=$2 want=$3 re=$4 file=$5; shift 5
    rm -f "$fake/UserSettings/OpenClawGatewaySsh.txt"
    [ "$file" = - ] || printf '%s\n' "$file" > "$fake/UserSettings/OpenClawGatewaySsh.txt"
    local out err; out=$(env -u OPENCLAW_GATEWAY_SSH "$@" "$fake/caller.sh" 2>"$fake/err"); local got=$?
    err=$(cat "$fake/err")
    if [ $got = "$code" ] && [ "$out" = "$want" ] && grep -Eq -- "$re" <<<"$err"; then pass=$((pass+1)); echo "ok   $name"
    else fail=$((fail+1)); echo "FAIL: $name (exit $got, stdout '$out')"; echo "$err" | sed 's/^/    /'; fi
}

check "the variable is used"              0 "me@host-a /home/me"   '^$' - OPENCLAW_GATEWAY_SSH=me@host-a
check "the variable wins over the file"   0 "me@host-a /home/me"   '^$' "file@host-b" OPENCLAW_GATEWAY_SSH=me@host-a
check "the file is read without variable" 0 "file@host-b /home/file" '^$' "file@host-b"
check "an empty variable falls to file"   0 "file@host-b /home/file" '^$' "file@host-b" OPENCLAW_GATEWAY_SSH=
check "neither is set"                    1 ""                     'OPENCLAW_GATEWAY_SSH.*OpenClawGatewaySsh\.txt' -
check "an empty file counts as unset"     1 ""                     'OPENCLAW_GATEWAY_SSH' ""
# A port: user@host:port, passed to ssh as ssh://user@host:port (OpenSSH takes that as a destination).
check "a port becomes an ssh:// destination" 0 "ssh://me@127.0.0.1:2222 /home/me" '^$' "me@127.0.0.1:2222"
check "... also from the variable"        0 "ssh://me@gw.example:22 /home/me" '^$' - OPENCLAW_GATEWAY_SSH=me@gw.example:22
check "an ssh:// target stays as it is"   0 "ssh://me@host-a:2200 /home/me" '^$' - OPENCLAW_GATEWAY_SSH=ssh://me@host-a:2200
check "a target without user is refused, naming the form" 1 "" 'user@host\[:port\]' "host-a"
check "a port that is no number is refused" 1 "" 'user@host\[:port\]' "me@host-a:ssh"

echo "$pass passed, $fail failed"; [ "$fail" = 0 ]
