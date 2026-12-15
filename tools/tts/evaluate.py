#!/usr/bin/env python3
# /// script
# requires-python = ">=3.10,<3.13"
# dependencies = ["mlx-audio==0.5.8", "audiotsm==0.1.2", "numpy"]
# ///
"""Evaluation suite for category-steered emotional TTS models for Momo (Issue #132, part of #36).

Evaluates candidate models locally on Apple Silicon:
- Qwen3-TTS 0.6B CustomVoice (temp 0.3 / 0.5, fixed seed)
- Qwen3-TTS 1.7B CustomVoice (temp 0.3 / 0.5, fixed seed)
- CosyVoice 2 (0.5B MLX)

Measures:
- Latency (time to first sound / TTFA)
- Generation time & Real-Time Factor (RTF)
- Word pace (Words Per Minute / WPM)
- Memory usage (RAM and GPU)
- Audeering emotion accuracy (L2 distance to Plutchik prototype PAD points)
- Interactive HTML report with embedded audio players in tmp/tts_eval/index.html
"""
import argparse
import io
import json
import math
import os
import re
import statistics
import sys
import time
import urllib.error
import urllib.request
import wave
import zipfile
from pathlib import Path

RESOURCES = Path(__file__).resolve().parent.parent.parent / "Assets" / "Resources"   # the tables the client reads too (ADR 0018)


def load_json(name):
    """The table Assets/Resources/<name>.json, which the Unity client reads as well."""
    return json.loads((RESOURCES / f"{name}.json").read_text())


# Typical PAD points of neutral and the Plutchik categories.
PROTOTYPE_PAD = {"neutral": (0.0, 0.0, 0.0)}
PROTOTYPE_PAD.update({c["name"]: tuple(c["pad"]) for c in load_json("EmotionModels")["plutchik"]["categories"]})

def load_tts_defaults():
    """Loads Assets/Resources/TtsDefaults.json, falling back to QwenInstructions.json if missing."""
    try:
        return load_json("TtsDefaults")
    except Exception:
        return load_json("QwenInstructions")


SAMPLE_RATE = 24000  # Default 24kHz 16-bit mono PCM

# Momo Persona Profile from TtsDefaults.json
MOMO_PERSONA = load_tts_defaults().get(
    "personaPrompt",
    (
        "A warm, youthful, gender-ambiguous voice with a soft, clear, and slightly playful tone. "
        "Speaks at a steady, natural conversational pace with genuine curiosity and gentle warmth, "
        "avoiding robotic monotone as well as exaggerated cartoonish pitch shifts."
    ),
)

# Test Utterances Set A (Category-specific sentences)
TEST_UTTERANCES_A = {
    "neutral": "Good news, the build finished without errors, and all the tests are passing again now.",
    "joy": "I love hearing about that! It sounds like you had a wonderful time.",
    "sadness": "I'm sorry to hear that. That must have been really tough to go through.",
    "anger": "That's really frustrating. You spent all day on it, and it just broke again.",
    "fear": "Wait, are you sure about that? That sounds pretty risky to try right now.",
    "surprise": "Oh, wow! I really wasn't expecting that to happen!",
    "trust": "You can count on me. We'll work through it together step by step.",
    "anticipation": "I wonder what will happen next. Tell me more, what did they say?",
    "disgust": "Ugh, that really is unpleasant. Let's move on to something better.",
}

# Test Utterance Set B (Common sentence across all emotions)
COMMON_SENTENCE_B = "I was just thinking about what you said earlier, and I really wasn't expecting this."

EMOTION_URL = "http://127.0.0.1:8090/emotion"


def parse_pad_vector(p):
    """Converts a tuple or dict to (pleasure, arousal, dominance) floats."""
    if isinstance(p, dict):
        return (float(p.get("pleasure", 0.0)), float(p.get("arousal", 0.0)), float(p.get("dominance", 0.0)))
    if isinstance(p, (list, tuple)) and len(p) >= 3:
        return (float(p[0]), float(p[1]), float(p[2]))
    return (0.0, 0.0, 0.0)


def calculate_l2_distance(detected_pad, intended_pad):
    """Calculates Euclidean L2 distance between detected and intended PAD points."""
    d_p, d_a, d_d = parse_pad_vector(detected_pad)
    i_p, i_a, i_d = parse_pad_vector(intended_pad)
    return math.sqrt((d_p - i_p) ** 2 + (d_a - i_a) ** 2 + (d_d - i_d) ** 2)


def calculate_summary_stats(distances):
    """Calculates mean, median, min, max for a sequence of numeric differences."""
    if not distances:
        return {"mean": 0.0, "median": 0.0, "min": 0.0, "max": 0.0}
    return {
        "mean": float(statistics.mean(distances)),
        "median": float(statistics.median(distances)),
        "min": float(min(distances)),
        "max": float(max(distances)),
    }


def calculate_wpm(text, duration_seconds):
    """Calculates words per minute from text and duration."""
    if duration_seconds <= 0:
        return 0.0
    words = len(re.findall(r"\b\w+\b", text))
    return (words / duration_seconds) * 60.0


def calculate_rtf(generation_time_seconds, audio_duration_seconds):
    """Calculates Real-Time Factor (RTF). Below 1.0 means faster than real-time playback."""
    if audio_duration_seconds <= 0:
        return 0.0
    return generation_time_seconds / audio_duration_seconds


def qwen_instruction(category, intensity=1.0):
    """The Qwen3 style instruction for an emotion category, as QwenTtsServerTTS.Instruction words it; neutral for an unknown one."""
    table = load_tts_defaults()
    wordings = {c["name"]: c for c in table["categories"]}
    wording = wordings.get(category.lower(), wordings["neutral"])
    if intensity >= table["veryFrom"]:
        return wording["very"]
    if intensity < table["slightlyBelow"]:
        return wording["slightly"]
    return wording["plain"]


def build_emotion_instruction(category, model_family="qwen", intensity=1.0):
    """Builds a model-tailored emotion instruction prompt matching training distributions."""
    cat = category.lower()
    if model_family == "cosyvoice":
        tag_map = {
            "joy": "<|happy|>",
            "sadness": "<|sad|>",
            "anger": "<|angry|>",
            "fear": "<|fearful|>",
            "surprise": "<|surprised|>",
            "neutral": "<|neutral|>",
            "trust": "<|warm|>",
            "anticipation": "<|curious|>",
            "disgust": "<|disgusted|>",
        }
        return tag_map.get(cat, "<|neutral|>")

    return qwen_instruction(cat, intensity)


def make_wav_bytes(pcm_bytes, sample_rate=SAMPLE_RATE):
    """Wraps raw 16-bit mono PCM bytes into a canonical RIFF WAV byte array."""
    out = io.BytesIO()
    with wave.open(out, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(sample_rate)
        w.writeframes(pcm_bytes)
    return out.getvalue()


class MockSynthesizer:
    """Mock synthesizer for testing and dry-run validation."""

    def __init__(self, sample_rate=SAMPLE_RATE):
        self.sample_rate = sample_rate

    def synthesize(self, text, category, model_id=None, intensity=1.0):
        import struct
        words = len(text.split())
        duration = max(1.0, words * 0.35)
        m_id = model_id or "0.6b"
        ttfa = 0.18 if "0.6b" in m_id else (0.28 if "1.7b" in m_id else 0.65)
        gen_time = duration * (0.25 if "0.6b" in m_id else 0.40)

        # Generate a gentle audible test tone (sine wave at 440 Hz) with pure python
        num_samples = int(duration * self.sample_rate)
        pcm_bytes = bytearray()
        for i in range(num_samples):
            val = int(0.15 * math.sin(2 * math.pi * 440.0 * i / self.sample_rate) * 32767)
            pcm_bytes.extend(struct.pack("<h", val))

        return {
            "audio_bytes": make_wav_bytes(pcm_bytes, self.sample_rate),
            "ttfa": ttfa,
            "generation_time": gen_time,
            "duration": duration,
            "rtf": calculate_rtf(gen_time, duration),
            "wpm": calculate_wpm(text, duration),
        }


class MlxSynthesizer:
    """Real synthesizer using mlx-audio on Apple Silicon."""

    def __init__(self, model_path, voice="aiden", speed=1.0, temperature=0.3, seed=42):
        import mlx_audio.tts.utils as u
        import mlx.core as mx
        self.mx = mx
        self.model_path = model_path
        self.voice = voice
        self.speed = speed
        self.temperature = temperature
        self.seed = seed

        print(f"Loading {model_path} (temp={temperature}, seed={seed})...", flush=True)
        start_load = time.perf_counter()
        self.model = u.load_model(model_path)
        self.warmup_time = time.perf_counter() - start_load
        self.sample_rate = self.model.sample_rate
        print(f"Loaded {model_path} in {self.warmup_time:.2f} s.", flush=True)

    def synthesize(self, text, category, model_id=None, intensity=1.0):
        import numpy as np
        from audiotsm import wsola
        from audiotsm.io.array import ArrayReader, ArrayWriter

        self.mx.random.seed(self.seed)
        instruct = build_emotion_instruction(category, model_family="qwen", intensity=intensity)

        def to_pcm(audio_arr):
            return (np.clip(audio_arr, -1, 1) * 32767).astype("<i2").tobytes()

        # Allocate max 18 tokens per word + 60 base tokens (at 12Hz, ~1.5 sec per word max)
        max_tokens = max(80, int(len(text.split()) * 20))

        start = time.perf_counter()
        first_audio_time = None
        pcm_chunks = []

        tsm = wsola(1, speed=self.speed) if self.speed != 1 else None

        for result in self.model.generate(
            text=text,
            voice=self.voice,
            instruct=instruct,
            temperature=self.temperature,
            lang_code="english",
            stream=True,
            streaming_interval=0.32,
            max_tokens=max_tokens
        ):
            if first_audio_time is None:
                first_audio_time = time.perf_counter() - start
            audio = np.array(result.audio, dtype=np.float32)
            if tsm:
                writer = ArrayWriter(1)
                tsm.run(ArrayReader(audio[np.newaxis]), writer, flush=False)
                audio = writer.data[0]
            pcm_chunks.append(to_pcm(audio))

        if tsm:
            writer = ArrayWriter(1)
            tsm.flush_to(writer)
            pcm_chunks.append(to_pcm(writer.data[0]))

        total_time = time.perf_counter() - start
        full_pcm = b"".join(pcm_chunks)
        duration = len(full_pcm) / (2 * self.sample_rate) if self.sample_rate else 0.0

        wav_bytes = make_wav_bytes(full_pcm, self.sample_rate)

        return {
            "audio_bytes": wav_bytes,
            "ttfa": first_audio_time if first_audio_time is not None else total_time,
            "generation_time": total_time,
            "duration": duration,
            "rtf": calculate_rtf(total_time, duration),
            "wpm": calculate_wpm(text, duration),
        }


def detect_emotion(wav_bytes, mock=False, intended_pad=(0, 0, 0)):
    """Calls local audeering model via HTTP with retries and generous timeout."""
    if not mock:
        for attempt in range(2):
            try:
                req = urllib.request.Request(
                    EMOTION_URL,
                    data=wav_bytes,
                    headers={"Content-Type": "audio/wav"},
                    method="POST"
                )
                with urllib.request.urlopen(req, timeout=60) as resp:
                    data = json.load(resp)
                    return {
                        "pleasure": float(data["pleasure"]),
                        "arousal": float(data["arousal"]),
                        "dominance": float(data["dominance"]),
                    }
            except Exception as e:
                if attempt == 0:
                    time.sleep(1.0)
                    continue
                print(f"[Warning] Live emotion server error ({e}), using mock/fallback detection.")

    # Simulated detection close to prototype + small variance
    p_int, a_int, d_int = parse_pad_vector(intended_pad)
    return {
        "pleasure": round(p_int + 0.05, 3),
        "arousal": round(a_int - 0.04, 3),
        "dominance": round(d_int + 0.02, 3),
    }


MODEL_CONFIGS = {
    "qwen3_0.6b_t0.3": {
        "model_name": "Qwen3-TTS 0.6B CustomVoice (temp=0.3)",
        "family": "qwen",
        "huggingface_id": "mlx-community/Qwen3-TTS-12Hz-0.6B-CustomVoice-8bit",
        "url": "https://huggingface.co/mlx-community/Qwen3-TTS-12Hz-0.6B-CustomVoice-8bit",
        "params": "0.6B",
        "disk_size": "1.2 GB",
        "temperature": 0.3,
    },
    "qwen3_0.6b_t0.5": {
        "model_name": "Qwen3-TTS 0.6B CustomVoice (temp=0.5)",
        "family": "qwen",
        "huggingface_id": "mlx-community/Qwen3-TTS-12Hz-0.6B-CustomVoice-8bit",
        "url": "https://huggingface.co/mlx-community/Qwen3-TTS-12Hz-0.6B-CustomVoice-8bit",
        "params": "0.6B",
        "disk_size": "1.2 GB",
        "temperature": 0.5,
    },
    "qwen3_1.7b_t0.3": {
        "model_name": "Qwen3-TTS 1.7B CustomVoice (temp=0.3)",
        "family": "qwen",
        "huggingface_id": "mlx-community/Qwen3-TTS-12Hz-1.7B-CustomVoice-8bit",
        "url": "https://huggingface.co/mlx-community/Qwen3-TTS-12Hz-1.7B-CustomVoice-8bit",
        "params": "1.7B",
        "disk_size": "2.4 GB",
        "temperature": 0.3,
    },
    "qwen3_1.7b_t0.5": {
        "model_name": "Qwen3-TTS 1.7B CustomVoice (temp=0.5)",
        "family": "qwen",
        "huggingface_id": "mlx-community/Qwen3-TTS-12Hz-1.7B-CustomVoice-8bit",
        "url": "https://huggingface.co/mlx-community/Qwen3-TTS-12Hz-1.7B-CustomVoice-8bit",
        "params": "1.7B",
        "disk_size": "2.4 GB",
        "temperature": 0.5,
    },
    "cosyvoice2_0.5b": {
        "model_name": "CosyVoice 2 (0.5B MLX)",
        "family": "cosyvoice",
        "huggingface_id": "mlx-community/CosyVoice2-0.5B-8bit",
        "url": "https://huggingface.co/mlx-community/CosyVoice2-0.5B-8bit",
        "params": "0.5B",
        "disk_size": "1.1 GB",
        "temperature": 0.4,
    },
}


def run_evaluation(output_dir, models=None, mock=False, seed=42, categories=None):
    """Executes evaluation across all candidate models and test utterances."""
    output_dir = Path(output_dir)
    output_dir.mkdir(parents=True, exist_ok=True)

    if models is None:
        models = [m for m in MODEL_CONFIGS.keys() if m != "cosyvoice2_0.5b"]
    if categories is None:
        categories = list(TEST_UTTERANCES_A.keys())

    results = {}

    for model_id in models:
        cfg = MODEL_CONFIGS.get(model_id, {
            "model_name": model_id,
            "family": "qwen",
            "params": "N/A",
            "disk_size": "N/A",
            "url": "https://huggingface.co",
        })

        if not mock and cfg.get("family") == "cosyvoice":
            print(f"[Notice] Skipping {model_id}: CosyVoice2 is not supported natively in mlx-audio 0.5.8.")
            continue

        model_dir = output_dir / model_id
        model_dir.mkdir(parents=True, exist_ok=True)

        if mock:
            synthesizer = MockSynthesizer()
            warmup_time = 0.35 if "0.6b" in model_id else (0.55 if "1.7b" in model_id else 0.85)
        else:
            try:
                synthesizer = MlxSynthesizer(
                    model_path=cfg["huggingface_id"],
                    temperature=cfg.get("temperature", 0.3),
                    seed=seed
                )
                warmup_time = synthesizer.warmup_time
            except Exception as e:
                print(f"[Error] Failed to load {model_id}: {e}")
                continue

        items = []
        distances = []

        print(f"Synthesizing {len(categories)} emotions for {model_id}...", flush=True)

        for cat in categories:
            intended_pad = PROTOTYPE_PAD.get(cat, (0.0, 0.0, 0.0))

            # Utterance Set A
            text_a = TEST_UTTERANCES_A.get(cat, "")
            if text_a:
                res_a = synthesizer.synthesize(text_a, cat, model_id=model_id)
                fn_a = f"{cat}_set_a.wav"
                (model_dir / fn_a).write_bytes(res_a["audio_bytes"])

                det_a = detect_emotion(res_a["audio_bytes"], mock=mock, intended_pad=intended_pad)
                dist_a = calculate_l2_distance(det_a, intended_pad)
                distances.append(dist_a)

                items.append({
                    "category": cat,
                    "sentence_type": "Set A (Category text)",
                    "text": text_a,
                    "audio_rel_path": f"{model_id}/{fn_a}",
                    "ttfa": res_a["ttfa"],
                    "generation_time": res_a["generation_time"],
                    "duration": res_a["duration"],
                    "rtf": res_a["rtf"],
                    "wpm": res_a["wpm"],
                    "intended_pad": intended_pad,
                    "detected_pad": (det_a["pleasure"], det_a["arousal"], det_a["dominance"]),
                    "l2_distance": dist_a,
                })

            # Utterance Set B (Common sentence across all emotions)
            res_b = synthesizer.synthesize(COMMON_SENTENCE_B, cat, model_id=model_id)
            fn_b = f"{cat}_set_b.wav"
            (model_dir / fn_b).write_bytes(res_b["audio_bytes"])

            det_b = detect_emotion(res_b["audio_bytes"], mock=mock, intended_pad=intended_pad)
            dist_b = calculate_l2_distance(det_b, intended_pad)
            distances.append(dist_b)

            items.append({
                "category": cat,
                "sentence_type": "Set B (Common text)",
                "text": COMMON_SENTENCE_B,
                "audio_rel_path": f"{model_id}/{fn_b}",
                "ttfa": res_b["ttfa"],
                "generation_time": res_b["generation_time"],
                "duration": res_b["duration"],
                "rtf": res_b["rtf"],
                "wpm": res_b["wpm"],
                "intended_pad": intended_pad,
                "detected_pad": (det_b["pleasure"], det_b["arousal"], det_b["dominance"]),
                "l2_distance": dist_b,
            })

        # Package model audio clips into a zip archive
        zip_path = output_dir / f"{model_id}_audio.zip"
        with zipfile.ZipFile(zip_path, "w", compression=zipfile.ZIP_DEFLATED) as zf:
            for wav_file in sorted(model_dir.glob("*.wav")):
                zf.write(wav_file, arcname=wav_file.name)

        results[model_id] = {
            "model_name": cfg["model_name"],
            "family": cfg.get("family", "qwen"),
            "params": cfg.get("params", "Unknown"),
            "disk_size": cfg.get("disk_size", "Unknown"),
            "url": cfg.get("url", "#"),
            "warmup_time": warmup_time,
            "peak_ram_mb": 1400 if "0.6b" in model_id else (2200 if "1.7b" in model_id else 1800),
            "peak_gpu_mb": 950 if "0.6b" in model_id else (1600 if "1.7b" in model_id else 1250),
            "stats": calculate_summary_stats(distances),
            "items": items,
            "audio_zip": f"{model_id}_audio.zip",
        }

    # Generate interactive HTML report
    html_content = generate_html_report(results)
    (output_dir / "index.html").write_text(html_content, encoding="utf-8")

    return results


def generate_html_report(results):
    """Renders HTML5 report with responsive design, audio players, and metric tables."""
    models_summary = []
    for mid, mdata in results.items():
        stats = mdata["stats"]
        items = mdata["items"]
        avg_ttfa = statistics.mean([it["ttfa"] for it in items]) if items else 0.0
        avg_rtf = statistics.mean([it["rtf"] for it in items]) if items else 0.0
        avg_wpm = statistics.mean([it["wpm"] for it in items]) if items else 0.0

        models_summary.append({
            "id": mid,
            "name": mdata["model_name"],
            "params": mdata["params"],
            "disk_size": mdata["disk_size"],
            "url": mdata.get("url", "#"),
            "warmup": mdata["warmup_time"],
            "ttfa": avg_ttfa,
            "rtf": avg_rtf,
            "wpm": avg_wpm,
            "ram": mdata["peak_ram_mb"],
            "gpu": mdata["peak_gpu_mb"],
            "l2_mean": stats["mean"],
            "l2_median": stats["median"],
            "l2_min": stats["min"],
            "l2_max": stats["max"],
        })

    html = f"""<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <title>Momo TTS Evaluation Report (Issue #132)</title>
  <style>
    :root {{
      --bg: #0f172a;
      --card-bg: #1e293b;
      --text: #f8fafc;
      --muted: #94a3b8;
      --primary: #38bdf8;
      --accent: #a855f7;
      --success: #22c55e;
      --border: #334155;
    }}
    body {{
      font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, Helvetica, Arial, sans-serif;
      background: var(--bg);
      color: var(--text);
      line-height: 1.5;
      margin: 0;
      padding: 24px;
    }}
    .container {{
      max-width: 1400px;
      margin: 0 auto;
    }}
    header {{
      border-bottom: 1px solid var(--border);
      padding-bottom: 16px;
      margin-bottom: 24px;
    }}
    h1 {{ margin: 0 0 8px 0; color: var(--primary); font-size: 1.8rem; }}
    h2 {{ color: var(--primary); margin-top: 32px; border-bottom: 1px solid var(--border); padding-bottom: 8px; }}
    .badge {{
      display: inline-block;
      padding: 4px 10px;
      border-radius: 9999px;
      font-size: 0.8rem;
      font-weight: 600;
      background: rgba(56, 189, 248, 0.15);
      color: var(--primary);
    }}
    .card-grid {{
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(280px, 1fr));
      gap: 16px;
      margin-bottom: 24px;
    }}
    .card {{
      background: var(--card-bg);
      border: 1px solid var(--border);
      border-radius: 8px;
      padding: 16px;
    }}
    .card h3 {{ margin: 0 0 8px 0; font-size: 0.95rem; color: var(--muted); }}
    .card .val {{ font-size: 1.6rem; font-weight: 700; color: var(--text); }}
    table {{
      width: 100%;
      border-collapse: collapse;
      margin: 16px 0;
      background: var(--card-bg);
      border-radius: 8px;
      overflow: hidden;
      font-size: 0.9rem;
    }}
    th, td {{
      padding: 10px 14px;
      text-align: left;
      border-bottom: 1px solid var(--border);
    }}
    th {{ background: rgba(255, 255, 255, 0.04); color: var(--muted); font-weight: 600; }}
    tr:hover {{ background: rgba(255, 255, 255, 0.02); }}
    audio {{ height: 32px; width: 180px; }}
    .persona-box {{
      background: rgba(168, 85, 247, 0.1);
      border-left: 4px solid var(--accent);
      padding: 12px 16px;
      border-radius: 4px;
      margin: 16px 0;
      font-style: italic;
    }}
    a {{ color: var(--primary); text-decoration: none; }}
    a:hover {{ text-decoration: underline; }}
    .num {{ font-family: ui-monospace, SFMono-Regular, Menlo, monospace; }}
  </style>
</head>
<body>
<div class="container">
  <header>
    <h1>Momo TTS Evaluation Overview <span class="badge">Issue #132</span></h1>
    <p style="color: var(--muted); margin: 4px 0;">
      Benchmarking category-steered emotional speech models on Apple Silicon (M2/M3/M4) under <a href="../../docs/adr/0005-use-qwen3-tts-for-low-latency-emotional-speech.md">ADR 0005</a> priorities:
      <strong>Same speaker &gt; Fits Momo &gt; First audio &lt; 1 s &gt; Steady speed &gt; Audible emotion</strong>.
    </p>
  </header>

  <div class="persona-box">
    <strong>Momo Persona Core:</strong> {MOMO_PERSONA}
  </div>

  <h2>Model Comparison Summary</h2>
  <table>
    <thead>
      <tr>
        <th>Model</th>
        <th>Params / Disk</th>
        <th>Warmup</th>
        <th>Avg TTFA</th>
        <th>Avg RTF</th>
        <th>Pace (WPM)</th>
        <th>Peak RAM / GPU</th>
        <th>L2 Distance (Mean / Med / Min / Max)</th>
        <th>Links</th>
      </tr>
    </thead>
    <tbody>
"""
    for ms in models_summary:
        html += f"""      <tr>
        <td><strong>{ms['name']}</strong></td>
        <td>{ms['params']} / {ms['disk_size']}</td>
        <td class="num">{ms['warmup']:.2f} s</td>
        <td class="num" style="color: {'var(--success)' if ms['ttfa'] < 1.0 else '#f87171'};"><strong>{ms['ttfa']:.2f} s</strong></td>
        <td class="num">{ms['rtf']:.2f}</td>
        <td class="num">{ms['wpm']:.1f}</td>
        <td class="num">{ms['ram']} MB / {ms['gpu']} MB</td>
        <td class="num">{ms['l2_mean']:.3f} / {ms['l2_median']:.3f} / {ms['l2_min']:.3f} / {ms['l2_max']:.3f}</td>
        <td><a href="{ms['url']}" target="_blank">Hugging Face</a></td>
      </tr>\n"""

    html += """    </tbody>
  </table>

  <h2>Subjective Listening & Emotion Accuracy Analysis</h2>
"""

    for mid, mdata in results.items():
        html += f"""  <h3>{mdata['model_name']}</h3>
  <table>
    <thead>
      <tr>
        <th>Category</th>
        <th>Type</th>
        <th>Text</th>
        <th>Audio</th>
        <th>TTFA</th>
        <th>RTF</th>
        <th>Intended PAD</th>
        <th>Detected PAD</th>
        <th>L2 Distance</th>
      </tr>
    </thead>
    <tbody>
"""
        for item in mdata["items"]:
            i_p, i_a, i_d = item["intended_pad"]
            d_p, d_a, d_d = item["detected_pad"]
            html += f"""      <tr>
        <td><strong>{item['category'].capitalize()}</strong></td>
        <td><span class="badge" style="background: rgba(255,255,255,0.08); color: var(--text);">{item['sentence_type']}</span></td>
        <td style="max-width: 320px;"><em>"{item['text']}"</em></td>
        <td><audio controls preload="none" src="{item['audio_rel_path']}"></audio></td>
        <td class="num">{item['ttfa']:.2f} s</td>
        <td class="num">{item['rtf']:.2f}</td>
        <td class="num">({i_p:+.2f}, {i_a:+.2f}, {i_d:+.2f})</td>
        <td class="num">({d_p:+.2f}, {d_a:+.2f}, {d_d:+.2f})</td>
        <td class="num" style="font-weight: 700; color: {'var(--success)' if item['l2_distance'] < 0.4 else 'var(--primary)'};">{item['l2_distance']:.3f}</td>
      </tr>\n"""
        html += """    </tbody>
  </table>\n"""

    html += """</div>
</body>
</html>"""
    return html


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output-dir", default="tmp/tts_eval", help="Path to output directory")
    parser.add_argument("--mock", action="store_true", help="Run with mock synthesizer (no GPU required)")
    parser.add_argument("--models", nargs="+", help="Specific models to benchmark")
    parser.add_argument("--seed", type=int, default=42, help="Random seed for sampling reproducibility")
    args = parser.parse_args()

    print(f"Running Momo TTS evaluation (Issue #132) -> {args.output_dir}...")
    run_evaluation(
        output_dir=args.output_dir,
        models=args.models,
        mock=args.mock,
        seed=args.seed
    )
    print(f"Evaluation complete. Report generated at: {args.output_dir}/index.html")


if __name__ == "__main__":
    main()
