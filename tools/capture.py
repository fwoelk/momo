#!/usr/bin/env python3
"""Captures the game view of a running Unity Editor through the Unity CLI and writes it as a PNG.

`capture game_view`'s own save_path always lands under Assets/, where Unity imports it as an asset; this script takes
the inline image instead and writes it wherever asked (default: Temp/capture.png, which git and Unity both ignore).

    python3 tools/capture.py [out.png] [--project-path <path>]
"""
import base64
import json
import subprocess
import sys

args = sys.argv[1:]
project = []
if "--project-path" in args:
    i = args.index("--project-path")
    project = args[i:i + 2]
    del args[i:i + 2]
out = args[0] if args else "Temp/capture.png"

result = subprocess.run(["unity", "command", "capture", "game_view", "--max-resolution", "1280", "--result-only",
                         "--no-banner", *project], capture_output=True, text=True)
# The CLI may print a hint line after the JSON; decode only the JSON object.
try:
    data, _ = json.JSONDecoder().raw_decode(result.stdout.lstrip())
except ValueError:
    sys.exit(f"No capture: {result.stdout.strip() or result.stderr.strip()}")
if "base64" not in data:
    sys.exit(f"No capture: {json.dumps(data)}")
with open(out, "wb") as f:
    f.write(base64.b64decode(data["base64"]))
print(out)
