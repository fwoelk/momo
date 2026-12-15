#!/usr/bin/env bash
# Runs .claude/test-run-guard.py on tool calls to verify which it stops.
#   tools/test/test-run-guard-test.sh
set -uo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)
pass=0 fail=0
# guard <expect: stopped|allowed> <name>, the Bash command on stdin
guard() {
    local expect=$1 name=$2 out got
    out=$(python3 -c 'import json,sys; print(json.dumps({"tool_name": "Bash", "tool_input": {"command": sys.stdin.read()}}))' |
        python3 "$repo/.claude/test-run-guard.py" 2>&1)
    got=$?
    if { [ "$expect" = stopped ] && [ $got = 2 ] && [[ "$out" == *tools/test-headless.sh* ]]; } ||
        { [ "$expect" = allowed ] && [ $got = 0 ] && [ -z "$out" ]; }; then
        pass=$((pass+1)); echo "ok   $name"
    else
        fail=$((fail+1)); echo "FAIL: $name (expected $expect, exit code $got)"
    fi
}
guard stopped "test run"                        <<< 'unity command test run --mode playmode'
guard stopped "test status, options in between" <<< 'cd /r && unity command --project-path "$PWD" --result-only test status'
guard stopped "a wait loop"                     <<< 'until s=$(unity command test status --project-path "$PWD" --result-only); do sleep 5; done'
guard stopped "a Python script in the command"  <<< "python3 - <<'PY'
subprocess.run(['unity','command','test','status','--project-path',wt])
PY"
guard stopped "after a grep in the same line"   <<< 'grep -n x a.txt; unity command test status'
guard stopped "after a commit"                  <<< 'git commit -m x && unity command test run'
guard stopped "after a glab call"               <<< 'glab issue view 3; unity command test status'
guard stopped "over two lines"                  <<< 'unity command \
  test status'
guard stopped "options before the group"        <<< 'unity --project-path "/a/My Project" command test run'
guard stopped "inside a quoted substitution"    <<< 'echo "$(unity command test status)"'
guard stopped "after a heredoc"                 <<< "cat > a.txt <<'EOF'
it's text
EOF
unity command test run"
guard allowed "a grep with an alternative"      <<< 'grep -rnE "wait|unity command test status" docs'
guard allowed "a search in the history"         <<< 'git log -S"unity command test run"'
guard allowed "a heredoc that writes a doc"     <<< "cat > a.md <<'EOF'
unity command test run
EOF
glab mr update 3"
guard allowed "many options"                    <<< "unity command $(printf -- '--a %.0s' {1..40})"
guard allowed "test cancel"                     <<< 'unity command test cancel --project-path "$PWD"'
guard allowed "another unity command"           <<< 'unity command editor status --result-only'
guard allowed "the repo's scripts"              <<< 'tools/test-headless.sh --filter A; python3 tools/test-summary.py --run A'
guard allowed "a grep for the command"          <<< 'grep -rn "unity command test status" docs'
guard allowed "a commit message about it"       <<< 'git commit -m "Stop unity command test status"'
guard allowed "a glab note about it"            <<< 'glab issue note 3 --message "unity command test run hangs"'
echo "$pass passed, $fail failed"
[ $fail = 0 ]
