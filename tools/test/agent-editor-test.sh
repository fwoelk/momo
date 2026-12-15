#!/usr/bin/env bash
# Runs tools/agent-editor.sh against a fake `unity` command and dummy processes.
#   tools/test/agent-editor-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
fake=$(mktemp -d); trap 'rm -rf "$fake"; kill $dummy 2>/dev/null' EXIT
dummy=
export AGENT_EDITOR_POLL=0.1 AGENT_EDITOR_SETTLE=0.1

# unity: `script recompile` ok; `script recompile_status` says "compiling" once, then the content of $fake/result; `editor status` is ready.
cat > "$fake/unity" <<SH
#!/usr/bin/env bash
case "\$2" in
    command) ;;
esac
case "\$*" in
    *recompile_status*) if [ -f "$fake/seen" ]; then cat "$fake/result"; else touch "$fake/seen"; echo '{"status": "compiling"}'; fi ;;
    *"editor status"*) echo '{"status": "ready"}' ;;
    *AssetDatabase.Refresh*) touch "$fake/refreshed"; echo '"ok"' ;;
    *recompile*) ;;
esac
SH
chmod +x "$fake/unity"

pass=0 fail=0
expect() { # expect <name> <exit code> <output text> <actual exit> <actual output>
    if [ "$4" = "$2" ] && grep -qF -- "$3" <<<"$5"; then pass=$((pass+1)); echo "ok   $1"; else fail=$((fail+1)); echo "FAIL: $1 (exit $4, wanted $2 with: $3; got: $5)"; fi
}

rm -f "$fake/seen"; echo '{"status": "completed", "failed": false, "errors": []}' > "$fake/result"
out=$(PATH="$fake:$PATH" "$repo/tools/agent-editor.sh" recompile 2>&1); expect "recompile waits for the end and reports success" 0 "Compiled." $? "$out"

rm -f "$fake/seen"; echo '{"status": "idle", "failed": false, "errors": []}' > "$fake/result"
out=$(PATH="$fake:$PATH" "$repo/tools/agent-editor.sh" recompile 2>&1); expect "recompile without changes (idle) reports success" 0 "Compiled." $? "$out"

rm -f "$fake/seen"; echo '{"status": "up_to_date", "failed": false, "errors": [], "compilationFailed": false}' > "$fake/result"
out=$(PATH="$fake:$PATH" "$repo/tools/agent-editor.sh" recompile 2>&1); expect "recompile of an Editor that is up to date reports success" 0 "Compiled." $? "$out"

rm -f "$fake/seen"; echo '{"status": "completed", "failed": true, "errors": ["Assets/A.cs(3,1): error CS1002: ; expected"], "compilationFailed": true}' > "$fake/result"
out=$(PATH="$fake:$PATH" "$repo/tools/agent-editor.sh" recompile 2>&1); expect "recompile prints the compile errors and fails" 1 "error CS1002" $? "$out"

rm -f "$fake/seen" "$fake/refreshed"; echo '{"status": "completed", "failed": false, "errors": []}' > "$fake/result"
PATH="$fake:$PATH" "$repo/tools/agent-editor.sh" recompile > /dev/null 2>&1
[ -f "$fake/refreshed" ] && { pass=$((pass+1)); echo "ok   recompile imports changed UXML and USS first"; } || { fail=$((fail+1)); echo "FAIL: recompile did not refresh the assets"; }

rm -f "$fake/seen"; echo '{"status": "compiling"}' > "$fake/result"
out=$(PATH="$fake:$PATH" "$repo/tools/agent-editor.sh" recompile 2>&1); expect "a recompile that does not finish names its last status and the way out" 1 'last status: {"status": "compiling"}). If the Editor hangs: tools/agent-editor.sh stop' $? "$out"

# stop: only an Editor started by the script (-batchmode -projectPath <this folder>) is stopped.
# stop also stops the asset import workers of the Editor, which survive it with launchd as their parent.
perl -e 'sleep 60' -- -batchmode -projectPath "$repo" -logFile /dev/null &
own=$!
perl -e 'sleep 60' -- -adb2 -batchMode -name AssetImportWorkerHW0 -projectPath "$repo" -parentPid $own &
worker=$!; dummy="$own $worker"
"$repo/tools/agent-editor.sh" stop > /dev/null 2>&1; sleep 0.5
kill -0 $worker 2>/dev/null && { fail=$((fail+1)); echo "FAIL: the import worker still runs"; kill $worker; } || { pass=$((pass+1)); echo "ok   stop ends the import worker too"; }

perl -e 'sleep 60' -- -projectpath "$repo" -acceptSoftwareTerms &
hub=$!; dummy=$hub
out=$("$repo/tools/agent-editor.sh" stop 2>&1); expect "stop leaves an Editor that Unity Hub started" 0 "not started by this script" $? "$out"
kill -0 $hub 2>/dev/null && { pass=$((pass+1)); echo "ok   the Hub Editor still runs"; } || { fail=$((fail+1)); echo "FAIL: the Hub Editor was killed"; }

perl -e 'sleep 60' -- -batchmode -projectPath "$repo" -logFile /dev/null &
own=$!; dummy="$hub $own"
out=$("$repo/tools/agent-editor.sh" stop 2>&1); expect "stop stops the Editor it started" 0 "Stopped (PID $own)" $? "$out"

perl -e 'sleep 60' -- -projectpath "$repo" &
dummy="$dummy $!"
out=$("$repo/tools/agent-editor.sh" start 2>&1); expect "start refuses while an Editor holds the project" 1 "open already" $? "$out"
echo "$pass passed, $fail failed"
[ $fail = 0 ]
