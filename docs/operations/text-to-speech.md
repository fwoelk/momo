# Text-to-speech

OpenClaw's replies are spoken with [Qwen3-TTS](https://huggingface.co/Qwen/Qwen3-TTS-12Hz-1.7B-CustomVoice) 1.7B CustomVoice (Apache 2.0), which runs locally with [mlx-audio](https://github.com/Blaizzy/mlx-audio) on the Apple GPU as a small HTTP server (`tools/tts/tts_server.py`).

The client words the emotion category and intensity as a style instruction and the server only speaks it; how that works, and everything about the voice in Unity, is in [developers/tts.md](../developers/tts.md).

## Installation

Nothing besides uv: `uv run` installs mlx-audio on the first start, and the model (cached in `~/.cache/huggingface`) is downloaded then too.

## Startup

```sh
uv run tools/tts/tts_server.py   # http://127.0.0.1:8100
```

* `--model <id>` selects the model (default `mlx-community/Qwen3-TTS-12Hz-1.7B-CustomVoice-8bit`).
* `--voice <name>` selects one of the model's preset speakers (default `aiden`; `ryan` is also a native English speaker). Emotion instructions only work with these voices.
* `--speed <factor>` makes the speech faster while keeping its pitch (default 1, the model's own pace; the stretch cuts off the last 60 to 80 ms of every sentence, see [ADR 0005](../adr/0005-use-qwen3-tts-for-low-latency-emotional-speech.md)). The model has no speed setting, so the server time-stretches the audio chunk by chunk with WSOLA ([audiotsm](https://github.com/Muges/audiotsm), MIT).
* `--temperature <val>` sets the sampling temperature (default `0.3`, eliminating pace jitter).
* `--seed <int>` sets the random seed for reproducible generation (default `42`).
* `--host 0.0.0.0` makes it reachable from a headset (and everyone else on the network).

## Test

```sh
curl -o test.pcm -d '{"text": "Good news, the build finished without errors.", "instruct": "Very joyful, happy and cheerful."}' http://127.0.0.1:8100/tts
ffmpeg -f s16le -ar 24000 -ch_layout mono -i test.pcm test.wav && afplay test.wav
```

The response is raw 16-bit little-endian mono PCM at 24 kHz (`Content-Type: audio/L16;rate=24000;channels=1`), sent in chunks while the speech is generated. The server logs the instruction it used, when the first chunk was ready and how long it took.

The server's tests:

```sh
uv run tools/tts/test_tts_server.py
```
