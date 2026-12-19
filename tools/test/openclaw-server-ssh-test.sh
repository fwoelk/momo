#!/usr/bin/env bash
# Sources tools/openclaw-server-ssh.sh in a fake copy of the repo: the environment variable wins over
# UserSettings/OpenClawSsh.txt, the file is read when the variable is empty, $OPENCLAW_HOME follows the user of the
# target, and with neither the sourcing script stops with a message that names both (#324, ADR 0030).
#   tools/test/openclaw-server-ssh-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
fake=$(mktemp -d); trap 'rm -rf "$fake"' EXIT
mkdir -p "$fake/tools" "$fake/UserSettings"
cp "$repo/tools/openclaw-server-ssh.sh" "$fake/tools/"
[ ! -f "$repo/tools/xrclaw-paths.sh" ] || cp "$repo/tools/xrclaw-paths.sh" "$fake/tools/"
printf '#!/usr/bin/env bash\nsource "$(dirname "${BASH_SOURCE[0]}")/tools/openclaw-server-ssh.sh"\necho "$OPENCLAW_SSH $OPENCLAW_HOME"\n' > "$fake/caller.sh"
chmod +x "$fake/caller.sh"

pass=0 fail=0
# check <name> <expected exit> <expected stdout> <expected stderr regex> <file content or -> [VAR=value ...]
check() {
    local name=$1 code=$2 want=$3 re=$4 file=$5; shift 5
    rm -f "$fake/UserSettings/OpenClawSsh.txt"
    [ "$file" = - ] || printf '%s\n' "$file" > "$fake/UserSettings/OpenClawSsh.txt"
    local out err; out=$(env -u OPENCLAW_SSH "$@" "$fake/caller.sh" 2>"$fake/err"); local got=$?
    err=$(cat "$fake/err")
    if [ $got = "$code" ] && [ "$out" = "$want" ] && grep -Eq -- "$re" <<<"$err"; then pass=$((pass+1)); echo "ok   $name"
    else fail=$((fail+1)); echo "FAIL: $name (exit $got, stdout '$out')"; echo "$err" | sed 's/^/    /'; fi
}

check "the variable is used"              0 "me@host-a /home/me"   '^$' - OPENCLAW_SSH=me@host-a
check "the variable wins over the file"   0 "me@host-a /home/me"   '^$' "file@host-b" OPENCLAW_SSH=me@host-a
check "the file is read without variable" 0 "file@host-b /home/file" '^$' "file@host-b"
check "an empty variable falls to file"   0 "file@host-b /home/file" '^$' "file@host-b" OPENCLAW_SSH=
check "neither is set"                    1 ""                     'OPENCLAW_SSH.*OpenClawSsh\.txt' -
check "an empty file counts as unset"     1 ""                     'OPENCLAW_SSH' ""
# A port: user@host:port, passed to ssh as ssh://user@host:port (OpenSSH takes that as a destination).
check "a port becomes an ssh:// destination" 0 "ssh://me@127.0.0.1:2222 /home/me" '^$' "me@127.0.0.1:2222"
check "... also from the variable"        0 "ssh://me@gw.example:22 /home/me" '^$' - OPENCLAW_SSH=me@gw.example:22
check "an ssh:// target stays as it is"   0 "ssh://me@host-a:2200 /home/me" '^$' - OPENCLAW_SSH=ssh://me@host-a:2200
check "a target without user is refused, naming the form" 1 "" 'user@host\[:port\]' "host-a"
check "a port that is no number is refused" 1 "" 'user@host\[:port\]' "me@host-a:ssh"

# Machine-wide installed copy reads $XRCLAW_SYSTEM_DIR/config/OpenClawSsh.txt (#437).
sys="$fake/sys"
mkdir -p "$sys/server/tools" "$sys/config"
cp "$repo/tools/openclaw-server-ssh.sh" "$sys/server/tools/"
[ ! -f "$repo/tools/xrclaw-paths.sh" ] || cp "$repo/tools/xrclaw-paths.sh" "$sys/server/tools/"
printf '#!/usr/bin/env bash\nsource "$(dirname "${BASH_SOURCE[0]}")/tools/openclaw-server-ssh.sh"\necho "$OPENCLAW_SSH $OPENCLAW_HOME"\n' > "$sys/server/caller.sh"
chmod +x "$sys/server/caller.sh"
printf 'inst@vm.local\n' > "$sys/config/OpenClawSsh.txt"
out=$(env -u OPENCLAW_SSH XRCLAW_SYSTEM_DIR="$sys" "$sys/server/caller.sh" 2>"$fake/err"); got=$?
if [ $got = 0 ] && [ "$out" = "inst@vm.local /home/inst" ]; then pass=$((pass+1)); echo "ok   installed copy reads config/OpenClawSsh.txt"
else fail=$((fail+1)); echo "FAIL: installed copy reads config/OpenClawSsh.txt (exit $got, stdout '$out')"; fi

# Dev checkout stays isolated even when XRCLAW_SYSTEM_DIR has config/OpenClawSsh.txt.
printf 'dev@host.local\n' > "$fake/UserSettings/OpenClawSsh.txt"
out=$(env -u OPENCLAW_SSH XRCLAW_SYSTEM_DIR="$sys" "$fake/caller.sh" 2>"$fake/err"); got=$?
if [ $got = 0 ] && [ "$out" = "dev@host.local /home/dev" ]; then pass=$((pass+1)); echo "ok   dev checkout ignores machine-wide config"
else fail=$((fail+1)); echo "FAIL: dev checkout ignores machine-wide config (exit $got, stdout '$out')"; fi

echo "$pass passed, $fail failed"; [ "$fail" = 0 ]
