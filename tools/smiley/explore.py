#!/usr/bin/env python3
"""Interactive explorer for the PAD smileys.

Starts a local web server and opens a page with pleasure/arousal/dominance
sliders. Faces are drawn by smiley.face_svg, and emotion_faces.json is re-read
on every request, so edits to the reference faces show up on the next slider move.
The links at the top switch between the reference faces of the emotion models;
with Russell's, which has no dominance, the dominance is fixed at 0.

Usage:
  explore.py [--port 8765]
"""
import argparse
import json
import webbrowser
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlparse

import smiley

PAGE = """<!doctype html>
<html><head><meta charset="utf-8"><title>Smiley Explorer</title>
<style>
  body { font-family: system-ui, sans-serif; margin: 24px; background: #222; color: #eee; }
  main { display: flex; gap: 32px; flex-wrap: wrap; }
  #face svg { width: 420px; height: 420px; border-radius: 50%; display: block; }
  #face.full svg { width: 840px; height: 420px; border-radius: 0; }
  .slider { display: grid; grid-template-columns: 90px 260px 40px; align-items: center; margin: 10px 0; }
  input[type=range] { width: 100%; }
  #corners { display: grid; grid-template-columns: repeat(4, 90px); gap: 8px; margin: 16px 0; }
  #corners button { padding: 0; border: 2px solid transparent; background: none; cursor: pointer; color: #ccc; font-size: 11px; }
  #corners button:hover { border-color: #888; }
  #corners svg { width: 86px; height: 86px; border-radius: 50%; display: block; }
  table { border-collapse: collapse; font-size: 13px; }
  td { padding: 2px 10px 2px 0; } td.n { text-align: right; font-variant-numeric: tabular-nums; }
  a { color: #8cf; }
  code { background: #333; padding: 4px 6px; display: inline-block; margin-top: 8px; }
</style></head><body>
<p>Faces of: <a href="/?model=plutchik">Plutchik</a> | <a href="/?model=russell">Russell</a> (now: __MODEL__)</p>
<main>
  <div><div id="face"></div>
    <label><input type="checkbox" id="full"> show full texture</label></div>
  <div>
    <div class="slider"><span>Pleasure</span><input type="range" id="v" min="-1" max="1" step="0.01" value="0"><span id="v_out"></span></div>
    <div class="slider"><span>Arousal</span><input type="range" id="a" min="-1" max="1" step="0.01" value="0"><span id="a_out"></span></div>
    <div class="slider"><span>Dominance</span><input type="range" id="d" min="-1" max="1" step="0.01" value="0"><span id="d_out"></span></div>
    <div id="corners"></div>
    <table id="params"></table>
    <code id="cmd"></code>
  </div>
</main>
<script>
const FACE_BOX = "232 232 560 560";
const ids = ["v", "a", "d"];
const MODEL = "__MODEL__";
let seq = 0;

async function face(v, a, d) {
  return (await fetch(`/face?model=${MODEL}&v=${v}&a=${a}&d=${d}`)).json();
}
function setSvg(el, svg, box) {
  el.innerHTML = svg;
  if (box) el.querySelector("svg").setAttribute("viewBox", box);
}
async function update() {
  const [v, a, d] = ids.map(id => document.getElementById(id).value);
  ids.forEach((id, i) => document.getElementById(id + "_out").textContent = [v, a, d][i]);
  const mine = ++seq;
  const res = await face(v, a, d);
  if (mine !== seq) return;  // a newer request is already on its way
  const full = document.getElementById("full").checked;
  document.getElementById("face").classList.toggle("full", full);
  setSvg(document.getElementById("face"), res.svg, full ? "0 0 2048 1024" : FACE_BOX);
  document.getElementById("params").innerHTML = Object.entries(res.params)
    .map(([k, x]) => `<tr><td>${k}</td><td class="n">${x.toFixed(1)}</td></tr>`).join("");
  document.getElementById("cmd").textContent = `python3 tools/smiley/smiley.py -m ${MODEL} ${v} ${a} ${d}`;
}
async function corners() {
  const box = document.getElementById("corners");
  for (const key of __FACES__) {
    const [v, a, d] = key.split(",");
    const res = await face(v, a, d);
    const b = document.createElement("button");
    setSvg(b, res.svg, FACE_BOX);
    b.insertAdjacentText("beforeend", `${key} ${res.label}`);
    b.onclick = () => { [v, a, d].forEach((x, i) => document.getElementById(ids[i]).value = x); update(); };
    box.appendChild(b);
  }
}
document.getElementById("d").disabled = MODEL === "russell";
ids.concat("full").forEach(id => document.getElementById(id).addEventListener("input", update));
corners();
update();
</script></body></html>
"""


class Handler(BaseHTTPRequestHandler):
    def do_GET(self):
        url = urlparse(self.path)
        q = parse_qs(url.query)
        model = q.get("model", ["plutchik"])[0]
        if model not in smiley.MODELS:
            return self.send(400, "text/plain", "unknown model")
        if url.path == "/":
            # one button per reference face, read from the JSON like the faces themselves
            keys = [",".join(f"{c:g}" for c in key) for key in smiley.load_faces(model)]
            self.send(200, "text/html", PAGE.replace("__FACES__", json.dumps(keys)).replace("__MODEL__", model))
        elif url.path == "/face":
            try:
                v, a, d = (min(max(float(q[k][0]), -1.0), 1.0) for k in "vad")
            except (KeyError, ValueError):
                return self.send(400, "text/plain", "expected v, a, d")
            if model == "russell":
                d = 0.0   # Russell's model has no dominance
            faces = smiley.load_faces(model)
            params = smiley.interpolate(faces, v, a, d)
            label = faces.get((v, a, d), {}).get("label", "")
            self.send(200, "application/json",
                      json.dumps({"svg": smiley.face_svg(params), "params": params, "label": label}))
        else:
            self.send(404, "text/plain", "not found")

    def send(self, status, ctype, body):
        data = body.encode()
        self.send_response(status)
        self.send_header("Content-Type", ctype)
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def log_message(self, *args):
        pass


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--port", type=int, default=8765)
    args = ap.parse_args()
    server = ThreadingHTTPServer(("127.0.0.1", args.port), Handler)
    url = f"http://127.0.0.1:{args.port}/"
    print(f"Smiley explorer running at {url} (Ctrl+C to stop)")
    webbrowser.open(url)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    main()
