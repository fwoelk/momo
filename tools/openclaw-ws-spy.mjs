#!/usr/bin/env node
// Captures live OpenClaw gateway WebSocket event frames on a probe session using the exact
// connect + sessions.messages.subscribe handshake of OpenClawAgentSession.cs.
//
//   node tools/openclaw-ws-spy.mjs <probe-name> [message]
//
// Example:
//   node tools/openclaw-ws-spy.mjs 217 "Call list_workspace_items."
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const probe = process.argv[2];
const message = process.argv[3];
if (!probe) {
  console.error("usage: node tools/openclaw-ws-spy.mjs <probe-name> [message]");
  process.exit(2);
}

const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const token = (
  process.env.OPENCLAW_GATEWAY_TOKEN ||
  fs.readFileSync(path.join(repoRoot, "UserSettings/OpenClawToken.txt"), "utf8")
).trim();
const wsUrl = process.env.OPENCLAW_WS_URL || "ws://127.0.0.1:18789";
const sessionKey = `agent:xrclaw:openai-user:xrclaw-probe-${probe}`;
const timeoutMs = Number(process.env.WS_SPY_TIMEOUT_MS || 25000);

const ws = new WebSocket(wsUrl);
ws.onerror = (err) => {
  console.error("WebSocket error:", err.message || err);
  process.exit(1);
};
ws.onmessage = (ev) => {
  const frame = JSON.parse(String(ev.data));
  if (frame.type === "event" && frame.event === "connect.challenge") {
    ws.send(JSON.stringify({
      type: "req",
      id: "connect",
      method: "connect",
      params: {
        minProtocol: 4,
        maxProtocol: 4,
        client: { id: "gateway-client", version: "0.3.0", platform: "unity", mode: "backend" },
        role: "operator",
        scopes: ["operator.read", "operator.write", "operator.admin"],
        caps: ["tool-events", "chat-only-assistant-text"],
        auth: { token },
      },
    }));
  } else if (frame.type === "res" && frame.id === "connect") {
    if (!frame.ok) {
      console.error("connect failed:", JSON.stringify(frame.error));
      process.exit(1);
    }
    ws.send(JSON.stringify({ type: "req", id: "sub", method: "sessions.messages.subscribe", params: { key: sessionKey } }));
  } else if (frame.type === "res" && frame.id === "sub") {
    if (!frame.ok) {
      console.error("subscribe failed:", JSON.stringify(frame.error));
      process.exit(1);
    }
    console.log(`subscribed: ${sessionKey}`);
    if (message) {
      ws.send(JSON.stringify({
        type: "req",
        id: "send",
        method: "chat.send",
        params: { sessionKey, message, idempotencyKey: `spy-${Date.now()}` },
      }));
    }
  } else if (frame.type === "event" && frame.payload?.sessionKey === sessionKey) {
    const p = frame.payload;
    const summary = {
      event: frame.event,
      stream: p.stream,
      state: p.state,
      messageSeq: p.messageSeq,
      role: p.message?.role,
      data: p.data,
    };
    console.log(JSON.stringify(summary));
    if (frame.event === "chat" && (p.state === "final" || p.state === "error" || p.state === "aborted")) {
      setTimeout(() => process.exit(0), 500);
    }
  }
};

setTimeout(() => {
  console.error(`timed out after ${timeoutMs} ms`);
  process.exit(0);
}, timeoutMs);
