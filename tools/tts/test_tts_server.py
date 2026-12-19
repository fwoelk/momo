# /// script
# requires-python = ">=3.10,<3.13"
# dependencies = ["mlx-audio==0.5.8", "audiotsm==0.1.2", "numpy"]
# ///
"""Tests of the TTS server configuration, Synthesizer parameterization, and HTTP token checks.

Usage:
  uv run tools/tts/test_tts_server.py
"""
import json
import os
import sys
import threading
import types
import unittest
from unittest.mock import MagicMock, patch
import urllib.error
import urllib.request
from http.server import HTTPServer

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from tts_server import make_handler, register_qwen3_tts_config, max_tokens_for, parse_args, Synthesizer, MAX_TOKENS


class ConfigTest(unittest.TestCase):
    def test_default_cli_arguments_match_issue_132_decision(self):
        args = parse_args([])
        self.assertEqual(args.model, "mlx-community/Qwen3-TTS-12Hz-1.7B-CustomVoice-8bit")
        self.assertEqual(args.temperature, 0.3)
        self.assertEqual(args.seed, 42)
        self.assertEqual(args.voice, "aiden")
        self.assertEqual(args.speed, 1.0)

    def test_custom_cli_arguments_can_override_defaults(self):
        args = parse_args([
            "--model", "mlx-community/Qwen3-TTS-12Hz-0.6B-CustomVoice-8bit",
            "--temperature", "0.5",
            "--seed", "99",
            "--voice", "ryan",
            "--speed", "1.2",
            "--port", "8200",
            "--host", "0.0.0.0",
            "--require-token",
        ])
        self.assertEqual(args.model, "mlx-community/Qwen3-TTS-12Hz-0.6B-CustomVoice-8bit")
        self.assertEqual(args.temperature, 0.5)
        self.assertEqual(args.seed, 99)
        self.assertEqual(args.voice, "ryan")
        self.assertEqual(args.speed, 1.2)
        self.assertEqual(args.port, 8200)
        self.assertEqual(args.host, "0.0.0.0")
        self.assertTrue(args.require_token)


class SynthesizerTest(unittest.TestCase):
    def test_synthesizer_passes_temperature_and_seed(self):
        mock_model = MagicMock()
        mock_model.sample_rate = 24000
        mock_model.get_supported_speakers.return_value = ["aiden", "ryan"]

        # Fake generate result with 0.1s audio chunk
        fake_chunk = MagicMock()
        fake_chunk.audio = [0.0] * 2400
        mock_model.generate.return_value = [fake_chunk]

        mock_utils = types.ModuleType("mlx_audio.tts.utils")
        mock_utils.load_model = MagicMock(return_value=mock_model)

        mock_mx = types.ModuleType("mlx.core")
        mock_mx.random = MagicMock()

        with patch.dict("sys.modules", {
            "mlx_audio": types.ModuleType("mlx_audio"),
            "mlx_audio.tts": types.ModuleType("mlx_audio.tts"),
            "mlx_audio.tts.utils": mock_utils,
            "mlx": types.ModuleType("mlx"),
            "mlx.core": mock_mx,
        }):
            synth = Synthesizer(
                voice="aiden",
                speed=1.0,
                model_path="mlx-community/Qwen3-TTS-12Hz-1.7B-CustomVoice-8bit",
                temperature=0.3,
                seed=42
            )
            self.assertEqual(synth.model_path, "mlx-community/Qwen3-TTS-12Hz-1.7B-CustomVoice-8bit")
            self.assertEqual(synth.temperature, 0.3)
            self.assertEqual(synth.seed, 42)

            chunks = list(synth("Hello world, this is a test.", "Joyful, happy and cheerful."))
            self.assertGreater(len(chunks), 0)

            # Check that mx seed was set per call
            mock_mx.random.seed.assert_called_with(42)

            # Check that per-request parameters override defaults
            mock_model.generate.reset_mock()
            chunks2 = list(synth("Bonjour", "Calm.", speaker="ryan", temperature=0.6, language="french"))
            self.assertGreater(len(chunks2), 0)
            mock_model.generate.assert_called_once()
            _, kwargs2 = mock_model.generate.call_args
            self.assertEqual(kwargs2.get("temperature"), 0.6)
            self.assertEqual(kwargs2.get("voice"), "ryan")
            self.assertEqual(kwargs2.get("lang_code"), "french")

    def test_synthesizer_lazily_loads_and_caches_models(self):
        mock_model_17 = MagicMock()
        mock_model_17.sample_rate = 24000
        mock_model_17.get_supported_speakers.return_value = ["aiden", "ryan", "serena"]
        fake_chunk_17 = MagicMock()
        fake_chunk_17.audio = [0.0] * 2400
        mock_model_17.generate.return_value = [fake_chunk_17]

        mock_model_06 = MagicMock()
        mock_model_06.sample_rate = 24000
        mock_model_06.get_supported_speakers.return_value = ["aiden", "ryan"]
        fake_chunk_06 = MagicMock()
        fake_chunk_06.audio = [0.0] * 2400
        mock_model_06.generate.return_value = [fake_chunk_06]

        mock_utils = types.ModuleType("mlx_audio.tts.utils")

        def fake_load_model(model_name):
            if "0.6B" in model_name:
                return mock_model_06
            return mock_model_17

        mock_utils.load_model = MagicMock(side_effect=fake_load_model)

        mock_mx = types.ModuleType("mlx.core")
        mock_mx.random = MagicMock()

        with patch.dict("sys.modules", {
            "mlx_audio": types.ModuleType("mlx_audio"),
            "mlx_audio.tts": types.ModuleType("mlx_audio.tts"),
            "mlx_audio.tts.utils": mock_utils,
            "mlx": types.ModuleType("mlx"),
            "mlx.core": mock_mx,
        }):
            synth = Synthesizer(
                voice="aiden",
                speed=1.0,
                model_path="mlx-community/Qwen3-TTS-12Hz-1.7B-CustomVoice-8bit",
            )
            # Initial load called once for 1.7B
            self.assertEqual(mock_utils.load_model.call_count, 1)

            # Request using default model does not trigger load_model again
            list(synth("Hello", "Joyful."))
            self.assertEqual(mock_utils.load_model.call_count, 1)

            # Request with 0.6B triggers load_model for 0.6B
            list(synth("Hello", "Joyful.", model="Qwen3-TTS 0.6B CustomVoice"))
            self.assertEqual(mock_utils.load_model.call_count, 2)

            # Subsequent request with 0.6B uses cached model in memory
            list(synth("Again", "Joyful.", model="Qwen3-TTS 0.6B CustomVoice"))
            self.assertEqual(mock_utils.load_model.call_count, 2)


class Qwen3TtsConfigTest(unittest.TestCase):
    def test_transformers_knows_the_model_type_afterwards(self):
        from transformers import AutoConfig
        register_qwen3_tts_config()
        register_qwen3_tts_config()
        self.assertEqual(AutoConfig.for_model("qwen3_tts").model_type, "qwen3_tts")

    def test_a_type_that_transformers_already_knows_is_kept(self):
        from transformers.models.auto.configuration_auto import CONFIG_MAPPING
        known = CONFIG_MAPPING["llama"]
        with patch.dict(CONFIG_MAPPING._extra_content, {"qwen3_tts": known}):
            register_qwen3_tts_config()
            self.assertIs(CONFIG_MAPPING["qwen3_tts"], known)


class MaxTokensTest(unittest.TestCase):
    """A runaway generation (#198) stops after a few times what the text needs, not at the model's 4096 tokens (328 s)."""

    def test_a_sentence_gets_a_few_times_the_tokens_it_needs(self):
        # "I'm doing well, thank you, but I don't recognise this voice." (60 characters) is spoken in 3.4 s, 43 tokens.
        tokens = max_tokens_for("I'm doing well, thank you, but I don't recognise this voice.")
        self.assertGreaterEqual(tokens, 3 * 43)
        self.assertLessEqual(tokens, 12 * 43)

    def test_longer_text_gets_more_tokens_up_to_the_models_limit(self):
        self.assertLess(max_tokens_for("Hi."), max_tokens_for("Hello there, how are you doing today?"))
        self.assertEqual(max_tokens_for("x" * 100000), MAX_TOKENS)

    def test_even_the_shortest_text_gets_room_to_be_spoken(self):
        self.assertGreaterEqual(max_tokens_for("Oh"), 25)   # 2 s at 12.5 tokens per second

    def test_the_synthesizer_passes_the_limit_to_the_model(self):
        mock_model = MagicMock()
        mock_model.sample_rate = 24000
        mock_model.get_supported_speakers.return_value = ["aiden"]
        chunk = MagicMock()
        chunk.audio = [0.0] * 2400
        mock_model.generate.return_value = [chunk]
        mock_utils = types.ModuleType("mlx_audio.tts.utils")
        mock_utils.load_model = MagicMock(return_value=mock_model)
        mock_mx = types.ModuleType("mlx.core")
        mock_mx.random = MagicMock()
        with patch.dict("sys.modules", {
            "mlx_audio": types.ModuleType("mlx_audio"),
            "mlx_audio.tts": types.ModuleType("mlx_audio.tts"),
            "mlx_audio.tts.utils": mock_utils,
            "mlx": types.ModuleType("mlx"),
            "mlx.core": mock_mx,
        }):
            text = "I'm doing well, thank you, but I don't recognise this voice."
            list(Synthesizer()(text, "Calm and relaxed."))
            _, kwargs = mock_model.generate.call_args
            self.assertEqual(kwargs.get("max_tokens"), max_tokens_for(text))


class Synthesize:
    sample_rate = 24000

    def __call__(self, text, instruct):
        yield b"\x00\x01\x02\x03"


class TokenTest(unittest.TestCase):
    def serve(self, token):
        server = HTTPServer(("127.0.0.1", 0), make_handler(Synthesize(), token))
        server.RequestHandlerClass.log_message = lambda *args: None
        threading.Thread(target=server.serve_forever, daemon=True).start()
        self.addCleanup(server.server_close)
        self.addCleanup(server.shutdown)
        self.url = f"http://127.0.0.1:{server.server_address[1]}/tts"

    def post(self, authorization=None):
        headers = {"Authorization": authorization} if authorization else {}
        request = urllib.request.Request(self.url, json.dumps({"text": "Hi", "instruct": "Neutral, even tone."}).encode(), headers, method="POST")
        try:
            with urllib.request.urlopen(request) as r:
                return r.status, r.read()
        except urllib.error.HTTPError as e:
            return e.code, e.read()

    def test_without_the_token_or_with_a_wrong_one_the_answer_is_401(self):
        self.serve("secret")
        for authorization in (None, "Bearer wrong", "secret"):
            self.assertEqual(self.post(authorization)[0], 401, authorization)

    def test_a_large_request_without_the_token_gets_the_401_too(self):
        self.serve("secret")
        request = urllib.request.Request(self.url, b"\0" * 5_000_000, method="POST")
        with self.assertRaises(urllib.error.HTTPError) as e:
            urllib.request.urlopen(request)
        self.assertEqual(e.exception.code, 401)

    def test_with_the_token_as_a_bearer_header_the_speech_streams(self):
        self.serve("secret")
        self.assertEqual(self.post("Bearer secret"), (200, b"\x00\x01\x02\x03"))

    def test_without_a_token_configured_no_header_is_needed(self):
        self.serve(None)
        self.assertEqual(self.post()[0], 200)


class HealthCheckTest(unittest.TestCase):
    def setUp(self):
        self.log = []
        server = HTTPServer(("127.0.0.1", 0), make_handler(Synthesize(), "secret"))
        server.RequestHandlerClass.log_message = lambda handler, fmt, *args: self.log.append(fmt % args)
        threading.Thread(target=server.serve_forever, daemon=True).start()
        self.addCleanup(server.server_close)
        self.addCleanup(server.shutdown)
        self.url = f"http://127.0.0.1:{server.server_address[1]}"

    def get(self, path):
        try:
            with urllib.request.urlopen(self.url + path) as r:
                return r.status
        except urllib.error.HTTPError as e:
            return e.code

    def test_get_root_answers_200_without_the_token_and_is_not_logged(self):
        self.assertEqual(self.get("/"), 200)
        self.assertEqual(self.log, [])

    def test_other_paths_still_need_the_token_and_are_logged(self):
        self.assertEqual(self.get("/tts"), 401)
        self.assertEqual(len(self.log), 1)


class InstructTest(unittest.TestCase):
    """The server speaks the style instruction it gets; it words no emotion itself."""

    def serve(self):
        self.spoken = []
        spoken = self.spoken

        class Recording:
            sample_rate = 24000

            def __call__(self, text, instruct, **kwargs):
                spoken.append((text, instruct, kwargs))
                yield b"\x00\x01"

        server = HTTPServer(("127.0.0.1", 0), make_handler(Recording()))
        server.RequestHandlerClass.log_message = lambda *args: None
        threading.Thread(target=server.serve_forever, daemon=True).start()
        self.addCleanup(server.server_close)
        self.addCleanup(server.shutdown)
        self.url = f"http://127.0.0.1:{server.server_address[1]}/tts"

    def post(self, body):
        request = urllib.request.Request(self.url, json.dumps(body).encode(), method="POST")
        try:
            with urllib.request.urlopen(request) as r:
                return r.status, r.read()
        except urllib.error.HTTPError as e:
            return e.code, e.read()

    def test_the_instruction_is_spoken_as_given(self):
        self.serve()
        status, _ = self.post({"text": " Hello. ", "instruct": "Slightly sad and quiet."})
        self.assertEqual(status, 200)
        self.assertEqual(len(self.spoken), 1)
        self.assertEqual(self.spoken[0][0], "Hello.")
        self.assertEqual(self.spoken[0][1], "Slightly sad and quiet.")

    def test_a_request_without_an_instruction_is_a_400(self):
        self.serve()
        self.assertEqual(self.post({"text": "Hello."})[0], 400)
        self.assertEqual(self.spoken, [])

    def test_pad_fields_are_no_substitute_for_the_instruction(self):
        self.serve()
        self.assertEqual(self.post({"text": "Hello.", "pleasure": 0.5, "arousal": 0, "dominance": 0})[0], 400)

    def test_an_empty_or_blank_or_non_text_instruction_is_a_400(self):
        self.serve()
        for instruct in ("", "   ", 5, None):
            self.assertEqual(self.post({"text": "Hello.", "instruct": instruct})[0], 400, instruct)

    def test_an_instruction_of_over_500_characters_is_a_400_but_500_is_fine(self):
        self.serve()
        self.assertEqual(self.post({"text": "Hello.", "instruct": "x" * 501})[0], 400)
        self.assertEqual(self.post({"text": "Hello.", "instruct": "x" * 500})[0], 200)

    def test_optional_parameters_passed_in_request_reach_synthesizer(self):
        self.serve()
        status, _ = self.post({
            "text": "Hello.",
            "instruct": "Neutral.",
            "speaker": "ryan",
            "speed": 1.2,
            "temperature": 0.5,
            "language": "french",
            "model": "Qwen3-TTS 0.6B CustomVoice"
        })
        self.assertEqual(status, 200)
        self.assertEqual(len(self.spoken), 1)
        text, inst, kwargs = self.spoken[0]
        self.assertEqual(text, "Hello.")
        self.assertEqual(inst, "Neutral.")
        self.assertEqual(kwargs.get("speaker"), "ryan")
        self.assertEqual(kwargs.get("speed"), 1.2)
        self.assertEqual(kwargs.get("temperature"), 0.5)
        self.assertEqual(kwargs.get("language"), "french")
        self.assertEqual(kwargs.get("model"), "Qwen3-TTS 0.6B CustomVoice")

    def test_request_omitting_optional_parameters_leaves_kwargs_none(self):
        self.serve()
        status, _ = self.post({"text": "Hello.", "instruct": "Neutral."})
        self.assertEqual(status, 200)
        _, _, kwargs = self.spoken[0]
        self.assertIsNone(kwargs.get("model"))
        self.assertIsNone(kwargs.get("speaker"))
        self.assertIsNone(kwargs.get("speed"))
        self.assertIsNone(kwargs.get("temperature"))
        self.assertIsNone(kwargs.get("language"))


class MachineWideTokenTest(unittest.TestCase):
    def test_load_token_honors_config_dir(self):
        import tempfile
        import tts_server

        with tempfile.TemporaryDirectory() as tmp:
            with open(os.path.join(tmp, "OpenClawToken.txt"), "w") as f:
                f.write("tts-shared-token\n")
            env = {k: v for k, v in os.environ.items() if k != "OPENCLAW_GATEWAY_TOKEN"}
            env["XRCLAW_CONFIG_DIR"] = tmp
            with patch.dict(os.environ, env, clear=True):
                self.assertEqual(tts_server.load_token(), "tts-shared-token")


class BindTest(unittest.TestCase):
    def test_binding_looks_up_no_name(self):
        # macOS takes that lookup for use of the local network and asks every new account to allow "Python" (#458).
        from unittest.mock import patch
        import tts_server

        with patch("socket.getfqdn") as getfqdn:
            server = tts_server.Server(("127.0.0.1", 0), None)
            server.server_close()
        getfqdn.assert_not_called()
        self.assertEqual(server.server_name, "127.0.0.1")


if __name__ == "__main__":
    unittest.main()
