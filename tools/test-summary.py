#!/usr/bin/env python3
"""Runs or summarizes the PlayMode tests of the open Unity Editor.

With --run, starts a PlayMode run through the Unity CLI (all tests, one suite, or the tests matching a name filter),
waits until it is over, and prints the counts and every test that did not pass. The Editor may be reloading its
domain meanwhile; the run stops with a message only when the Editor has closed.
Without --run, it summarizes the last run; with a path, the file instead (a saved `test status` result, or the JUnit
report of a worktree's `unity test` run).

    python3 tools/test-summary.py --run [--suite core|xr|desktop] [filter]
    python3 tools/test-summary.py [results.json | results.xml]
"""
import json
import os
import subprocess
import sys
import time

root = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
SUITES = ["core", "xr", "desktop"]   # XRClaw.Tests, XRClaw.Tests.XR, XRClaw.Tests.Desktop
# A headless Editor can stop answering after a test run.
HANGS = "If tools/agent-editor.sh started it: tools/agent-editor.sh stop, then tools/test-headless.sh --filter <TestClass>."


def command(*args):
    """The result of `unity command <args>` for this project, or None when the Editor does not answer or the command fails."""
    out = subprocess.run(["unity", "command", "--project-path", root, *args, "--result-only", "--no-banner"],
                         capture_output=True, text=True).stdout
    try:
        data, _ = json.JSONDecoder().raw_decode(out.lstrip())
    except ValueError:
        return None
    return None if isinstance(data, dict) and data.get("success") is False else data


def editor_open():
    """Whether an Editor process holds this project (it does while the domain reloads)."""
    return subprocess.run(["pgrep", "-f", "--", f"[-]project[Pp]ath {root}( |$)"], capture_output=True).returncode == 0


def poll(read, failure, timeout_seconds=600):
    """The first status that `read` returns and that is not running, asking every 2 s up to timeout_seconds."""
    for _ in range(max(1, int(timeout_seconds // 2))):
        run = read()
        if run and run.get("status") != "running":
            return run
        time.sleep(2)
    sys.exit(failure)


def wait_for_editor():
    for _ in range(90):   # up to 3 minutes
        if (command("editor", "status") or {}).get("status") == "ready":
            # Code that does not compile starts no run, and a poll would wait for one in vain.
            compiled = command("script", "recompile_status") or {}
            if compiled.get("compilationFailed"):
                sys.exit("The code does not compile:\n" + "\n".join(map(str, compiled.get("errors", []))))
            return
        if not editor_open():
            sys.exit("No Unity Editor has this project open: tools/agent-editor.sh start, or open it in Unity Hub.")
        time.sleep(2)   # not up yet, or reloading its domain
    sys.exit("The Unity Editor did not answer within 3 minutes. Is the Editor open and out of Play mode? " + HANGS)


def run_tests(test_filter, suite, timeout_seconds=None):
    """Starts a run and returns its status: not the last run's, and not a running one."""
    before = command("test", "status")   # so that the last run's result is not mistaken for this one's
    # One filter at a time: a suite (the category its assembly sets, see SuiteCategory.cs) or a name.
    parameters = ["--filter", suite, "--filter-type", "category"] if suite else ["--filter", test_filter]
    started = command("test", "run", "--mode", "playmode", "--async-tests", "true", *parameters)
    if started is None and not editor_open():
        sys.exit("The Unity Editor closed while starting the test run.")

    limit = timeout_seconds if timeout_seconds is not None else (180 if test_filter and not suite else 600)
    saw_running = False
    unchanged_polls = 0

    def status():
        nonlocal saw_running, unchanged_polls
        run = command("test", "status")
        if run is None and not editor_open():
            sys.exit("The Unity Editor closed during the test run.")
        if run and run.get("status") == "running":
            saw_running = True
            return None
        if run == before:
            unchanged_polls += 1
            # If the run already finished with identical counts (no unique run id), return it after a brief settle window.
            if saw_running or unchanged_polls >= 10:
                return run
            return None
        return run
    return poll(status, f"The test run is not over after {limit} seconds. {HANGS}", timeout_seconds=limit)


def read_json(path):
    try:
        with open(path) as f:
            return json.load(f)
    except (OSError, ValueError):
        return None   # not written yet, or being written


def field(result, name):
    # Saved results may spell their keys in PascalCase.
    return result.get(name) or result.get(name[0].upper() + name[1:])


args = sys.argv[1:]
if args and args[0] == "--run":
    suite = None
    if args[1:2] == ["--suite"]:
        suite = args[2] if len(args) > 2 and args[2] in SUITES else sys.exit(f"--suite takes one of: {', '.join(SUITES)}")
        if len(args) > 3:
            sys.exit("A suite and a name filter cannot be combined; use one of them.")
    wait_for_editor()
    run = run_tests(args[1] if len(args) > 1 and not suite else "", suite)
elif args and args[0].endswith(".xml"):
    # A JUnit report from `unity test --report-format junit` (a worktree's headless run).
    import xml.etree.ElementTree as ElementTree
    cases = ElementTree.parse(args[0]).getroot().iter("testcase")
    counts = {"Passed": 0, "Failed": 0, "Skipped": 0}
    for case in cases:
        problem = case.find("failure") if case.find("failure") is not None else case.find("error")
        status = "Failed" if problem is not None else "Skipped" if case.find("skipped") is not None else "Passed"
        counts[status] += 1
        if status == "Failed":
            print(f"-- {case.get('classname')}.{case.get('name')}: Failed\n   {(problem.get('message') or problem.text or '').strip()}")
    print(counts)
    if not sum(counts.values()):
        sys.exit("No test ran.")
    sys.exit(1 if counts["Failed"] else 0)
elif args:
    run = poll(lambda: read_json(args[0]), f"The test run is not over after 10 minutes: {args[0]}")
else:
    run = command("test", "status") or sys.exit("The Unity Editor did not answer. " + HANGS)

print(run.get("status"), run.get("summary"))
for result in run.get("results", []):
    if field(result, "status") != "Passed":
        print(f"-- {field(result, 'fullName')}: {field(result, 'status')}\n   {(field(result, 'message') or '').strip()}")
if (run.get("summary") or {}).get("total") == 0:
    sys.exit("No test ran: does the name filter match a test class? (A new test file can also fail to compile.)")
