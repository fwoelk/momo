#!/usr/bin/env python3
"""Measures text-to-speech candidates the way ADR 0005 compares them: speed, emotion and intelligibility.

Each candidate speaks one test sentence in five emotions (an emotion category and an intensity). Measured per emotion:
  - first audio: time from the request to the first audio chunk (streaming)
  - RTF: time to generate the speech divided by its length (below 1: faster than it is played)
  - arousal, dominance and pleasure of the speech, rated by the voice analysis server (tools/voice_analysis/voice_analysis_server.py)
  - words correct: words of the sentence that whisper recognises in the speech

Candidates:
  qwen                         the local TTS server (tools/tts/tts_server.py), which must be running
  gemini-3.8-flash-lite-tts    Google's Gemini API; any of its TTS models can be named
  gemini-3.8-flash-tts

The Gemini API needs a key from aistudio.google.com in the environment variable GEMINI_API_KEY or in the file
UserSettings/GeminiApiKey.txt (not committed). The test sentence is sent to Google. Both candidates get the same
style instruction for an emotion, the one the client words (qwen_instruction in evaluate.py).

The voice analysis server and whisper must be running (./start-xr-claw-services.sh starts all three).

Usage:
  python3 tools/tts/compare_tts.py qwen gemini-3.8-flash-lite-tts [--voice Kore] [--save DIR]
"""
import argparse
import base64
import io
import json
import os
import re
import sys
import time
import urllib.request
import uuid
import wave
from pathlib import Path

from evaluate import qwen_instruction

SENTENCE = "Good news, the build finished without errors, and all of the tests are passing again now."
EMOTIONS = {   # emotion category and intensity; the instructions are those of the earlier PAD tones, so results stay comparable
    "neutral": ("neutral", 0),
    "joy": ("joy", 1),
    "sadness": ("sadness", 1),
    "anger": ("anger", 1),
    "trust": ("trust", 0.83),
}
SAMPLE_RATE = 24000   # of both candidates: 16-bit mono PCM
QWEN_URL = "http://127.0.0.1:8100/tts"
EMOTION_URL = "http://127.0.0.1:8090/emotion"
WHISPER_URL = "http://127.0.0.1:8080/inference"
GEMINI_URL = "https://generativelanguage.googleapis.com/v1beta/interactions"
GEMINI_KEY_FILE = Path(__file__).parent.parent.parent / "UserSettings" / "GeminiApiKey.txt"


def post(url, data, headers):
    return urllib.request.urlopen(urllib.request.Request(url, data=data, headers=headers), timeout=120)


def qwen(emotion, voice):
    """Yields the speech as chunks of PCM bytes while the TTS server generates it."""
    body = {"text": SENTENCE, "instruct": qwen_instruction(*emotion)}
    with post(QWEN_URL, json.dumps(body).encode(), {"Content-Type": "application/json"}) as response:
        while chunk := response.read1(65536):
            yield chunk


def gemini(model, key):
    def speak(emotion, voice):
        text = {"type": "text", "text": SENTENCE,
                "annotations": [{"type": "speech_metadata", "style": qwen_instruction(*emotion)}]}
        body = {"model": model, "input": [{"type": "user_input", "content": [text]}],
                "response_format": {"type": "audio"}, "stream": True,
                "generation_config": {"speech_config": [{"voice": voice}]}}
        headers = {"Content-Type": "application/json", "x-goog-api-key": key}
        with post(GEMINI_URL, json.dumps(body).encode(), headers) as response:
            for line in response:   # server-sent events: "data: {...}"
                if not line.startswith(b"data:"):
                    continue
                try:
                    delta = json.loads(line[5:]).get("delta") or {}
                except ValueError:
                    continue
                if delta.get("type") == "audio" and delta.get("data"):
                    yield base64.b64decode(delta["data"])
    return speak


def as_wav(pcm):
    out = io.BytesIO()
    with wave.open(out, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SAMPLE_RATE)
        w.writeframes(pcm)
    return out.getvalue()


def rate(wav):
    with post(EMOTION_URL, wav, {"Content-Type": "audio/wav"}) as response:
        return json.load(response)


def transcribe(wav):
    boundary = uuid.uuid4().hex
    body = (f'--{boundary}\r\nContent-Disposition: form-data; name="file"; filename="speech.wav"\r\n'
            f'Content-Type: audio/wav\r\n\r\n').encode() + wav + f"\r\n--{boundary}--\r\n".encode()
    with post(WHISPER_URL, body, {"Content-Type": f"multipart/form-data; boundary={boundary}"}) as response:
        return json.load(response)["text"]


def words(text):
    return re.findall(r"[a-z']+", text.lower())


def measure(name, speak, voice, save):
    print(f"\n### {name}\n\n| emotion | intensity | instruction | first audio | RTF | arousal | dominance | pleasure | words correct |")
    print("|---|---|---|---|---|---|---|---|---|")
    for label, emotion in EMOTIONS.items():
        start, first, pcm = time.perf_counter(), None, b""
        for chunk in speak(emotion, voice):
            first = first or time.perf_counter() - start
            pcm += chunk
        total = time.perf_counter() - start
        if not pcm:
            print(f"| {label} | no audio received |")
            continue
        wav = as_wav(pcm)
        if save:
            (save / f"{name}_{label}.wav").write_bytes(wav)
        e = rate(wav)
        heard = words(transcribe(wav))
        correct = sum(w in heard for w in words(SENTENCE))
        print(f"| {emotion[0]} | {emotion[1]} | {qwen_instruction(*emotion)} | {first:.2f} s | {total / (len(pcm) / 2 / SAMPLE_RATE):.2f} | "
              f"{e['arousal']:.2f} | {e['dominance']:.2f} | {e['pleasure']:.2f} | {correct}/{len(words(SENTENCE))} |",
              flush=True)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("candidates", nargs="+", help="qwen or the name of a Gemini TTS model")
    ap.add_argument("--voice", default="Kore", help="prebuilt voice of the Gemini models (qwen: set on its server)")
    ap.add_argument("--save", type=Path, help="directory to keep the speech in as WAV files, for listening")
    args = ap.parse_args()
    if args.save:
        args.save.mkdir(parents=True, exist_ok=True)
    print(f'Test sentence: "{SENTENCE}"')
    for name in args.candidates:
        if name == "qwen":
            speak = qwen
        else:
            key = os.environ.get("GEMINI_API_KEY") or (GEMINI_KEY_FILE.read_text().strip() if GEMINI_KEY_FILE.exists() else "")
            if not key:
                sys.exit(f"No Gemini API key: set GEMINI_API_KEY or create {GEMINI_KEY_FILE}.")
            speak = gemini(name, key)
        measure(name, speak, args.voice, args.save)


if __name__ == "__main__":
    main()
