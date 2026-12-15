#!/usr/bin/env bash
# Runs tools/capture-window.sh against a fake `unity` command: it goes offline before Play mode and writes one PNG per shot.
#   tools/test/capture-window-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
fake=$(mktemp -d); trap 'rm -rf "$fake"' EXIT
export CAPTURE_SETTLE=0 CAPTURE_TRIES=2

# unity: every call is appended to $fake/calls; `script eval` answers "offline", "found" or "ok" as the code asks; `capture game_view`
# returns a one-pixel PNG.
cat > "$fake/unity" <<SH
#!/usr/bin/env bash
echo "\$*" >> "$fake/calls"
case "\$*" in
    *"capture game_view"*) echo '{"base64": "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg=="}' ;;
    *OpenClawClient*) echo '"offline"' ;;
    *'"found"'*) [ -f "$fake/nowindow" ] && echo '"no"' || echo '"found"' ;;
    *fail*) echo '"error"' ;;
    *"script eval"*) echo '"ok"' ;;
esac
SH
chmod +x "$fake/unity"

pass=0 fail=0
expect() { # expect <name> <exit code> <output text> <actual exit> <actual output>
    if [ "$4" = "$2" ] && grep -qF -- "$3" <<<"$5"; then pass=$((pass+1)); echo "ok   $1"; else fail=$((fail+1)); echo "FAIL: $1 (exit $4, wanted $2 with: $3; got: $5)"; fi
}

out=$(PATH="$fake:$PATH" "$repo/tools/capture-window.sh" ChatWindow "$fake/shots" 'one=return "ok";' 'two=c.Mode = InteractionMode.Text; return "ok";' 2>&1)
expect "two shots write two PNGs" 0 "$fake/shots/two.png" $? "$out"
[ -s "$fake/shots/one.png" ] && [ -s "$fake/shots/two.png" ] && { pass=$((pass+1)); echo "ok   the PNGs are written"; } || { fail=$((fail+1)); echo "FAIL: PNGs missing"; }
offline=$(grep -n "OpenClawClient" "$fake/calls" | head -1 | cut -d: -f1); play=$(grep -n "playmode start" "$fake/calls" | cut -d: -f1)
[ -n "$offline" ] && [ "$offline" -lt "$play" ] \
    && { pass=$((pass+1)); echo "ok   the gateway client is turned off before Play mode"; } || { fail=$((fail+1)); echo "FAIL: not offline before Play mode"; }
grep -q "playmode stop" "$fake/calls" && { pass=$((pass+1)); echo "ok   Play mode is stopped afterwards"; } || { fail=$((fail+1)); echo "FAIL: Play mode not stopped"; }

rm -f "$fake/calls"
out=$(PATH="$fake:$PATH" "$repo/tools/capture-window.sh" ChatWindow "$fake/shots" 'bad=fail' 2>&1)
expect "a shot whose code fails is named" 1 'bad: the code did not return "ok"' $? "$out"

touch "$fake/nowindow"
out=$(PATH="$fake:$PATH" "$repo/tools/capture-window.sh" NoSuchWindow "$fake/shots" 'one=return "ok";' 2>&1)
expect "a missing window is named" 1 "No window named NoSuchWindow" $? "$out"

out=$(PATH="$fake:$PATH" "$repo/tools/capture-window.sh" ChatWindow "$fake/shots" 'no-code' 2>&1)
expect "a shot without code is refused" 2 "<name>=<C# code>" $? "$out"

echo "$pass passed, $fail failed"
[ "$fail" -eq 0 ]
