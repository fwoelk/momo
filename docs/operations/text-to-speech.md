# Text-to-speech

[Qwen3-TTS](https://huggingface.co/Qwen/Qwen3-TTS-12Hz-1.7B-CustomVoice) 1.7B CustomVoice (Apache 2.0) on [mlx-audio](https://github.com/Blaizzy/mlx-audio), on the Apple GPU, as a small HTTP server on port 8100 (`tools/tts/tts_server.py`). The client turns Momo's emotion into a style instruction; the server only speaks it ([Voice](../developers/tts.md)).

## Install

Only [uv](https://docs.astral.sh/uv/): the first `uv run` installs mlx-audio and downloads the model to `~/.cache/huggingface`.

## Run

`./start-xr-claw-services.sh` runs it. By hand:

```sh
uv run tools/tts/tts_server.py   # http://127.0.0.1:8100
```

| Flag | Default | Meaning |
| --- | --- | --- |
| `--model <id>` | `mlx-community/Qwen3-TTS-12Hz-1.7B-CustomVoice-8bit` | the model |
| `--voice <name>` | `aiden` | a preset speaker (`ryan` is also native English). Emotion instructions work only with presets. |
| `--speed <factor>` | `1` | faster at the same pitch, since the model has no speed setting: WSOLA time-stretching chunk by chunk ([audiotsm](https://github.com/Muges/audiotsm), MIT); cuts the last 60–80 ms of each sentence ([ADR 0005](../adr/0005-use-qwen3-tts-for-low-latency-emotional-speech.md)) |
| `--temperature <val>` | `0.3` | sampling temperature; low avoids pace jitter |
| `--seed <int>` | `42` | reproducible output |

It listens on `127.0.0.1` only; in Wi-Fi mode Caddy serves it as `/tts` ([Operations](README.md#cable-mode-and-wi-fi-mode)).

## Test

```sh
curl -o test.pcm -d '{"text": "Good news, the build finished without errors.", "instruct": "Very joyful, happy and cheerful."}' http://127.0.0.1:8100/tts
ffmpeg -f s16le -ar 24000 -ch_layout mono -i test.pcm test.wav && afplay test.wav
uv run tools/tts/test_tts_server.py    # the server's tests
```

The answer streams raw 16-bit little-endian mono PCM at 24 kHz (`audio/L16;rate=24000;channels=1`) while it is generated. The server logs the instruction, the time to the first chunk and the total time.
