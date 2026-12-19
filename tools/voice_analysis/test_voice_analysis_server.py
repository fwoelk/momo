# /// script
# requires-python = ">=3.10,<3.13"
# dependencies = ["torch>=2.9", "torchaudio>=2.9", "transformers", "numpy", "speechbrain"]
# ///
"""Tests of the voice analysis server's user endpoints, without models and without SSH.

Usage:
  uv run tools/voice_analysis/test_voice_analysis_server.py
"""
import json
import os
import subprocess
import sys
import tempfile
import threading
import unittest
import urllib.error
import urllib.request
from http.server import HTTPServer

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from voice_analysis_server import Users, UtteranceLogFile, make_handler, user_memory_deleter, VOICEPRINT_SIZE, AGENT_WORKSPACES, gateway_ssh


class UsersServerTestCase(unittest.TestCase):
    """A server with the stored users Anna and jane, which deletes user memory with self.user_memory_deleter()."""
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.path = os.path.join(self.dir.name, "voiceprints.json")
        self.users = Users(self.path)
        print_ = np.ones(VOICEPRINT_SIZE, dtype=np.float32)
        self.users.add("Anna", [print_, print_, print_])
        self.users.add("jane", [print_])
        self.server = HTTPServer(("127.0.0.1", 0), make_handler(None, None, self.users, self.user_memory_deleter()))
        self.server.RequestHandlerClass.log_message = lambda *args: None
        threading.Thread(target=self.server.serve_forever, daemon=True).start()
        self.url = f"http://127.0.0.1:{self.server.server_address[1]}"

    def tearDown(self):
        self.server.shutdown()
        self.server.server_close()
        self.dir.cleanup()

    def request(self, method, path):
        try:
            with urllib.request.urlopen(urllib.request.Request(self.url + path, method=method)) as r:
                return r.status, json.load(r)
        except urllib.error.HTTPError as e:
            return e.code, json.load(e)

    def stored(self):
        with open(self.path) as f:
            return sorted(json.load(f))


class UserEndpointsTest(UsersServerTestCase):
    def setUp(self):
        self.deleted = []
        self.memory_error = None
        super().setUp()

    def user_memory_deleter(self):
        return self.delete_user_memory

    def delete_user_memory(self, name):
        if self.memory_error:
            raise RuntimeError(self.memory_error)
        self.deleted.append(name)

    def test_get_users_lists_names_and_counts_by_name(self):
        self.assertEqual(self.request("GET", "/users"),
                         (200, {"users": [{"user": "Anna", "count": 3}, {"user": "jane", "count": 1}]}))

    def test_delete_deletes_the_user_memory_then_the_voiceprint(self):
        self.assertEqual(self.request("DELETE", "/users/Anna"), (200, {"user": "Anna"}))
        self.assertEqual(self.deleted, ["Anna"])
        self.assertEqual(self.stored(), ["jane"])
        self.assertEqual(self.request("GET", "/users")[1]["users"], [{"user": "jane", "count": 1}])

    def test_delete_matches_the_name_ignoring_case(self):
        self.assertEqual(self.request("DELETE", "/users/JANE"), (200, {"user": "jane"}))
        self.assertEqual(self.deleted, ["jane"])
        self.assertEqual(self.stored(), ["Anna"])

    def test_delete_with_failing_user_memory_deletes_nothing(self):
        self.memory_error = "no tunnel"
        status, body = self.request("DELETE", "/users/Anna")
        self.assertEqual(status, 502)
        self.assertEqual(body, {"error": "no tunnel"})
        self.assertEqual(self.stored(), ["Anna", "jane"])
        self.assertIn("Anna", self.users.users)

    def test_delete_of_an_unknown_user_deletes_nothing(self):
        self.assertEqual(self.request("DELETE", "/users/Max")[0], 404)
        self.assertEqual(self.deleted, [])
        self.assertEqual(self.stored(), ["Anna", "jane"])

    def test_delete_refuses_names_with_a_path(self):
        for name in ("..", "a..b", "a%2Fb"):
            self.assertEqual(self.request("DELETE", "/users/" + name)[0], 400, name)
        self.assertEqual(self.deleted, [])
        self.assertEqual(self.stored(), ["Anna", "jane"])


class UtteranceLogEndpointsTest(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.path = os.path.join(self.dir.name, "utterances.jsonl")
        self.log = UtteranceLogFile(self.path)
        users = Users(os.path.join(self.dir.name, "v.json"))
        users.add("Anna", [np.ones(VOICEPRINT_SIZE, dtype=np.float32)])
        self.memory_error = None
        self.server = HTTPServer(("127.0.0.1", 0), make_handler(None, None, users, self.delete_user_memory,
                                                                 utterance_log=self.log))
        self.server.RequestHandlerClass.log_message = lambda *args: None
        threading.Thread(target=self.server.serve_forever, daemon=True).start()
        self.url = f"http://127.0.0.1:{self.server.server_address[1]}"

    def tearDown(self):
        self.server.shutdown()
        self.server.server_close()
        self.dir.cleanup()

    def delete_user_memory(self, name):
        if self.memory_error:
            raise RuntimeError(self.memory_error)

    def post(self, path, body):
        data = body if isinstance(body, bytes) else json.dumps(body).encode()
        try:
            with urllib.request.urlopen(urllib.request.Request(self.url + path, data, method="POST")) as r:
                return r.status
        except urllib.error.HTTPError as e:
            return e.code

    def delete(self, path):
        try:
            with urllib.request.urlopen(urllib.request.Request(self.url + path, method="DELETE")) as r:
                return r.status
        except urllib.error.HTTPError as e:
            return e.code

    def log_of_anna_and_others(self):
        for n, speaker in ((1, "Anna"), (2, "Max"), (3, "Anna?"), (4, "anna")):
            self.post("/log", self.record(n, speaker))

    def record(self, n, speaker="Anna", text="hello"):
        """The n only tells records apart: it is the seconds."""
        return {"time": "2026-11-22T10:00:01", "seconds": float(n), "voiceprint": [0.1] * VOICEPRINT_SIZE,
                "matches": [{"user": "Anna", "score": 0.2}], "speaker": speaker, "zone": "Below", "text": text}

    def lines(self):
        if not os.path.exists(self.path):
            return []
        with open(self.path) as f:
            return [json.loads(line) for line in f]

    def test_post_log_appends_one_line_per_record(self):
        self.assertEqual(self.post("/log", self.record(1)), 204)
        self.assertEqual(self.post("/log", self.record(2, text="more")), 204)
        self.assertEqual(self.lines(), [self.record(1), self.record(2, text="more")])

    def test_post_log_refuses_a_malformed_record_and_writes_nothing(self):
        short_print = {**self.record(1), "voiceprint": [0.1] * 3}
        nan_print = {**self.record(1), "voiceprint": [float("nan")] * VOICEPRINT_SIZE}
        no_print = {k: v for k, v in self.record(1).items() if k != "voiceprint"}
        no_speaker = {k: v for k, v in self.record(1).items() if k != "speaker"}
        bad_fields = [{**self.record(1), "speaker": ""}, {**self.record(1), "speaker": 7}, {**self.record(1), "text": None},
                      {**self.record(1), "seconds": "3"}, {**self.record(1), "seconds": True}, {**self.record(1), "time": 5},
                      {**self.record(1), "zone": None}, {**self.record(1), "matches": "Anna"},
                      {**self.record(1), "matches": [{"user": "Anna"}]}]
        for body in (b"not json", b"[]", short_print, nan_print, no_print, no_speaker, *bad_fields):
            self.assertEqual(self.post("/log", body), 400, body)
        self.assertEqual(self.lines(), [])

    def store_record(self, speaker="Anna", stored=1, rejected=2):
        return {"time": "2026-12-08T10:00:00", "kind": "store", "speaker": speaker,
                "stored": [[0.1] * VOICEPRINT_SIZE] * stored, "rejected": [[0.2] * VOICEPRINT_SIZE] * rejected}

    def test_post_log_appends_a_store_record(self):
        self.assertEqual(self.post("/log", self.store_record()), 204)
        self.assertEqual(self.post("/log", self.store_record(stored=0, rejected=1)), 204)
        self.assertEqual(self.lines(), [self.store_record(), self.store_record(stored=0, rejected=1)])

    def test_post_log_refuses_a_malformed_store_record_and_writes_nothing(self):
        bad = [{**self.store_record(), "speaker": ""}, {**self.store_record(), "time": 5},
               {**self.store_record(), "stored": "x"}, {**self.store_record(), "rejected": [[0.1] * 3]},
               {k: v for k, v in self.store_record().items() if k != "rejected"}, {**self.store_record(), "kind": "other"}]
        for body in bad:
            self.assertEqual(self.post("/log", body), 400, body)
        self.assertEqual(self.lines(), [])

    def test_deleting_a_user_deletes_their_store_records(self):
        self.post("/log", self.store_record("Anna"))
        self.post("/log", self.store_record("Max"))
        self.assertEqual(self.delete("/users/anna"), 200)
        self.assertEqual([r["speaker"] for r in self.lines()], ["Max"])

    def test_deleting_a_user_deletes_their_records_with_the_transcripts(self):
        self.log_of_anna_and_others()
        self.assertEqual(self.delete("/users/Anna"), 200)
        self.assertEqual([(r["seconds"], r["speaker"]) for r in self.lines()], [(2.0, "Max")])

    def test_deleting_a_user_deletes_the_records_where_the_cue_was_unsure_of_them_too(self):
        for n, speaker in ((1, "Anna?"), (2, "Annabel?"), (3, "ANNA?"), (4, "Max?")):
            self.post("/log", self.record(n, speaker))
        self.assertEqual(self.delete("/users/Anna"), 200)
        self.assertEqual([r["speaker"] for r in self.lines()], ["Annabel?", "Max?"])

    def test_deleting_a_user_keeps_their_records_if_the_user_memory_cannot_be_deleted(self):
        self.log_of_anna_and_others()
        self.memory_error = "no tunnel"
        self.assertEqual(self.delete("/users/Anna"), 502)
        self.assertEqual(len(self.lines()), 4)

    def test_deleting_a_user_before_anything_is_logged_creates_no_file(self):
        self.assertEqual(self.delete("/users/Anna"), 200)
        self.assertFalse(os.path.exists(self.path))


class TokenTest(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        users = Users(os.path.join(self.dir.name, "voiceprints.json"))
        users.add("Anna", [np.ones(VOICEPRINT_SIZE, dtype=np.float32)])
        self.deleted = []
        self.server = HTTPServer(("127.0.0.1", 0), make_handler(None, None, users, self.deleted.append, "secret"))
        self.server.RequestHandlerClass.log_message = lambda *args: None
        threading.Thread(target=self.server.serve_forever, daemon=True).start()
        self.url = f"http://127.0.0.1:{self.server.server_address[1]}"

    def tearDown(self):
        self.server.shutdown()
        self.server.server_close()
        self.dir.cleanup()

    def status(self, method, path, authorization=None, data=None):
        headers = {"Authorization": authorization} if authorization else {}
        try:
            with urllib.request.urlopen(urllib.request.Request(self.url + path, data, headers, method=method)) as r:
                return r.status
        except urllib.error.HTTPError as e:
            return e.code

    def test_every_endpoint_answers_401_without_the_token_or_with_a_wrong_one(self):
        for authorization in (None, "Bearer wrong", "secret"):
            for method, path, data in (("GET", "/users", None), ("POST", "/users/Anna", b"{}"), ("POST", "/analysis", b"x"),
                                       ("POST", "/emotion", b"x"), ("POST", "/log", b"{}"), ("DELETE", "/users/Anna", None), ("GET", "/nothing", None)):
                self.assertEqual(self.status(method, path, authorization, data), 401, (method, path, authorization))
        self.assertEqual(self.deleted, [])

    def test_a_large_upload_without_the_token_gets_the_401_too(self):
        self.assertEqual(self.status("POST", "/analysis", None, b"\0" * 5_000_000), 401)

    def test_the_token_as_a_bearer_header_is_accepted(self):
        self.assertEqual(self.status("GET", "/users", "Bearer secret"), 200)
        self.assertEqual(self.status("DELETE", "/users/Anna", "Bearer secret"), 200)
        self.assertEqual(self.deleted, ["Anna"])


class HealthCheckTest(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.log = []
        self.server = HTTPServer(("127.0.0.1", 0), make_handler(None, None, Users(os.path.join(self.dir.name, "voiceprints.json")), None, "secret"))
        self.server.RequestHandlerClass.log_message = lambda handler, fmt, *args: self.log.append(fmt % args)
        threading.Thread(target=self.server.serve_forever, daemon=True).start()
        self.url = f"http://127.0.0.1:{self.server.server_address[1]}"

    def tearDown(self):
        self.server.shutdown()
        self.server.server_close()
        self.dir.cleanup()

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
        self.assertEqual(self.get("/users"), 401)
        self.assertEqual(len(self.log), 1)


class GatewaySshTargetTest(unittest.TestCase):
    """The OpenClaw Server's SSH target as tools/openclaw-server-ssh.sh reads it: user@host or user@host:port (#324)."""
    def test_user_and_host(self):
        self.assertEqual(gateway_ssh("me@host-a"), ("me@host-a", "me"))

    def test_a_port_becomes_an_ssh_url(self):
        self.assertEqual(gateway_ssh("me@127.0.0.1:2222"), ("ssh://me@127.0.0.1:2222", "me"))

    def test_an_ssh_url_stays(self):
        self.assertEqual(gateway_ssh("ssh://me@host-a:2200"), ("ssh://me@host-a:2200", "me"))

    def test_none_or_an_unknown_form_is_no_target(self):
        self.assertEqual(gateway_ssh(""), ("", ""))
        self.assertEqual(gateway_ssh("host-a"), ("", ""))


class UserMemoryDeleterTest(unittest.TestCase):
    def test_removes_the_file_in_every_agent_workspace_with_one_ssh_call(self):
        calls = []
        def run(args, **kwargs):
            calls.append(args)
            return subprocess.CompletedProcess(args, 0, "", "")
        user_memory_deleter("me@host", "/tmp/sock", ["/ws", "/ws-dev"], run)("Anna Lena")
        self.assertEqual(calls, [["ssh", "-S", "/tmp/sock", "-o", "BatchMode=yes", "me@host",
                                  "rm -f -- '/ws/memory/users/Anna Lena.md' '/ws-dev/memory/users/Anna Lena.md'"]])

    def test_failing_ssh_raises(self):
        run = lambda args, **kwargs: subprocess.CompletedProcess(args, 255, "", "Control socket connect: No such file")
        with self.assertRaisesRegex(RuntimeError, "No such file"):
            user_memory_deleter("me@host", "/tmp/sock", ["/ws", "/ws-dev"], run)("Anna")


class DeleteUserInBothAgentWorkspacesTest(UsersServerTestCase):
    """DELETE /users/<name> with the real user memory deleter and its default agent workspaces; only ssh is faked
    (#303)."""
    def setUp(self):
        self.ssh_calls = []
        self.ssh_result = (0, "")
        super().setUp()

    def user_memory_deleter(self):
        return user_memory_deleter("me@host", "/tmp/sock", run=self.ssh)

    def ssh(self, args, **kwargs):
        self.ssh_calls.append(args[-1])
        return subprocess.CompletedProcess(args, self.ssh_result[0], "", self.ssh_result[1])

    def test_deleting_a_user_removes_their_user_memory_in_the_demo_and_the_dev_agent_workspace(self):
        self.assertEqual(self.request("DELETE", "/users/Anna"), (200, {"user": "Anna"}))
        self.assertEqual(self.ssh_calls, [f"rm -f -- {AGENT_WORKSPACES[0]}/memory/users/Anna.md {AGENT_WORKSPACES[1]}/memory/users/Anna.md"])
        self.assertEqual(self.stored(), ["jane"])

    def test_a_failing_ssh_call_keeps_the_voiceprint(self):
        self.ssh_result = (255, "Control socket connect: No such file")
        self.assertEqual(self.request("DELETE", "/users/Anna")[0], 502)
        self.assertEqual(self.stored(), ["Anna", "jane"])

    def test_a_failure_in_the_dev_agent_workspace_alone_keeps_the_voiceprint_and_returns_the_error(self):
        self.ssh_result = (1, f"rm: cannot remove '{AGENT_WORKSPACES[1]}/memory/users/Anna.md': "
                              "Permission denied")
        status, body = self.request("DELETE", "/users/Anna")
        self.assertEqual(status, 502)
        self.assertIn("xrclaw-dev/memory/users/Anna.md': Permission denied", body["error"])
        self.assertEqual(self.stored(), ["Anna", "jane"])


class MachineWidePathsTest(unittest.TestCase):
    """Machine-wide env overrides for ECAPA cache, config dir, and data dir (#437)."""

    def test_voiceprinter_honors_ecapa_cache_env(self):
        import types
        from unittest.mock import MagicMock, patch
        import voice_analysis_server as vas

        mock_classifier = MagicMock()
        mock_speaker = types.ModuleType("speechbrain.inference.speaker")
        mock_speaker.EncoderClassifier = mock_classifier
        fake_modules = {
            "speechbrain": types.ModuleType("speechbrain"),
            "speechbrain.inference": types.ModuleType("speechbrain.inference"),
            "speechbrain.inference.speaker": mock_speaker,
        }
        with patch.dict(sys.modules, fake_modules), patch.dict(os.environ, {"XRCLAW_ECAPA_CACHE": "/shared/cache/xrclaw-ecapa"}, clear=False):
            vas.Voiceprinter()
            mock_classifier.from_hparams.assert_called_once_with(
                vas.SPEAKER_MODEL,
                run_opts={"device": "cpu"},
                savedir="/shared/cache/xrclaw-ecapa",
            )

        mock_classifier.from_hparams.reset_mock()
        env = {k: v for k, v in os.environ.items() if k != "XRCLAW_ECAPA_CACHE"}
        with patch.dict(sys.modules, fake_modules), patch.dict(os.environ, env, clear=True):
            vas.Voiceprinter()
            mock_classifier.from_hparams.assert_called_once_with(
                vas.SPEAKER_MODEL,
                run_opts={"device": "cpu"},
                savedir=os.path.expanduser("~/.cache/xrclaw-ecapa"),
            )

    def test_load_token_and_ssh_target_honor_config_dir(self):
        from unittest.mock import patch
        import voice_analysis_server as vas

        with tempfile.TemporaryDirectory() as tmp:
            with open(os.path.join(tmp, "OpenClawToken.txt"), "w") as f:
                f.write("shared-token-437\n")
            with open(os.path.join(tmp, "OpenClawSsh.txt"), "w") as f:
                f.write("ubuntu@192.0.2.88\n")
            env = {k: v for k, v in os.environ.items() if k not in ("OPENCLAW_GATEWAY_TOKEN", "OPENCLAW_SSH")}
            env["XRCLAW_CONFIG_DIR"] = tmp
            with patch.dict(os.environ, env, clear=True):
                self.assertEqual(vas.load_token(), "shared-token-437")
                self.assertEqual(vas.load_ssh_target(), "ubuntu@192.0.2.88")

    def test_data_dir_sets_default_voiceprints_and_utterance_log(self):
        from unittest.mock import patch
        import voice_analysis_server as vas

        with patch.dict(os.environ, {"XRCLAW_DATA_DIR": "/shared/data"}, clear=False):
            args = vas.parse_args([])
            self.assertEqual(args.voiceprints, "/shared/data/voiceprints.json")
            self.assertEqual(args.utterance_log, "/shared/data/utterances.jsonl")

        env = {k: v for k, v in os.environ.items() if k != "XRCLAW_DATA_DIR"}
        with patch.dict(os.environ, env, clear=True):
            args = vas.parse_args([])
            self.assertEqual(args.voiceprints, os.path.expanduser("~/.xrclaw/voiceprints.json"))
            self.assertEqual(args.utterance_log, os.path.expanduser("~/.xrclaw/utterances.jsonl"))


class BindTest(unittest.TestCase):
    def test_binding_looks_up_no_name(self):
        # macOS takes that lookup for use of the local network and asks every new account to allow "Python" (#458).
        from unittest.mock import patch
        import voice_analysis_server

        with patch("socket.getfqdn") as getfqdn:
            server = voice_analysis_server.Server(("127.0.0.1", 0), None)
            server.server_close()
        getfqdn.assert_not_called()
        self.assertEqual(server.server_name, "127.0.0.1")


if __name__ == "__main__":
    unittest.main()
