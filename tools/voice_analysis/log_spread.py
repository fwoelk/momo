# /// script
# requires-python = ">=3.10"
# dependencies = ["numpy"]
# ///
"""How much the voiceprints of each user spread, from the utterance log of the voice analysis server (#236, #206).

Per user: the number of logged utterances (all, and at least 2 s long), the norm of the mean voiceprint, the mean and the
smallest cosine of the voiceprints to their own mean, the trace of their covariance (the total spread) and its three
largest eigenvalues; then the cosine between the means of the users. Voiceprints are normalized first. The statistics
use the utterances of at least --min-seconds (0 by default). A cue "Anna?" counts for Anna.

Usage:
  uv run tools/voice_analysis/log_spread.py [~/.xrclaw/utterances.jsonl] [--min-seconds 2]
"""
import argparse
import itertools
import json
import os

import numpy as np

LONG_SECONDS = 2.0   # UserRecognition.MinSeconds: shorter utterances never decide who speaks


def read_log(path):
    with open(path) as f:
        records = [json.loads(line) for line in f if line.strip()]
    return [r for r in records if "kind" not in r]   # store records (#206) carry no utterance


def group_by_user(records, min_seconds=0.0):
    """{"user": {"all": n, "long": n of at least 2 s, "voiceprints": the voiceprints of those of at least min_seconds}}."""
    groups = {}
    for r in records:
        group = groups.setdefault(r["speaker"].rstrip("?"), {"all": 0, "long": 0, "voiceprints": []})
        group["all"] += 1
        group["long"] += r["seconds"] >= LONG_SECONDS
        if r["seconds"] >= min_seconds:
            group["voiceprints"].append(r["voiceprint"])
    return groups


def normalized(voiceprints):
    v = np.asarray(voiceprints, dtype=np.float64)
    return v / np.linalg.norm(v, axis=1, keepdims=True)


def describe(voiceprints):
    """The count, the norm of the mean, the mean and minimum cosine to the mean, and the trace and top three eigenvalues of the covariance."""
    v = normalized(voiceprints)
    mean = v.mean(axis=0)
    cosines = v @ mean / np.linalg.norm(mean)
    covariance = np.cov(v, rowvar=False, bias=True) if len(v) > 1 else np.zeros((v.shape[1], v.shape[1]))
    eigenvalues = np.sort(np.linalg.eigvalsh(np.atleast_2d(covariance)))[::-1]
    return {"count": len(v), "mean_norm": float(np.linalg.norm(mean)),
            "cosine_to_mean_mean": float(cosines.mean()), "cosine_to_mean_min": float(cosines.min()),
            "trace": float(np.trace(np.atleast_2d(covariance))), "top_eigenvalues": [float(x) for x in eigenvalues[:3]]}


def user_cosines(groups):
    """The cosine between the means of every two users that have voiceprints."""
    means = {u: normalized(g["voiceprints"]).mean(axis=0) for u, g in groups.items() if g["voiceprints"]}
    return {(a, b): float(means[a] @ means[b] / np.linalg.norm(means[a]) / np.linalg.norm(means[b]))
            for a, b in itertools.combinations(sorted(means), 2)}


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("log", nargs="?", default=os.path.expanduser("~/.xrclaw/utterances.jsonl"))
    ap.add_argument("--min-seconds", type=float, default=0.0, help="statistics only over utterances at least this long")
    args = ap.parse_args()
    groups = group_by_user(read_log(args.log), args.min_seconds)
    print(f"{'user':<16}{'all':>6}{'>=2 s':>7}{'used':>6}{'|mean|':>9}{'cos mean':>10}{'cos min':>9}{'trace':>9}  top eigenvalues")
    for user in sorted(groups, key=str.lower):
        g = groups[user]
        if not g["voiceprints"]:
            print(f"{user:<16}{g['all']:>6}{g['long']:>7}{0:>6}")
            continue
        d = describe(g["voiceprints"])
        print(f"{user:<16}{g['all']:>6}{g['long']:>7}{d['count']:>6}{d['mean_norm']:>9.3f}{d['cosine_to_mean_mean']:>10.3f}"
              f"{d['cosine_to_mean_min']:>9.3f}{d['trace']:>9.4f}  " + ", ".join(f"{x:.4f}" for x in d["top_eigenvalues"]))
    print("\ncosine between the means of users:")
    for (a, b), c in sorted(user_cosines(groups).items(), key=lambda kv: -kv[1]):
        print(f"  {a} / {b}: {c:.3f}")


if __name__ == "__main__":
    main()
