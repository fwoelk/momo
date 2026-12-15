#!/usr/bin/env bash
# Runs tools/wait-for-editor.sh with a fake `unity` to verify when it stops waiting.
#   tools/test/wait-for-editor-test.sh
set -euo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
scratch=$(mktemp -d)
project="$scratch/project"
mkdir -p "$project/Logs" "$scratch/bin"
cleanup() { pkill -f "fake-editor $project" 2>/dev/null || true; rm -rf "$scratch"; }
trap cleanup EXIT

pass=0 fail=0
assert() {
    local name=$1; shift
    if "$@"; then pass=$((pass+1)); echo "ok   $name"; else fail=$((fail+1)); echo "FAIL: $name"; fi
}
exits() { local want=$1; shift; local got=0; "$@" > "$scratch/out" 2>&1 || got=$?; [ "$got" -eq "$want" ]; }

# `unity command editor status` says what the file $scratch/status holds.
cat > "$scratch/bin/unity" <<EOS
#!/usr/bin/env bash
cat "$scratch/status"
EOS
chmod +x "$scratch/bin/unity"
export PATH="$scratch/bin:$PATH"
wait_for() { "$repo/tools/wait-for-editor.sh" "$project" "$@"; }

start_editor() { (exec -a "fake-editor $project -batchmode -projectPath $project" sleep 60 &) ; sleep 0.3; }

echo '"status": "ready",' > "$scratch/status"
assert "ready: stops with 0"                    exits 0 wait_for 5

echo '' > "$scratch/status"
assert "no Editor process: stops with 1"        exits 1 wait_for 5
assert "... and says the Editor is gone"        grep -q "is gone" "$scratch/out"

# An Editor of a project whose folder name starts with this one's is not this project's Editor.
(exec -a "fake-editor $project-other -batchmode -projectPath $project-other" sleep 60 &) ; sleep 0.3
assert "Editor of a similarly named project: stops with 1" exits 1 wait_for 5

start_editor
echo "warning CS0414: a field is assigned but its value is never used" > "$project/Logs/agent-editor.log"
assert "a compiler warning does not stop the wait: stops with 2" exits 2 wait_for 2
echo "Assets/Tests/A.cs(5,14): error CS0101: The namespace already contains a definition" > "$project/Logs/agent-editor.log"
assert "compile error in the log: stops with 1" exits 1 wait_for 5
assert "... and shows the error"                grep -q "error CS0101" "$scratch/out"

echo "ExecuteCommandByName: No command named 'editor status' is available. Available: [set_player_settings, scene_save]" > "$project/Logs/agent-editor.log"
assert "an unknown command in the log: stops with 1"       exits 1 wait_for 5
assert "... and names the command"                          grep -q "No command named 'editor status'" "$scratch/out"
assert "... without the list of available commands"         bash -c "! grep -q 'set_player_settings' '$scratch/out'"

: > "$project/Logs/agent-editor.log"
assert "never ready: stops with 2 at the limit" exits 2 wait_for 2

echo "$pass passed, $fail failed"
[ "$fail" -eq 0 ]
