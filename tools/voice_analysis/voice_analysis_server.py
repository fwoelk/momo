# /// script
# requires-python = ">=3.10,<3.13"
# dependencies = ["torch>=2.9", "torchaudio>=2.9", "transformers", "numpy", "speechbrain"]
# ///
"""Voice analysis server: the emotion and the voiceprint of an utterance, and the stored voiceprints of users (ADR 0010).

Runs two models locally: audeering/wav2vec2-large-robust-12-ft-emotion-msp-dim (Hugging Face, CC BY-NC-SA 4.0)
for pleasure, arousal and dominance, and SpeechBrain's ECAPA (speechbrain/spkrec-ecapa-voxceleb, Apache 2.0)
for the voiceprint. POST a WAV file (mono or stereo, 16-bit PCM, any sample rate) to

  /analysis the emotion, roughly in -1..1 (0 = neutral), the voiceprint (192 floats, normalized) and its
            similarity to every stored user, highest first (empty without stored users):

    {"pleasure": -0.18, "arousal": 0.24, "dominance": 0.16, "voiceprint": [...],
     "matches": [{"user": "Jane", "score": 0.71}, {"user": "Anna", "score": 0.12}]}

  /emotion  the emotion only (used by tools/tts/compare_tts.py to rate the TTS speech)

POST JSON {"voiceprints": [[...], ...]} to /users/<name> to add voiceprints to a user, created if needed;
the response is {"user": "<name>", "count": <voiceprints so far>}. A user's stored voiceprint is the normalized
mean of all voiceprints added so far.

GET /users for the stored users, by name: {"users": [{"user": "Anna", "count": 3}, ...]}.

DELETE /users/<name> to delete a user: first their user memory memory/users/<name>.md in the workspaces of both
agents on the OpenClaw Server, xrclaw (demo) and xrclaw-dev (#303), over the SSH control socket of start-xr-claw-services.sh (as
tools/deploy-agent.sh does), then their voiceprint. If SSH fails, the voiceprint and the logged utterances stay and
the error is returned; if it fails in one agent workspace only, the user memory in the other is already gone, and
deleting again finishes the job. Names are matched ignoring case; the response is {"user": "<name as stored>"}.

POST JSON, a record, to /log to log an utterance (#236): {"time", "seconds", "voiceprint": [...], "matches": [...],
"speaker": "Anna" | "Anna?", "zone", "text"}. It is appended as one line to a JSON-lines file (--utterance-log); the
response is 204. The client sends no record of an unknown voice before its speaker consents. A store record (#206),
{"time", "kind": "store", "speaker": "<user>", "stored": [[...], ...], "rejected": [[...], ...]}, says which voiceprints
the client added to that user's stored voiceprint and which its storing check rejected.
Deleting a user deletes their logged utterances too.

The voiceprints and the logged utterances (with their transcripts) are personal data. They are kept in files on this
computer (--voiceprints, --utterance-log) and never sent anywhere.

With --require-token (Wi-Fi mode, ADR 0017) every request needs the OpenClaw Server token as "Authorization: Bearer <token>"
(OPENCLAW_GATEWAY_TOKEN or UserSettings/OpenClawToken.txt) and gets 401 without it.

Usage:
  uv run tools/voice_analysis/voice_analysis_server.py [--port 8090] [--host 127.0.0.1] [--voiceprints ~/.xrclaw/voiceprints.json]
                               [--utterance-log ~/.xrclaw/utterances.jsonl]
                               [--require-token]
                               [--ssh-host <user>@<host>] [--ssh-socket $TMPDIR/xrclaw-openclaw-tunnel.sock]
                               [--agent-workspace <OpenClaw Server home>/openclaw-workspaces/xrclaw --agent-workspace ...]
"""
import argparse
import hmac
import io
import json
import os
import re
import shlex
import signal
import socketserver
import subprocess
import sys
import time
import urllib.parse
import wave
from http.server import BaseHTTPRequestHandler, HTTPServer

os.environ.setdefault("PYTORCH_ENABLE_MPS_FALLBACK", "1")

import numpy as np
import torch
import torch.nn as nn
from transformers import Wav2Vec2FeatureExtractor, Wav2Vec2Model, Wav2Vec2PreTrainedModel

MODEL = "audeering/wav2vec2-large-robust-12-ft-emotion-msp-dim"
SPEAKER_MODEL = "speechbrain/spkrec-ecapa-voxceleb"
SAMPLE_RATE = 16000
VOICEPRINT_SIZE = 192
# Where the user memory is, as in tools/deploy-agent.sh.
# The OpenClaw Server's SSH target, read as in tools/openclaw-server-ssh.sh (#314, #416): the environment variable OPENCLAW_SSH, else the
# first line of <config_dir>/OpenClawSsh.txt (/Library/Application Support/XRClaw/config in an installed copy, UserSettings in a checkout).
# Without one, deleting a user's memory fails with a message.
def _installed_system_dir():
    system_dir = os.path.realpath(os.environ.get("XRCLAW_SYSTEM_DIR", "/Library/Application Support/XRClaw"))
    app_root = os.path.realpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
    if app_root == os.path.join(system_dir, "server"):
        return system_dir
    return None


def _config_dir():
    if os.environ.get("XRCLAW_CONFIG_DIR"):
        return os.environ["XRCLAW_CONFIG_DIR"]
    system_dir = _installed_system_dir()
    if system_dir:
        return os.path.join(system_dir, "config")
    return os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "UserSettings")


def _data_dir():
    if os.environ.get("XRCLAW_DATA_DIR"):
        return os.environ["XRCLAW_DATA_DIR"]
    system_dir = _installed_system_dir()
    if system_dir:
        return os.path.join(system_dir, "data")
    return os.path.expanduser("~/.xrclaw")


def _ecapa_cache_dir():
    if os.environ.get("XRCLAW_ECAPA_CACHE"):
        return os.environ["XRCLAW_ECAPA_CACHE"]
    system_dir = _installed_system_dir()
    if system_dir:
        return os.path.join(system_dir, "cache", "xrclaw-ecapa")
    return os.path.expanduser("~/.cache/xrclaw-ecapa")


def load_ssh_target():
    if os.environ.get("OPENCLAW_SSH"):
        return os.environ["OPENCLAW_SSH"]
    try:
        with open(os.path.join(_config_dir(), "OpenClawSsh.txt")) as f:
            return f.readline().strip()
    except OSError:
        return ""
def gateway_ssh(setting):
    """The ssh destination and the user of a target user@host or user@host:port (#324), as tools/openclaw-server-ssh.sh
    reads it: with a port, ssh://user@host:port. ("", "") for none or another form."""
    match = re.fullmatch(r"([^@:/]+)@([^@:/]+)(?::([0-9]+))?", setting.removeprefix("ssh://"))
    if not match:
        return "", ""
    user, host, port = match.groups()
    return (f"ssh://{user}@{host}:{port}" if port else f"{user}@{host}"), user
SSH_HOST, SSH_USER = gateway_ssh(load_ssh_target())
SSH_SOCKET = os.path.join(os.environ.get("TMPDIR", "/tmp"), "xrclaw-openclaw-tunnel.sock")
# The agent workspaces of the demo agent openclaw/xrclaw and the dev agent openclaw/xrclaw-dev (#201); both use these
# voiceprints.
# The home directory of the SSH user on the OpenClaw Server, as OPENCLAW_HOME in tools/openclaw-server-ssh.sh.
OPENCLAW_HOME = f"/home/{SSH_USER}"
AGENT_WORKSPACES = [f"{OPENCLAW_HOME}/openclaw-workspaces/xrclaw", f"{OPENCLAW_HOME}/openclaw-workspaces/xrclaw-dev"]


# Model classes as given on the model card.
class RegressionHead(nn.Module):
    def __init__(self, config):
        super().__init__()
        self.dense = nn.Linear(config.hidden_size, config.hidden_size)
        self.dropout = nn.Dropout(config.final_dropout)
        self.out_proj = nn.Linear(config.hidden_size, config.num_labels)

    def forward(self, features):
        x = self.dropout(features)
        x = torch.tanh(self.dense(x))
        x = self.dropout(x)
        return self.out_proj(x)


class EmotionModel(Wav2Vec2PreTrainedModel):
    def __init__(self, config):
        super().__init__(config)
        self.wav2vec2 = Wav2Vec2Model(config)
        self.classifier = RegressionHead(config)
        self.post_init()

    def forward(self, input_values):
        hidden_states = self.wav2vec2(input_values)[0]
        return self.classifier(torch.mean(hidden_states, dim=1))


class Recognizer:
    def __init__(self):
        self.device = "mps" if torch.backends.mps.is_available() else "cpu"
        self.extractor = Wav2Vec2FeatureExtractor.from_pretrained(MODEL)
        self.model = EmotionModel.from_pretrained(MODEL).to(self.device).eval()
        id2label = self.model.config.id2label
        self.labels = [id2label[i] for i in range(len(id2label))]   # arousal, dominance, valence

    def __call__(self, samples):
        x = self.extractor(samples, sampling_rate=SAMPLE_RATE, return_tensors="pt").input_values
        with torch.no_grad():
            y = self.model(x.to(self.device))[0].cpu().numpy()
        # The model calls pleasure "valence" and returns values roughly in 0..1.
        return {"pleasure" if label == "valence" else label: 2 * float(v) - 1 for label, v in zip(self.labels, y)}


class Voiceprinter:
    """The voiceprint of an utterance with ECAPA, normalized. Runs on the CPU (about 30 ms per utterance)."""

    def __init__(self):
        from speechbrain.inference.speaker import EncoderClassifier
        self.model = EncoderClassifier.from_hparams(SPEAKER_MODEL, run_opts={"device": "cpu"},
                                                    savedir=_ecapa_cache_dir())

    def __call__(self, samples):
        with torch.no_grad():
            v = self.model.encode_batch(torch.from_numpy(samples)[None])[0, 0].numpy()
        return v / np.linalg.norm(v)


class Users:
    """
    The stored voiceprints of users, kept in a JSON file: {"<name>": {"voiceprint": [...], "count": n}}.
    The file holds the mean of the voiceprints added so far, so that more can be added; it is normalized to compare.
    """

    def __init__(self, path):
        self.path = path
        self.users = {}
        if os.path.exists(path):
            with open(path) as f:
                self.users = {name: (np.array(u["voiceprint"], dtype=np.float32), u["count"])
                              for name, u in json.load(f).items()}

    def matches(self, voiceprint):
        """Cosine similarity of the voiceprint to every user, highest first."""
        scores = [{"user": name, "score": round(float(mean @ voiceprint / np.linalg.norm(mean)), 4)}
                  for name, (mean, _) in self.users.items()]
        return sorted(scores, key=lambda m: m["score"], reverse=True)

    def add(self, name, voiceprints):
        """Adds voiceprints to the user, created if needed. Returns how many the user has now."""
        mean, count = self.users.get(name, (np.zeros(VOICEPRINT_SIZE, dtype=np.float32), 0))
        added = np.sum([p / np.linalg.norm(p) for p in voiceprints], axis=0)
        self.users[name] = ((mean * count + added) / (count + len(voiceprints)), count + len(voiceprints))
        self.save()
        return count + len(voiceprints)

    def find(self, name):
        """The stored name of the user called name, ignoring case; None if there is none."""
        return next((n for n in self.users if n.lower() == name.lower()), None)

    def delete(self, name):
        del self.users[name]
        self.save()

    def save(self):
        os.makedirs(os.path.dirname(self.path) or ".", exist_ok=True)
        data = {name: {"voiceprint": [round(float(x), 6) for x in v], "count": c} for name, (v, c) in self.users.items()}
        with open(self.path + ".tmp", "w") as f:
            json.dump(data, f, indent=1)
        os.replace(self.path + ".tmp", self.path)


class UtteranceLogFile:
    """
    The log of every utterance, one JSON object per line (#236): the voiceprint, the matches, who the client took the
    speaker to be and the transcript. Kept next to the voiceprints, on this computer only.
    """

    def __init__(self, path):
        self.path = path

    def append(self, record):
        os.makedirs(os.path.dirname(self.path) or ".", exist_ok=True)
        with open(self.path, "a") as f:
            f.write(json.dumps(record) + "\n")

    def delete_user(self, user):
        """Deletes the records of the user, matched ignoring case, also those where the cue was unsure of them ("Anna?"). Returns how many were deleted."""
        records = self.read()
        if not records:
            return 0
        kept = [r for r in records if r["speaker"].rstrip("?").lower() != user.lower()]
        self.write(kept)
        return len(records) - len(kept)

    def read(self):
        if not os.path.exists(self.path):
            return []
        with open(self.path) as f:
            return [json.loads(line) for line in f]

    def write(self, records):
        """Replaces the file, all or nothing."""
        with open(self.path + ".tmp", "w") as f:
            for record in records:
                f.write(json.dumps(record) + "\n")
        os.replace(self.path + ".tmp", self.path)


def read_utterance_record(data):
    """The record of a POST /log body; raises ValueError if it is not a JSON object with the fields of a record (see the top)."""
    try:
        record = json.loads(data)
    except ValueError as e:
        raise ValueError(f"invalid JSON: {e}")
    if not isinstance(record, dict):
        raise ValueError("expected an object")
    if "kind" in record:
        return read_store_record(record)
    for field, kind in (("time", str), ("zone", str), ("text", str)):
        if not isinstance(record.get(field), kind):
            raise ValueError(f"{field} must be a string")
    if not isinstance(record.get("speaker"), str) or not record["speaker"]:
        raise ValueError("speaker must be a non-empty string")
    seconds = record.get("seconds")
    if not isinstance(seconds, (int, float)) or isinstance(seconds, bool):
        raise ValueError("seconds must be a number")
    matches = record.get("matches")
    if not isinstance(matches, list) or not all(
            isinstance(m, dict) and isinstance(m.get("user"), str) and isinstance(m.get("score"), (int, float)) for m in matches):
        raise ValueError('matches must be a list of {"user": name, "score": number}')
    read_voiceprints(json.dumps({"voiceprints": [record.get("voiceprint")]}))
    return record


def read_store_record(record):
    """A store record (#206): {"time", "kind": "store", "speaker", "stored": [...], "rejected": [...]}; raises ValueError if malformed."""
    if record.get("kind") != "store":
        raise ValueError('kind must be "store"')
    if not isinstance(record.get("time"), str):
        raise ValueError("time must be a string")
    if not isinstance(record.get("speaker"), str) or not record["speaker"]:
        raise ValueError("speaker must be a non-empty string")
    for field in ("stored", "rejected"):
        voiceprints = record.get(field)
        if not isinstance(voiceprints, list):
            raise ValueError(f"{field} must be a list of voiceprints")
        if voiceprints:
            read_voiceprints(json.dumps({"voiceprints": voiceprints}))
    return record


def user_memory_deleter(host=SSH_HOST, socket=SSH_SOCKET, agent_workspaces=AGENT_WORKSPACES, run=subprocess.run):
    """
    A function that deletes the user memory memory/users/<name>.md of a user in every agent workspace, with one call
    over the SSH control socket of start-xr-claw-services.sh; it raises RuntimeError if that fails. A missing file is no error.
    """
    def delete(name):
        if not host:
            raise RuntimeError("deleting the user memory failed: no SSH target of the OpenClaw Server (set OPENCLAW_SSH or UserSettings/OpenClawSsh.txt)")
        paths = " ".join(shlex.quote(f"{root}/memory/users/{name}.md") for root in agent_workspaces)
        try:
            result = run(["ssh", "-S", socket, "-o", "BatchMode=yes", host, "rm -f -- " + paths],
                         capture_output=True, text=True, timeout=15)
        except (OSError, subprocess.TimeoutExpired) as e:
            raise RuntimeError(f"deleting the user memory failed: {e}")
        if result.returncode != 0:
            raise RuntimeError(f"deleting the user memory failed (is the tunnel of start-xr-claw-services.sh up?): "
                               f"{result.stderr.strip() or f'ssh exited with {result.returncode}'}")
    return delete


def read_voiceprints(data):
    """The voiceprints of a POST /users/<name> body; raises ValueError if they are missing or malformed."""
    try:
        voiceprints = np.array(json.loads(data)["voiceprints"], dtype=np.float32)
    except (ValueError, KeyError, TypeError) as e:
        raise ValueError(f"expected {{\"voiceprints\": [[...], ...]}}: {e}")
    if voiceprints.ndim != 2 or len(voiceprints) == 0 or voiceprints.shape[1] != VOICEPRINT_SIZE:
        raise ValueError(f"expected a non-empty list of voiceprints of {VOICEPRINT_SIZE} floats")
    if not np.all(np.isfinite(voiceprints)) or np.any(np.linalg.norm(voiceprints, axis=1) == 0):
        raise ValueError("voiceprints must be finite and not zero")
    return voiceprints


def read_wav(data):
    """Mono float32 samples at SAMPLE_RATE from 16-bit PCM WAV bytes."""
    with wave.open(io.BytesIO(data)) as w:
        if w.getsampwidth() != 2:
            raise ValueError("expected 16-bit PCM WAV")
        rate, channels = w.getframerate(), w.getnchannels()
        samples = np.frombuffer(w.readframes(w.getnframes()), dtype="<i2").astype(np.float32) / 32768
    samples = samples.reshape(-1, channels).mean(axis=1)
    if rate != SAMPLE_RATE:
        n = int(len(samples) * SAMPLE_RATE / rate)
        samples = np.interp(np.linspace(0, len(samples) - 1, n), np.arange(len(samples)), samples)
    return samples.astype(np.float32)


def valid_name(name):
    return bool(name) and "/" not in name and ".." not in name

MAX_UNAUTHORIZED_BODY = 16 * 1024 * 1024


def load_token():
    """The gateway token, from OPENCLAW_GATEWAY_TOKEN or <config_dir>/OpenClawToken.txt; exits without one."""
    token = os.environ.get("OPENCLAW_GATEWAY_TOKEN", "").strip()
    path = os.path.join(_config_dir(), "OpenClawToken.txt")
    if not token and os.path.isfile(path):
        with open(path) as f:
            token = f.read().strip()
    if not token:
        sys.exit(f"No OpenClaw Server token: set OPENCLAW_GATEWAY_TOKEN or create {path}.")
    return token


def is_health_check(method, path):
    """GET / is the health endpoint: open without the token, not logged. start-xr-claw-services.sh and ServiceCheck probe it."""
    return method == "GET" and path == "/"


def make_handler(recognize, voiceprint, users, delete_user_memory, token=None, utterance_log=None):
    """The request handler; with a token, a request without "Authorization: Bearer <token>" is answered with 401."""
    class Handler(BaseHTTPRequestHandler):
        def authorized(self):
            if token is None or hmac.compare_digest(self.headers.get("Authorization", "").encode(), f"Bearer {token}".encode()):
                return True
            # Read what the client sends, or a large upload meets a reset connection instead of the 401.
            self.rfile.read(min(int(self.headers.get("Content-Length", 0)), MAX_UNAUTHORIZED_BODY))
            self.send(401, {"error": "missing or wrong token"})
            return False

        def log_request(self, code="-", size="-"):
            if not is_health_check(self.command, self.path):
                super().log_request(code, size)

        def do_GET(self):
            if is_health_check(self.command, self.path):
                return self.send(200, {"status": "ok"})
            if not self.authorized():
                return
            if self.path == "/users":
                return self.send(200, {"users": [{"user": name, "count": count}
                                                 for name, (_, count) in sorted(users.users.items(), key=lambda u: u[0].lower())]})
            self.send(404, {"error": "not found"})

        def do_DELETE(self):
            if not self.authorized():
                return
            if self.path.startswith("/users/"):
                return self.delete_user(urllib.parse.unquote(self.path[len("/users/"):]).strip())
            self.send(404, {"error": "not found"})

        def do_POST(self):
            if not self.authorized():
                return
            body = self.rfile.read(int(self.headers.get("Content-Length", 0)))
            if self.path in ("/emotion", "/analysis"):
                return self.utterance(body, with_voiceprint=self.path == "/analysis")
            if self.path == "/log":
                return self.log_utterance(body)
            if self.path.startswith("/users/"):
                return self.add_user(urllib.parse.unquote(self.path[len("/users/"):]).strip(), body)
            self.send(404, {"error": "not found"})

        def utterance(self, body, with_voiceprint):
            try:
                samples = read_wav(body)
            except (ValueError, EOFError, wave.Error) as e:
                return self.send(400, {"error": f"invalid WAV: {e or type(e).__name__}"})
            if len(samples) < SAMPLE_RATE // 10:
                return self.send(400, {"error": "audio shorter than 0.1 s"})
            start = time.perf_counter()
            result = recognize(samples)
            log = ", ".join(f"{k}={v:.2f}" for k, v in result.items())
            if with_voiceprint:
                v = voiceprint(samples)
                result["voiceprint"] = [round(float(x), 6) for x in v]
                result["matches"] = users.matches(v)
                if result["matches"]:
                    log += f", best match {result['matches'][0]['user']} {result['matches'][0]['score']:.2f}"
            self.log_message("%.1f s audio -> %s in %.2f s", len(samples) / SAMPLE_RATE, log, time.perf_counter() - start)
            self.send(200, result)

        def log_utterance(self, body):
            try:
                record = read_utterance_record(body)
            except ValueError as e:
                return self.send(400, {"error": str(e)})
            utterance_log.append(record)
            self.send_response(204)
            self.send_header("Content-Length", "0")
            self.end_headers()

        def delete_user(self, name):
            if not valid_name(name):
                return self.send(400, {"error": "invalid user name"})
            stored = users.find(name)
            if stored is None:
                return self.send(404, {"error": f"no user {name}"})
            # The user memory first: if that fails, the voiceprint stays, so nothing is half deleted.
            try:
                delete_user_memory(stored)
            except RuntimeError as e:
                return self.send(502, {"error": str(e)})
            users.delete(stored)
            if utterance_log is not None:
                utterance_log.delete_user(stored)
            self.log_message("user %s: voiceprint, user memory and logged utterances deleted", stored)
            self.send(200, {"user": stored})

        def add_user(self, name, body):
            if not valid_name(name):
                return self.send(400, {"error": "invalid user name"})
            try:
                voiceprints = read_voiceprints(body)
            except ValueError as e:
                return self.send(400, {"error": str(e)})
            count = users.add(name, voiceprints)
            self.log_message("user %s: %d voiceprints added, %d in all", name, len(voiceprints), count)
            self.send(200, {"user": name, "count": count})

        def send(self, status, body):
            data = json.dumps(body).encode()
            self.send_response(status)
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)

    return Handler


def parse_args(argv=None):
    data_dir = _data_dir()
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--host", default="127.0.0.1")
    ap.add_argument("--port", type=int, default=8090)
    ap.add_argument("--voiceprints", default=os.path.join(data_dir, "voiceprints.json"),
                    help="JSON file with the stored voiceprints of users")
    ap.add_argument("--utterance-log", default=os.path.join(data_dir, "utterances.jsonl"),
                    help="JSON-lines file with the logged utterances (#236)")
    ap.add_argument("--ssh-host", default=SSH_HOST, help="OpenClaw Server with the agent workspaces")
    ap.add_argument("--ssh-socket", default=SSH_SOCKET, help="SSH control socket of start-xr-claw-services.sh")
    ap.add_argument("--agent-workspace", action="append", dest="agent_workspaces",
                    help="an agent workspace on the OpenClaw Server, repeatable (default: those of xrclaw and xrclaw-dev)")
    ap.add_argument("--require-token", action="store_true", help="require the OpenClaw Server token as a Bearer header (Wi-Fi mode)")
    return ap.parse_args(argv)


class Server(HTTPServer):
    """An HTTPServer that does not look up the name of its address. macOS takes that lookup for use of the local network and
    asks every new account to allow "Python" to find devices there (#458)."""
    def server_bind(self):
        socketserver.TCPServer.server_bind(self)
        self.server_name, self.server_port = self.server_address[:2]


def main():
    args = parse_args()
    token = load_token() if args.require_token else None
    # Bind first, so a busy port fails right away instead of after loading the model.
    server = Server((args.host, args.port), None)
    print(f"Loading {MODEL} and {SPEAKER_MODEL} ...", flush=True)
    recognize = Recognizer()
    voiceprint = Voiceprinter()
    users = Users(args.voiceprints)
    warm_up = np.random.default_rng(0).normal(0, 0.01, SAMPLE_RATE).astype(np.float32)
    recognize(warm_up)
    voiceprint(warm_up)
    delete_user_memory = user_memory_deleter(args.ssh_host, args.ssh_socket, args.agent_workspaces or AGENT_WORKSPACES)
    server.RequestHandlerClass = make_handler(recognize, voiceprint, users, delete_user_memory, token,
                                              UtteranceLogFile(args.utterance_log))
    print(f"Voice analysis server on http://{args.host}:{args.port}/analysis (device: {recognize.device}; "
          f"{len(users.users)} users in {args.voiceprints}; token {'required' if token else 'not required'})", flush=True)
    # Exit normally on SIGTERM (start-xr-claw-services.sh stops the server this way), so Python's cleanup runs;
    # otherwise the resource tracker warns about a leaked semaphore.
    signal.signal(signal.SIGTERM, lambda *_: sys.exit(0))
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()


if __name__ == "__main__":
    main()
