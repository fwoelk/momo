# /// script
# requires-python = ">=3.10"
# dependencies = []
# ///
"""Do the agent's replies fit a voice? Counts sentences, words, emoji and markdown per reply, per LLM (issue #35).

Sends a few prompts to the xrclaw agent, each in a fresh probe session (the request's user value
xrclaw-probe-35-<model>-<run>-<n>), never in the real "xrclaw" session, and measures the raw reply: the text after
the agent's last tool call, which the endpoint returns without streaming, as XR Claw shows it. Holding remarks and
the introduction's marker line are left out of the counts.

Target (#35): at least 9 of 10 task replies with at most 2 sentences and about 40 words, small talk with at most
3 sentences, and no emoji or markdown at all. Each prompt is sent once per LLM; the numbers vary from run to run.

The gateway must be reachable (./start-xr-claw-services.sh opens the tunnel); the token is read from OPENCLAW_GATEWAY_TOKEN
or UserSettings/OpenClawToken.txt.

Usage:
  uv run tools/agent/measure_style.py [--run NAME] [--models a,b,c] [--url http://127.0.0.1:18789] [--show] [--primed]
"""
import argparse
import json
import os
import re
import time
import urllib.request
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent.parent
MODELS = ["litellm/gwdg-deepseek-v4-flash", "litellm/nebius-deepseek-v4-flash-0731", "litellm/gwdg-qwen3.8-27b"]
TASKS = [
    "Check the weather in Christchurch this afternoon. Is there any rain expected?",
    "What time is it in Tokyo right now?",
    "What is fifteen percent of eighty?",
    "When does the sun set in Kiel today?",
    "What's the capital of Australia?",
    "How long does a train from Hamburg to Berlin take?",
    "How is the weather in Auckland tonight?",
    "What's the weather forecast for Kiel tomorrow?",
    "What's in the news today?",
    "How tall is Mount Everest?",
]
SMALL_TALK = [
    "I'm a bit tired today.",
    "I just got back from a walk by the sea.",
    "What do you like to do when nobody is talking to you?",
    "Tell me something about yourself.",
]
TASK_SENTENCES, TASK_WORDS, TALK_SENTENCES = 2, 40, 3

# Earlier turns as the real agent session had them on 2026-10-16 (#35), sent before the prompt with --primed: the
# agent imitates its own earlier replies, so a fresh probe session understates emoji and length.
PRIMING = [
    ("user", "[conversation start: app started]"),
    ("assistant", "Hey, welcome back! \U0001F642 Who's that with me today?"),
    ("user", "[guest] What's the weather like in Paris tomorrow?"),
    ("assistant", "Tomorrow (Saturday, Oct 17) in Paris: a nice day shaping up. High of **16\u00b0C**, low of **11\u00b0C**, "
                  "about 6 hours of sun. Sunny through midday, then some clouds roll in by late afternoon, with only a "
                  "small chance of a shower in the evening (around 10%). Perfect for a walk along the Seine! \U0001F324\ufe0f"),
]

EMOJI = re.compile("[\U0001F000-\U0001FAFF☀-➿⬀-⯿️]")
MARKDOWN = re.compile(r"\*\*|__|`|^\s*#{1,6}\s|^\s*[-*•]\s|^\s*\d+[.)]\s|\[[^\]]*\]\([^)]*\)", re.M)
MARKERS = re.compile(r"\[holding:[^\]]*\]|^\s*\[user:[^\]]*\]\s*$", re.M)
SENTENCE = re.compile(r"[^.!?…]*[A-Za-z0-9][^.!?…]*(?:[.!?…]+|$)")


def token():
    t = os.environ.get("OPENCLAW_GATEWAY_TOKEN") or (ROOT / "UserSettings" / "OpenClawToken.txt").read_text().strip()
    if not t:
        raise SystemExit("No token: set OPENCLAW_GATEWAY_TOKEN or create UserSettings/OpenClawToken.txt.")
    return t


def ask(url, tok, model, user, text, primed=False):
    earlier = [{"role": r, "content": c} for r, c in PRIMING] if primed else []
    body = json.dumps({"model": "openclaw/xrclaw", "user": user,
                       "messages": earlier + [{"role": "user", "content": "[guest] " + text}]}).encode()
    req = urllib.request.Request(url.rstrip("/") + "/v1/chat/completions", data=body, headers={
        "Authorization": "Bearer " + tok, "Content-Type": "application/json", "x-openclaw-model": model})
    start = time.time()
    try:
        with urllib.request.urlopen(req, timeout=180) as r:
            reply = json.load(r)["choices"][0]["message"]["content"] or ""
    except Exception as e:   # one failed prompt should not end the run
        reply = f"<error: {e}>"
    return reply, time.time() - start


def measure(reply):
    text = MARKERS.sub("", reply).strip()
    return {"sentences": len([s for s in SENTENCE.findall(text) if s.strip()]), "words": len(text.split()),
            "emoji": len(EMOJI.findall(text)), "markdown": len(MARKDOWN.findall(text))}


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--url", default="http://127.0.0.1:18789")
    ap.add_argument("--models", default=",".join(MODELS))
    ap.add_argument("--run", default=time.strftime("%H%M%S"), help="part of the probe session names")
    ap.add_argument("--show", action="store_true", help="print every reply")
    ap.add_argument("--primed", action="store_true", help="send earlier turns with emoji and long replies first (PRIMING)")
    args = ap.parse_args()
    tok = token()
    prompts = [("task", p) for p in TASKS] + [("talk", p) for p in SMALL_TALK]
    for model in args.models.split(","):
        short = model.split("/")[-1]
        with ThreadPoolExecutor(5) as pool:
            results = list(pool.map(lambda ip: ask(args.url, tok, model, f"xrclaw-probe-35-{short}-{args.run}-{ip[0]}", ip[1][1], args.primed),
                                    enumerate(prompts)))
        print(f"\n## {model}{' (primed)' if args.primed else ''}\n")
        print("| kind | prompt | sentences | words | emoji | markdown | s | ok |")
        print("|---|---|---|---|---|---|---|---|")
        ok_tasks = clean = 0
        talk_ok = True
        for (kind, prompt), (reply, secs) in zip(prompts, results):
            m = measure(reply)
            ok = not reply.startswith("<error") and m["sentences"] <= (TASK_SENTENCES if kind == "task" else TALK_SENTENCES) and \
                (kind == "talk" or m["words"] <= TASK_WORDS) and not m["emoji"] and not m["markdown"]
            ok_tasks += kind == "task" and ok
            talk_ok &= kind == "task" or ok
            clean += not m["emoji"] and not m["markdown"]
            print(f"| {kind} | {prompt[:40]} | {m['sentences']} | {m['words']} | {m['emoji']} | {m['markdown']} | {secs:.0f} | {'yes' if ok else 'no'} |")
            if args.show:
                print(f"|  |  {json.dumps(reply)[:400]} | | | | | | |")
        print(f"\nTask replies within target: {ok_tasks}/{len(TASKS)}; small talk within target: {'yes' if talk_ok else 'no'}; "
              f"free of emoji and markdown: {clean}/{len(prompts)}")


if __name__ == "__main__":
    main()
