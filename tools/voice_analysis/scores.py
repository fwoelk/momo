"""Score distributions of voiceprints for same and different speakers, to choose the thresholds of the client.

Used by measure_speaker.py (RAVDESS) and measure_tts_voices.py (the voices of the TTS model). Two comparisons:
  - pairs: one utterance against another, as in ADR 0010
  - enrolled: an utterance against a speaker's stored voiceprint, the normalized mean of utterances that cover
    at least ENROLL_SECONDS (as the client stores it after an introduction); the utterances used for it are left out
The client calls a match sure above the upper threshold and the voice unknown when every match is below the lower one.
"""
import numpy as np

ENROLL_SECONDS = 10


def report(voiceprints, speakers, tones, seconds):
    """Prints the distributions; voiceprints are normalized, the others one value per utterance."""
    E, speakers, tones, seconds = map(np.asarray, (voiceprints, speakers, tones, seconds))
    iu = np.triu_indices(len(E), 1)
    S = (E @ E.T)[iu]
    same = (speakers[:, None] == speakers[None])[iu]
    same_tone = (tones[:, None] == tones[None])[iu]
    print(f"\nPairs of utterances ({len(E)} utterances, {len(set(speakers))} speakers, mean {seconds.mean():.1f} s)")
    line("same speaker", S[same])
    line("  in another tone", S[same & ~same_tone])
    line("different speakers", S[~same])
    line("  in the same tone", S[~same & same_tone])
    print(f"  equal error rate {eer(S[same], S[~same])}")

    rng = np.random.default_rng(0)
    same_scores, other_scores = [], []
    for speaker in sorted(set(speakers)):
        own = rng.permutation(np.flatnonzero(speakers == speaker))
        n = np.searchsorted(np.cumsum(seconds[own]), ENROLL_SECONDS) + 1
        if n >= len(own):
            continue
        stored = E[own[:n]].sum(0)
        stored /= np.linalg.norm(stored)
        same_scores += list(E[own[n:]] @ stored)
        other_scores += list(E[speakers != speaker] @ stored)
    same_scores, other_scores = np.array(same_scores), np.array(other_scores)
    print(f"\nUtterances against a stored voiceprint of {ENROLL_SECONDS} s")
    line("same speaker", same_scores)
    line("different speakers", other_scores)
    print(f"  equal error rate {eer(same_scores, other_scores)}")
    print(f"  starting values: upper threshold {np.percentile(other_scores, 99):.2f} (1 % of other speakers above), "
          f"lower threshold {np.percentile(same_scores, 5):.2f} (5 % of the same speaker below)")


def line(name, scores):
    p = np.percentile(scores, [1, 5, 50, 95, 99])
    print(f"  {name:20} n={len(scores):6}  p1 {p[0]:5.2f}  p5 {p[1]:5.2f}  median {p[2]:5.2f}  p95 {p[3]:5.2f}  p99 {p[4]:5.2f}")


def eer(same, other):
    """The equal error rate and the threshold at which it is reached."""
    best = (1, 0)
    for th in np.quantile(np.concatenate([same, other]), np.linspace(0, 1, 2001)):
        best = min(best, (max((same < th).mean(), (other >= th).mean()), th))
    return f"{best[0] * 100:.1f} % at {best[1]:.2f}"
