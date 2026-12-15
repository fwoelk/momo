#!/usr/bin/env bash
# Runs tools/test-summary.py on a JUnit report and on a status file to verify that a run of zero tests is an error.
#   tools/test/test-summary-test.sh
set -euo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(mktemp -d)
trap 'rm -rf "$scratch"' EXIT

pass=0 fail=0
assert() {
    local name=$1; shift
    if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi
}
exits() { local want=$1; shift; local got=0; "$@" > "$scratch/out" 2>&1 || got=$?; [ "$got" -eq "$want" ]; }

echo '<testsuites><testsuite><testcase classname="A" name="b"/></testsuite></testsuites>' > "$scratch/one.xml"
echo '<testsuites><testsuite></testsuite></testsuites>' > "$scratch/none.xml"
echo '{"status": "completed", "summary": {"total": 3, "passed": 3, "failed": 0}, "results": []}' > "$scratch/three.json"
echo '{"status": "completed", "summary": {"total": 0, "passed": 0, "failed": 0}, "results": []}' > "$scratch/zero.json"

assert "a report with a test passes"           exits 0 python3 "$repo/tools/test-summary.py" "$scratch/one.xml"
assert "a report without a test fails"         exits 1 python3 "$repo/tools/test-summary.py" "$scratch/none.xml"
assert "a status file with tests passes"       exits 0 python3 "$repo/tools/test-summary.py" "$scratch/three.json"
assert "a status file without a test fails"    exits 1 python3 "$repo/tools/test-summary.py" "$scratch/zero.json"
assert "the message says that no test ran"     grep -q "No test ran" "$scratch/out"

# --run stops with the compile errors instead of waiting for a run that never starts.
mkdir "$scratch/bin"
cat > "$scratch/bin/unity" <<SH
#!/usr/bin/env bash
case "\$*" in
    *"editor status"*) echo '{"status": "ready"}' ;;
    *recompile_status*) echo '{"status": "completed", "failed": true, "errors": ["Assets/A.cs(3,1): error CS1002: ; expected"], "compilationFailed": true}' ;;
esac
SH
chmod +x "$scratch/bin/unity"
assert "--run with compile errors fails"       exits 1 env PATH="$scratch/bin:$PATH" python3 "$repo/tools/test-summary.py" --run
assert "the message names the compile error"   grep -q "error CS1002" "$scratch/out"

# A run that never ends: the message names the way out, too.
cat > "$scratch/bin/unity" <<SH
#!/usr/bin/env bash
case "\$*" in
    *"editor status"*) echo '{"status": "ready"}' ;;
    *recompile_status*) echo '{"status": "completed"}' ;;
    *"test status"*) echo '{"status": "running"}' ;;
esac
SH
python3 - "$repo/tools/test-summary.py" > "$scratch/fast.py" <<'PY'
import sys
print(open(sys.argv[1]).read().replace("import time\n", "import time\ntime.sleep = lambda _: None\n").replace("(180 if", "(4 if"))
PY
printf '#!/usr/bin/env bash\nexit 0\n' > "$scratch/bin/pgrep"; chmod +x "$scratch/bin/pgrep"
assert "a run that does not end fails"         exits 1 env PATH="$scratch/bin:$PATH" python3 "$scratch/fast.py" --run SomeTests
assert "its message names agent-editor stop"   grep -q "not over after 4 seconds.*tools/agent-editor.sh stop" "$scratch/out"
rm "$scratch/bin/pgrep"

# An Editor that does not answer: the message names the way out of a hung headless Editor.
printf '#!/usr/bin/env bash\n' > "$scratch/bin/unity"
assert "a summary without an Editor fails"     exits 1 env PATH="$scratch/bin:$PATH" python3 "$repo/tools/test-summary.py"
assert "the message names agent-editor stop"   grep -q "tools/agent-editor.sh stop" "$scratch/out"

echo "$pass passed, $fail failed"
[ "$fail" -eq 0 ]
