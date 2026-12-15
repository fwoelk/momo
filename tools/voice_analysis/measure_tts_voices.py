# /// script
# requires-python = ">=3.10,<3.13"
# dependencies = ["mlx-audio==0.5.8", "numpy"]
# ///
"""Can the voice analysis server tell the voices of the TTS model apart? A second data point for the thresholds, next to RAVDESS.

The preset voices of Qwen3-TTS (tools/tts/tts_server.py) stand in for different people. Each voice speaks a few
sentences in neutral and the eight emotions of Plutchik's model, worded as the client words them (qwen_instruction in tools/tts/evaluate.py), and the
voiceprints from POST /analysis are compared (see scores.py). These are synthetic voices of one model: they complement
the measurement on real speakers and do not replace it.

The speech is generated once and kept as WAV files in --audio, so a second run only asks the voice analysis server.
The voice analysis server must be running (./start-xr-claw-services.sh); the TTS server need not.

Usage:
  uv run tools/voice_analysis/measure_tts_voices.py [--audio ~/.cache/xrclaw-tts-voices] [--url http://127.0.0.1:8090]
"""
import argparse
import io
import json
import os
import sys
import urllib.request
import wave

import numpy as np

from scores import report

# The emotions and their wording, and the model of the TTS server.
sys.path.append(os.path.join(os.path.dirname(__file__), "..", "tts"))
from evaluate import PROTOTYPE_PAD, qwen_instruction  # noqa: E402
import math  # noqa: E402
from tts_server import DEFAULT_MODEL as MODEL  # noqa: E402

SENTENCES = [
    "Kids are talking by the door, and I wonder what they are planning for tonight.",
    "The weather was so nice yesterday that we walked all the way to the harbour.",
    "Could you remind me later to call my sister about the train tickets?",
]
TONES = list(PROTOTYPE_PAD)   # neutral and the eight Plutchik emotions
# Each is spoken at the intensity of its typical point, its distance from neutral (at most 1), as before #157.
INTENSITY = {tone: min(1.0, math.dist(pad, (0, 0, 0))) for tone, pad in PROTOTYPE_PAD.items()}


def synthesize(audio_dir):
    """Generates the missing WAV files; returns (path, voice, tone) for every utterance."""
    from mlx_audio.tts.utils import load_model
    model = None
    utterances = []
    for voice in ("serena", "vivian", "uncle_fu", "ryan", "aiden", "ono_anna", "sohee", "eric", "dylan"):
        for s, sentence in enumerate(SENTENCES):
            for tone in TONES:
                path = os.path.join(audio_dir, f"{voice}-{s}-{tone}.wav")
                if not os.path.exists(path):
                    model = model or load_model(MODEL)
                    audio = np.concatenate([np.array(r.audio) for r in model.generate(
                        text=sentence, voice=voice, instruct=qwen_instruction(tone, INTENSITY[tone]), lang_code="english")])
                    write_wav(path, audio, model.sample_rate)
                utterances.append((path, voice, tone))
        print(f"{voice}: {len(SENTENCES) * len(TONES)} utterances", flush=True)
    return utterances


def write_wav(path, audio, sample_rate):
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(sample_rate)
        w.writeframes((np.clip(audio, -1, 1) * 32767).astype("<i2").tobytes())


def voiceprint(url, path):
    """The voiceprint of the WAV file from the voice analysis server, and the length of the speech in seconds."""
    with open(path, "rb") as f:
        data = f.read()
    with wave.open(io.BytesIO(data)) as w:
        seconds = w.getnframes() / w.getframerate()
    request = urllib.request.Request(url.rstrip("/") + "/analysis", data=data, headers={"Content-Type": "audio/wav"})
    with urllib.request.urlopen(request, timeout=60) as response:
        return np.array(json.load(response)["voiceprint"]), seconds


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--audio", default=os.path.expanduser("~/.cache/xrclaw-tts-voices"))
    ap.add_argument("--url", default="http://127.0.0.1:8090")
    args = ap.parse_args()
    os.makedirs(args.audio, exist_ok=True)
    utterances = synthesize(args.audio)
    results = [voiceprint(args.url, path) for path, _, _ in utterances]
    report([v for v, _ in results], [u[1] for u in utterances], [u[2] for u in utterances], [s for _, s in results])


if __name__ == "__main__":
    main()
