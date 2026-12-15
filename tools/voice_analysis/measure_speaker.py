# /// script
# requires-python = ">=3.10,<3.13"
# dependencies = ["torch>=2.9", "torchaudio>=2.9", "transformers", "numpy", "scipy", "soundfile", "speechbrain"]
# ///
"""Can the audeering emotion model tell speakers apart? Compare per-layer mean-pooled hidden states with ECAPA.

Prints the equal error rate of same-speaker decisions for pairs of single utterances (see ADR 0010), for all
pairs and for the hard ones: the same speaker in different emotions, or different speakers in the same emotion.
Then prints the score distributions of ECAPA for same and different speakers, from which the thresholds of the
client are chosen (see scores.py).

Data: the speech part of RAVDESS (24 actors, two sentences in 8 emotions, 208 MB, CC BY-NC-SA 4.0):
  curl -L -o ravdess.zip "https://zenodo.org/records/1188976/files/Audio_Speech_Actors_01-24.zip?download=1"
  unzip ravdess.zip -d ravdess

Usage:
  uv run tools/voice_analysis/measure_speaker.py ravdess 20     # 20 random utterances per actor

RAVDESS file names: modality-channel-emotion-intensity-statement-repetition-actor.wav
"""
import glob, os, random, sys, time
import numpy as np, soundfile as sf, torch
from scipy.signal import resample_poly
from transformers import Wav2Vec2FeatureExtractor, Wav2Vec2Model

random.seed(0)
files = sorted(glob.glob(sys.argv[1] + "/**/*.wav", recursive=True))
by_actor = {}
for f in files:
    p = os.path.basename(f)[:-4].split("-")
    by_actor.setdefault(p[6], []).append((f, p[2], p[4]))  # file, emotion, statement
picked = []
for a, items in by_actor.items():
    picked += random.sample(items, min(int(sys.argv[2]), len(items)))
print(f"{len(picked)} utterances of {len(by_actor)} actors", flush=True)

def load(f):
    x, sr = sf.read(f, dtype="float32")
    if x.ndim > 1: x = x.mean(1)
    return resample_poly(x, 1, sr // 16000) if sr != 16000 else x

audio = [load(f) for f, _, _ in picked]
print(f"mean length {np.mean([len(a) for a in audio]) / 16000:.1f} s", flush=True)
dev = "mps" if torch.backends.mps.is_available() else "cpu"

M = "audeering/wav2vec2-large-robust-12-ft-emotion-msp-dim"
ext = Wav2Vec2FeatureExtractor.from_pretrained(M)
w2v = Wav2Vec2Model.from_pretrained(M).to(dev).eval()
layers = None
t = time.time()
with torch.no_grad():
    for x in audio:
        iv = torch.tensor(ext(x, sampling_rate=16000).input_values[0])[None].to(dev)
        hs = w2v(iv, output_hidden_states=True).hidden_states
        v = [h[0].mean(0).cpu().numpy() for h in hs]
        if layers is None: layers = [[] for _ in v]
        for i, e in enumerate(v): layers[i].append(e)
print(f"wav2vec2: {(time.time() - t) / len(audio) * 1000:.0f} ms per utterance", flush=True)

from speechbrain.inference.speaker import EncoderClassifier
ecapa = EncoderClassifier.from_hparams("speechbrain/spkrec-ecapa-voxceleb", savedir=os.path.expanduser("~/.cache/ecapa"), run_opts={"device": "cpu"})
t = time.time()
with torch.no_grad():
    ec = [ecapa.encode_batch(torch.tensor(x)[None])[0, 0].numpy() for x in audio]
print(f"ECAPA: {(time.time() - t) / len(audio) * 1000:.0f} ms per utterance (CPU)", flush=True)

actor = np.array([a for a, items in by_actor.items() for _ in range(min(int(sys.argv[2]), len(items)))])
emo = np.array([e for _, e, _ in picked])
iu = np.triu_indices(len(picked), 1)
same = (actor[:, None] == actor[None])[iu]
same_emo = (emo[:, None] == emo[None])[iu]

def eer(scores, labels):
    pos, neg = scores[labels], scores[~labels]
    best = 1
    for th in np.quantile(scores, np.linspace(0, 1, 2001)):
        frr, far = (pos < th).mean(), (neg >= th).mean()
        best = min(best, max(frr, far))
    return best

def evaluate(name, E, center):
    E = np.array(E)
    if center: E = E - E.mean(0)  # remove what all utterances share
    E = E / np.linalg.norm(E, axis=1, keepdims=True)
    S = (E @ E.T)[iu]
    # hard case: same speaker in a different emotion vs. different speaker in the same emotion
    hard = (same & ~same_emo) | (~same & same_emo)
    print(f"{name:12} EER all {eer(S, same) * 100:5.1f} %   hard {eer(S[hard], same[hard]) * 100:5.1f} %", flush=True)

for c in (False, True):
    print("centered" if c else "raw cosine")
    for i, L in enumerate(layers): evaluate(f"layer {i}", L, c)
    evaluate("ECAPA", ec, c)

from scores import report
report([e / np.linalg.norm(e) for e in ec], actor, emo, [len(x) / 16000 for x in audio])
