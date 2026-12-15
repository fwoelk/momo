#!/usr/bin/env bash
# Runs tools/test-headless.sh with a fake `unity` to verify the folder it creates, the summary it prints and its exit codes.
#   tools/test/test-headless-test.sh
set -euo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(mktemp -d)
trap 'rm -rf "$scratch"' EXIT
project="$scratch/project"
mkdir -p "$project" "$scratch/bin"

pass=0 fail=0
assert() {
    local name=$1; shift
    if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi
}
exits() { local want=$1; shift; local got=0; "$@" > "$scratch/out" 2>&1 || got=$?; [ "$got" -eq "$want" ]; }

# `unity test <project> ... --output <file>` does what $scratch/mode says: pass (one test passes), fail (one fails, exit 6),
# refused (no report, exit 1). It fails when the folder of the report does not exist, as the real one does.
cat > "$scratch/bin/unity" <<EOS
#!/usr/bin/env bash
printf '%s\n' "\$*" > "$scratch/args"
while [ \$# -gt 0 ]; do [ "\$1" = --output ] && out=\$2; shift; done
[ -d "\$(dirname "\$out")" ] || { echo "no folder"; exit 2; }
case "\$(cat "$scratch/mode")" in
    pass) echo '<testsuites><testsuite><testcase classname="A" name="b"/></testsuite></testsuites>' > "\$out" ;;
    fail) echo '<testsuites><testsuite><testcase classname="A" name="b"><failure message="boom"/></testcase></testsuite></testsuites>' > "\$out"; exit 6 ;;
    refused) echo "Another Editor has the project open."; exit 1 ;;
    hang) touch "$scratch/started"; exec sleep 30 ;;
esac
EOS
chmod +x "$scratch/bin/unity"
# Fake `curl` fails (exit 7) for the ports listed in $scratch/down, as when the tunnel or a server is down; fake `dotnet`
# records its arguments.
cat > "$scratch/bin/curl" <<EOS
#!/usr/bin/env bash
for port in \$(cat "$scratch/down" 2>/dev/null); do case "\$*" in *":\$port/"*) exit 7 ;; esac; done
EOS
cat > "$scratch/bin/dotnet" <<EOS
#!/usr/bin/env bash
printf '%s\n' "\$*" >> "$scratch/dotnet-args"
EOS
chmod +x "$scratch/bin/curl" "$scratch/bin/dotnet"
export PATH="$scratch/bin:$PATH"
run() { "$repo/tools/test-headless.sh" "$project"; }

echo pass > "$scratch/mode"
assert "all tests pass: exit 0, and Temp/ is created"       exits 0 run
assert "... and the summary shows the count"                grep -q "'Passed': 1" "$scratch/out"

echo fail > "$scratch/mode"
assert "a test fails: exit 6"                               exits 6 run
assert "... and the summary names it"                       grep -q "A.b: Failed" "$scratch/out"

# The report of the last run is still there when the next run is refused; it must not be summarized as this run's.
echo refused > "$scratch/mode"
assert "the run is refused: exit 1"                         exits 1 run
assert "... without summarizing the old report"             bash -c "! grep -q 'Failed' '$scratch/out' && grep -q 'left no report' '$scratch/out'"

echo pass > "$scratch/mode"
assert "--filter forwards to unity test"                    exits 0 "$repo/tools/test-headless.sh" --filter WorkspaceItemTests "$project"
assert "... passing --filter WorkspaceItemTests"            grep -q -- "--filter WorkspaceItemTests" "$scratch/args"

# Preflight: services that do not answer are named on the last line, and the exit code stays that of the tests.
echo pass > "$scratch/mode"
: > "$scratch/down"
assert "services up: exit 0"                                exits 0 run
assert "... and no unreachable line"                        bash -c "! grep -q 'unreachable:' '$scratch/out'"
echo "18789 8100" > "$scratch/down"
assert "services down: the exit code stays 0"               exits 0 run
assert "... the last line names both"                       bash -c "tail -1 '$scratch/out' | grep -qx 'unreachable: OpenClaw Server tunnel, TTS server; tests that need them may time out'"
echo 18789 > "$scratch/down"
assert "only the OpenClaw Server tunnel down: exit 0"                      exits 0 run
assert "... the last line names the OpenClaw Server tunnel only"           bash -c "tail -1 '$scratch/out' | grep -qx 'unreachable: OpenClaw Server tunnel; tests that need them may time out'"
echo fail > "$scratch/mode"
assert "services down and a test fails: exit 6"             exits 6 run
assert "... the line is printed after the failure"          bash -c "tail -1 '$scratch/out' | grep -q 'unreachable: OpenClaw Server tunnel;'"
echo refused > "$scratch/mode"
assert "services down and no report: exit 1"                exits 1 run
assert "... the line is printed too"                        bash -c "tail -1 '$scratch/out' | grep -q 'unreachable: OpenClaw Server tunnel;'"

# Build servers: shut down after the run, unless XRCLAW_KEEP_BUILD_SERVERS is set.
echo pass > "$scratch/mode"; : > "$scratch/down"; rm -f "$scratch/dotnet-args"
assert "the run shuts down the build servers"               exits 0 run
assert "... with dotnet build-server shutdown"              grep -qx "build-server shutdown" "$scratch/dotnet-args"
rm -f "$scratch/dotnet-args"
assert "XRCLAW_KEEP_BUILD_SERVERS leaves them"              exits 0 env XRCLAW_KEEP_BUILD_SERVERS=1 "$repo/tools/test-headless.sh" "$project"
assert "... dotnet is not called"                           test ! -e "$scratch/dotnet-args"

# A TERM during the run still shuts down the build servers and prints the unreachable line (Ctrl-C reaches unity too, so
# the test kills the fake unity as well).
echo hang > "$scratch/mode"; echo 18789 > "$scratch/down"; rm -f "$scratch/dotnet-args" "$scratch/started"
"$repo/tools/test-headless.sh" "$project" > "$scratch/out" 2>&1 &
pid=$!
until [ -e "$scratch/started" ]; do sleep 0.1; done
kill -TERM "$pid"; pkill -P "$pid" || true
got=0; wait "$pid" || got=$?
assert "TERM: exit code 143"                                test "$got" -eq 143
assert "... the build servers are shut down"                grep -qx "build-server shutdown" "$scratch/dotnet-args"
assert "... the unreachable line is printed"                grep -q "unreachable: OpenClaw Server tunnel;" "$scratch/out"

echo "$pass passed, $fail failed"
[ "$fail" -eq 0 ]
