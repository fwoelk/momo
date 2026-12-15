import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { afterEach, beforeEach, describe, it } from "node:test";
import { createLookHttpRoutes } from "../src/http.js";
import { LookBroker, createLookTool, LOOK_MAX_BYTES } from "../src/tools.js";
import { startServer } from "./server.js";

// A little JPEG-shaped byte string; the tool does not decode it, it only carries it.
const JPEG = Buffer.from([0xff, 0xd8, 0xff, 0xe0, 0x00, 0x10, 0x4a, 0x46, 0x49, 0x46, 0xff, 0xd9]);

describe("look", () => {
  it("returns a picture posted before the wait as image content beside a short text", async () => {
    const broker = new LookBroker();
    const server = await startServer(createLookHttpRoutes(broker));
    try {
      const post = await fetch(`${server.baseUrl}/xrclaw/look/call-1`, {
        method: "POST",
        headers: { "Content-Type": "image/jpeg" },
        body: JPEG,
      });
      assert.equal(post.status, 200);

      const result = await createLookTool(broker, 50).execute("call-1", {});
      assert.deepEqual(result.content, [
        { type: "image", data: JPEG.toString("base64"), mimeType: "image/jpeg" },
        { type: "text", text: "This is what the user's headset camera sees now." },
      ]);
    } finally {
      await server.close();
    }
  });

  it("returns a picture posted while the tool is waiting", async () => {
    const broker = new LookBroker();
    const server = await startServer(createLookHttpRoutes(broker));
    try {
      const pending = createLookTool(broker, 500).execute("call-2", {});
      const post = await fetch(`${server.baseUrl}/xrclaw/look/call-2`, {
        method: "POST",
        headers: { "Content-Type": "image/jpeg" },
        body: JPEG,
      });
      assert.equal(post.status, 200);

      const result = await pending;
      assert.equal(result.content[0].type, "image");
      assert.equal((result.content[0] as { data: string }).data, JPEG.toString("base64"));
    } finally {
      await server.close();
    }
  });

  it("answers camera off when the headset posts off", async () => {
    const broker = new LookBroker();
    const server = await startServer(createLookHttpRoutes(broker));
    try {
      const post = await fetch(`${server.baseUrl}/xrclaw/look/call-off`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ state: "off" }),
      });
      assert.equal(post.status, 200);

      const result = await createLookTool(broker, 50).execute("call-off", {});
      assert.deepEqual(result.content, [{ type: "text", text: "camera off" }]);
      assert.deepEqual(result.details, { picture: false });
    } finally {
      await server.close();
    }
  });

  it("answers camera off when nobody posts before the wait ends", async () => {
    const broker = new LookBroker();
    const server = await startServer(createLookHttpRoutes(broker));
    try {
      const started = Date.now();
      const result = await createLookTool(broker, 50).execute("call-none", {});
      assert.deepEqual(result.content, [{ type: "text", text: "camera off" }]);
      assert.deepEqual(result.details, { picture: false });
      assert.ok(Date.now() - started >= 40, "waited for the timeout");
    } finally {
      await server.close();
    }
  });

  it("rejects a body over the size limit and answers camera off", async () => {
    const broker = new LookBroker();
    const server = await startServer(createLookHttpRoutes(broker));
    try {
      const post = await fetch(`${server.baseUrl}/xrclaw/look/call-big`, {
        method: "POST",
        headers: { "Content-Type": "image/jpeg" },
        body: Buffer.alloc(LOOK_MAX_BYTES + 1, 0xff),
      });
      assert.equal(post.status, 413);

      const result = await createLookTool(broker, 50).execute("call-big", {});
      assert.deepEqual(result.content, [{ type: "text", text: "camera off" }]);
    } finally {
      await server.close();
    }
  });

  it("rejects an empty picture body and a body that is not a JPEG", async () => {
    const broker = new LookBroker();
    const server = await startServer(createLookHttpRoutes(broker));
    try {
      const empty = await fetch(`${server.baseUrl}/xrclaw/look/call-empty`, {
        method: "POST",
        headers: { "Content-Type": "image/jpeg" },
        body: "",
      });
      assert.equal(empty.status, 400);

      const wrongType = await fetch(`${server.baseUrl}/xrclaw/look/call-wrong`, {
        method: "POST",
        headers: { "Content-Type": "text/plain" },
        body: "hello",
      });
      assert.equal(wrongType.status, 415);

      const result = await createLookTool(broker, 50).execute("call-empty", {});
      assert.deepEqual(result.content, [{ type: "text", text: "camera off" }]);
    } finally {
      await server.close();
    }
  });

  it("drops a post that is never asked for after a short time", async () => {
    const broker = new LookBroker(10);
    broker.post("call-stale", JPEG);
    await new Promise((resolve) => setTimeout(resolve, 30));

    const result = await createLookTool(broker, 50).execute("call-stale", {});
    assert.deepEqual(result.content, [{ type: "text", text: "camera off" }]);
  });
});
