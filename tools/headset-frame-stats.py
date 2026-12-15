#!/usr/bin/env python3
"""Records the headset's VrApi lines (one per second) for a while and prints FPS, stale frames, tears and frame time.

    tools/headset-frame-stats.py [seconds]          record 90 s (or <seconds>) from now; the log goes to tmp/headset-logs/
    tools/headset-frame-stats.py --from-file <log>  summarize a saved log

The app must be in the foreground, the control bar closed: the compositor logs nothing otherwise. Start the scenario first,
then this. The lines are read once at the end (`logcat -d`), since a streaming adb loses its buffer when it is stopped.

Every adb call has a timeout (ADB_TIMEOUT s, the environment variable FRAME_STATS_ADB_TIMEOUT overrides it); no headset on
adb, a timeout or a failing adb ends with one line and exit code 1. The headset is checked every few seconds during the
recording, so a lost device is noticed then, not after the full time; a state like `offline` is given one retry.

Only the app's pid(s), asked from adb (`pidof` of the dev and release packages), are summarized. Other processes that log
VrApi are named and left out: the system logs VrApi lines at the display rate too, and mixing them gives wrong counts and
averages. With no pid of the app, or none of its lines, the tool says so and exits 1. `--from-file` has no adb, so it takes
the pid with the most lines and warns on the first output line when the log has more than one pid.
"""
import os
import re
import statistics
import subprocess
import sys
import time
from pathlib import Path
from typing import NamedTuple

root = Path(__file__).resolve().parent.parent
FIELDS = [  # name, pattern of the first number
    ("FPS", r"FPS=(\d+)"), ("target Hz", r"FPS=\d+/(\d+)"), ("stale", r"Stale=(\d+)"), ("tear", r"Tear=(\d+)"),
    ("frame ms (CPU&GPU)", r"CPU&GPU=([\d.]+)ms"), ("app ms", r"App=([\d.]+)ms"), ("CPU level", r"CPU4/GPU=(\d+)"),
    ("GPU level", r"CPU4/GPU=\d+/(\d+)"), ("temp C", r"Temp=([\d.]+)C"), ("render scale", r"SF=([\d.]+)"),
]
# `logcat -v threadtime`: "<date> <time> <pid> <tid> <level> <tag> : <message>"
VRAPI_LINE = re.compile(r"^\S+\s+\S+\s+(?P<pid>\d+)\s+\d+\s+\w\s+VrApi\b.*FPS=")
APP_PACKAGE_PREFIX = "de.hawkiel.xrclaw"  # the dev build is .dev, a release build .v<major>_<minor>_<patch>
NOT_RUNNING = "app not running or not in the foreground (no VrApi lines of its pid)"

ADB_TIMEOUT = float(os.environ.get("FRAME_STATS_ADB_TIMEOUT", 20))
CHECK_EVERY = 10  # seconds between checks that the headset is still on adb
RETRY_PAUSE = 2  # seconds before the one retry of a check


class Samples(NamedTuple):
    rows: list
    left_out: list  # pids that logged VrApi and are not counted
    guessed: bool = False  # the pid was taken by line count, not from the app


def parse(text, app_pids=None):
    """The samples of the app's pids; without app_pids the pid with the most VrApi lines (a guess)."""
    by_pid = {}
    for line in text.splitlines():
        if not (m := VRAPI_LINE.match(line)):
            continue
        by_pid.setdefault(m["pid"], []).append({name: float(v.group(1)) for name, pattern in FIELDS if (v := re.search(pattern, line))})
    if app_pids is None:
        if not by_pid:
            return Samples([], [])
        busiest = max(by_pid, key=lambda pid: len(by_pid[pid]))
        return Samples(by_pid[busiest], sorted(pid for pid in by_pid if pid != busiest), guessed=len(by_pid) > 1)
    rows = [row for pid in sorted(app_pids) for row in by_pid.get(pid, [])]
    return Samples(rows, sorted(pid for pid in by_pid if pid not in app_pids))


def summary(samples):
    rows, left_out, guessed = samples
    if not rows:
        return "no VrApi lines: is the app in the foreground, the control bar closed, the headset worn?"
    skipped = f", lines of pid {', '.join(left_out)} left out" if left_out else ""
    out = [f"{len(rows)} samples, one per second{skipped}", f"{'':20}{'min':>8}{'mean':>8}{'max':>8}"]
    if guessed:
        out.insert(0, f"warning: no app pid known, took the pid with the most lines; pid {', '.join(left_out)} also logs VrApi")
    for name, _ in FIELDS:
        values = [r[name] for r in rows if name in r]
        if values:
            out.append(f"{name:20}{min(values):8.1f}{statistics.mean(values):8.2f}{max(values):8.1f}")
    below = sum(1 for r in rows if r["FPS"] < r["target Hz"] - 1)
    out.append(f"seconds below the target: {below}, with stale frames: {sum(1 for r in rows if r['stale'] > 0)}, "
               f"with a tear: {sum(1 for r in rows if r['tear'] > 0)}")
    return "\n".join(out)


class AdbError(Exception):
    pass


def adb(*args):
    try:
        result = subprocess.run([str(root / "tools" / "adb.sh"), *args], capture_output=True, text=True, timeout=ADB_TIMEOUT)
    except subprocess.TimeoutExpired:
        raise AdbError(f"adb {args[0]} timed out after {ADB_TIMEOUT:g} s: reconnect the headset") from None
    if result.returncode != 0:
        raise AdbError(f"adb {args[0]} failed ({result.returncode}): {(result.stderr or result.stdout).strip()}")
    return result.stdout


def require_headset():
    listed = [line for line in adb("devices").splitlines()[1:] if line.strip()]
    if not any(line.split()[-1] == "device" for line in listed):
        raise AdbError("no headset on adb: reconnect it" + (f" ({'; '.join(listed)})" if listed else ""))


def recheck_headset():
    """A device that is briefly `offline` or a single failing call does not end the recording: one retry after a pause."""
    try:
        require_headset()
    except AdbError:
        time.sleep(RETRY_PAUSE)
        require_headset()


def app_pids():
    """The pids of the dev and release builds, from adb; empty when the app is not running."""
    command = f"for p in $(pm list packages {APP_PACKAGE_PREFIX} | cut -d: -f2); do pidof $p; done; true"
    return set(adb("shell", command).split())


def record(seconds):
    """Returns the log text and the app's pids (before and after the recording, as the app may restart)."""
    require_headset()
    pids = app_pids()
    if not pids:
        raise AdbError(NOT_RUNNING)
    adb("logcat", "-c")
    print(f"recording {seconds} s ...", flush=True)
    end = time.monotonic() + seconds
    while (left := end - time.monotonic()) > 0:
        time.sleep(min(CHECK_EVERY, left))
        try:
            recheck_headset()
        except AdbError as e:
            raise AdbError(f"lost the headset during the recording: {e}") from None
    try:
        pids |= app_pids()
        return adb("logcat", "-d", "-v", "threadtime", "-s", "VrApi:I"), pids
    except AdbError as e:
        raise AdbError(f"recording done, but reading the log failed: {e}") from None


if __name__ == "__main__":
    args = sys.argv[1:]
    if args[:1] == ["--from-file"]:
        samples = parse(Path(args[1]).read_text())
    else:
        try:
            text, pids = record(int(args[0]) if args else 90)
        except AdbError as e:
            sys.exit(str(e))
        log = root / "tmp" / "headset-logs" / time.strftime("frame-stats-%Y%m%d-%H%M%S.log")
        log.parent.mkdir(parents=True, exist_ok=True)
        log.write_text(text)
        print(f"log: {log}")
        samples = parse(text, pids)
        if not samples.rows:
            sys.exit(NOT_RUNNING)
    print(summary(samples))
