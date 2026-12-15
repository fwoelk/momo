# /// script
# requires-python = ">=3.10"
# dependencies = ["numpy"]
# ///
"""Tests of log_spread.py, with voiceprints of two dimensions whose spread is worked out by hand.

Usage:
  uv run tools/voice_analysis/test_log_spread.py
"""
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from log_spread import describe, group_by_user, user_cosines


class DescribeTest(unittest.TestCase):
    def test_two_orthogonal_voiceprints(self):
        # Mean (0.5, 0.5); covariance [[0.25, -0.25], [-0.25, 0.25]], so trace 0.5 and eigenvalues 0.5 and 0.
        d = describe(np.array([[1.0, 0.0], [0.0, 2.0]]))   # lengths do not matter: they are normalized
        self.assertEqual(d["count"], 2)
        self.assertAlmostEqual(d["mean_norm"], 0.5 ** 0.5, places=6)
        self.assertAlmostEqual(d["cosine_to_mean_mean"], 0.5 ** 0.5, places=6)
        self.assertAlmostEqual(d["cosine_to_mean_min"], 0.5 ** 0.5, places=6)
        self.assertAlmostEqual(d["trace"], 0.5, places=6)
        np.testing.assert_allclose(d["top_eigenvalues"], [0.5, 0.0], atol=1e-6)

    def test_identical_voiceprints_have_no_spread(self):
        d = describe(np.array([[3.0, 4.0]] * 3))
        self.assertAlmostEqual(d["mean_norm"], 1.0, places=6)
        self.assertAlmostEqual(d["cosine_to_mean_min"], 1.0, places=6)
        self.assertAlmostEqual(d["trace"], 0.0, places=6)


class GroupByUserTest(unittest.TestCase):
    def record(self, speaker, seconds, voiceprint=(1.0, 0.0)):
        return {"speaker": speaker, "seconds": seconds, "voiceprint": list(voiceprint)}

    def test_an_unsure_cue_counts_for_the_user_and_short_utterances_are_counted_but_can_be_filtered(self):
        records = [self.record("Anna", 3.0), self.record("Anna?", 1.0), self.record("unknown voice", 2.5)]
        groups = group_by_user(records, min_seconds=2.0)
        self.assertEqual({u: (g["all"], len(g["voiceprints"]), g["long"]) for u, g in groups.items()},
                         {"Anna": (2, 1, 1), "unknown voice": (1, 1, 1)})


class UserCosinesTest(unittest.TestCase):
    def test_cosine_between_the_means_of_users(self):
        groups = {"Anna": {"voiceprints": [[1.0, 0.0]]}, "Bob": {"voiceprints": [[1.0, 1.0]]}}
        self.assertAlmostEqual(user_cosines(groups)[("Anna", "Bob")], 0.5 ** 0.5, places=6)


if __name__ == "__main__":
    unittest.main()
