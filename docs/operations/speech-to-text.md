# Speech-to-text

[whisper.cpp](https://github.com/ggml-org/whisper.cpp) as a small HTTP server on port 8080, on the Apple GPU through Metal. Why: [ADR 0001](../adr/0001-use-whisper-for-speech-to-text.md), [ADR 0002](../adr/0002-run-speech-to-text-on-the-laptop.md).

## Install

```sh
brew install whisper-cpp

# large-v3-turbo, quantized (~550 MB, good for German too)
curl -L -o ~/models/ggml-large-v3-turbo-q5_0.bin --create-dirs \
  https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q5_0.bin

# Silero v5.1.2 voice activity detection (0.9 MB)
curl -L -o ~/models/ggml-silero-v5.1.2.bin --create-dirs \
  https://huggingface.co/ggml-org/whisper-vad/resolve/main/ggml-silero-v5.1.2.bin
```

## Run

`./start-xr-claw-services.sh` runs it. By hand:

```sh
whisper-server -m ~/models/ggml-large-v3-turbo-q5_0.bin -l en --port 8080 --vad -vm ~/models/ggml-silero-v5.1.2.bin
```

| Flag | Why |
| --- | --- |
| `-l en` | default language (`de`, `auto`). The client sends the STT tab's language with every request, so this only matters for other clients. |
| `--vad -vm <model>` | drops everything that is not speech. Without it Whisper invents text for silence ("Thank you.", "*gunshot*"); with it silence returns empty text, which the client does not send. The start script stops if the model file is missing. |

It listens on `127.0.0.1` only; the headset reaches it through `adb reverse` in cable mode, or Caddy's `/whisper` in Wi-Fi mode ([Operations](README.md#cable-mode-and-wi-fi-mode)). The startup log should mention Metal.

## Test

```sh
curl -F file=@TestAudio/jfk.wav -F response_format=json http://127.0.0.1:8080/inference
# {"text": "And so, my fellow Americans, ask not what your country can do for you, ..."}
```

`jfk.wav` is whisper.cpp's 11 s English sample (16 kHz mono): run the server with `-l en` or `-l auto` for it.

How the client cuts utterances and queues them: [Pipeline](../developers/pipeline.md).
