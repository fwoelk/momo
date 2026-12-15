# Speech-to-text

Speech recognition runs locally with [whisper.cpp](https://github.com/ggml-org/whisper.cpp) as a small HTTP server. On Apple Silicon it uses Metal for GPU acceleration. The reasoning is in [ADR 0001](../adr/0001-use-whisper-for-speech-to-text.md) and [ADR 0002](../adr/0002-run-speech-to-text-on-the-laptop.md).

## Installation

```sh
brew install whisper-cpp

# Model: large-v3-turbo, quantized (~550 MB, good quality incl. German)
curl -L -o ~/models/ggml-large-v3-turbo-q5_0.bin --create-dirs \
  https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q5_0.bin

# Voice activity detection model: Silero v5.1.2 (0.9 MB)
curl -L -o ~/models/ggml-silero-v5.1.2.bin --create-dirs \
  https://huggingface.co/ggml-org/whisper-vad/resolve/main/ggml-silero-v5.1.2.bin
```

## Startup

```sh
whisper-server -m ~/models/ggml-large-v3-turbo-q5_0.bin -l en --port 8080 --vad -vm ~/models/ggml-silero-v5.1.2.bin
```

* `-l en` sets the language; use `de`, or `auto` for automatic detection. The XR Claw client overrides it per request with the language of the TTS tab (#302), so `-l` only matters for other clients.
* `--vad -vm <model>` lets the server's own voice activity detection remove everything that is not speech. Without it, Whisper invents text for silence and noise ("Thank you.", "*gunshot*"); with it, they return an empty text, which the client does not send. `start-xr-claw-services.sh` stops with a message if the model file is missing.
* By default the server only listens on `127.0.0.1`, which is enough for the Unity Editor. To reach it from an XR headset, add `--host 0.0.0.0` (the server is then reachable by everyone on the network).
* The startup log should mention Metal, which confirms GPU use.

## Test

```sh
curl -F file=@TestAudio/jfk.wav -F response_format=json http://127.0.0.1:8080/inference
```

`TestAudio/jfk.wav` is the 11 s English sample from the whisper.cpp repo (16 kHz mono). Start the server with `-l en` or `-l auto` for this clip. The response looks like `{"text": "And so, my fellow Americans, ask not what your country can do for you, ..."}`.

## In the conversation

The client cuts the microphone signal into utterances itself and sends each one here; what the user experiences is in [users/using-momo.md](../users/using-momo.md). The voice activity detection, the queues and the VAD tab of the settings window are described in [developers/pipeline.md](../developers/pipeline.md).
