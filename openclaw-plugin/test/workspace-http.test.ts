import assert from "node:assert/strict";
import fs from "node:fs";
import http from "node:http";
import os from "node:os";
import path from "node:path";
import { afterEach, beforeEach, describe, it } from "node:test";
import { registerXrClawPlugin, type PluginApiLike, type RegisteredHttpRoute, type ToolLike } from "../src/register.js";
import { startServer } from "./server.js";

async function startPluginServer(workspaceDir: string, options?: { scrollQueryTimeoutMs?: number }) {
  const toolFactories = new Map<string, (ctx: { workspaceDir?: string }) => ToolLike>();
  const routes: RegisteredHttpRoute[] = [];

  const api: PluginApiLike = {
    config: {
      agents: {
        entries: {
          xrclaw: { workspace: workspaceDir },
        },
      },
    },
    registerTool(toolOrFactory, opts) {
      if (typeof toolOrFactory === "function") {
        const name = opts?.name ?? toolOrFactory({ workspaceDir }).name;
        toolFactories.set(name, toolOrFactory);
      } else {
        toolFactories.set(toolOrFactory.name, () => toolOrFactory);
      }
    },
    registerHttpRoute(route) {
      routes.push(route);
    },
  };

  registerXrClawPlugin(api, options);

  const server = await startServer(routes);

  return {
    baseUrl: server.baseUrl,
    port: server.port,
    routes,
    tool(name: string, overrideWorkspaceDir?: string): ToolLike {
      const factory = toolFactories.get(name);
      assert.ok(factory, `Expected tool "${name}" to be registered`);
      return factory({ workspaceDir: overrideWorkspaceDir ?? workspaceDir });
    },
    close: server.close,
  };
}

describe("workspace HTTP routes", () => {
  let workspaceDir: string;

  beforeEach(() => {
    workspaceDir = fs.mkdtempSync(path.join(os.tmpdir(), "xrclaw-http-"));
  });

  afterEach(() => {
    fs.rmSync(workspaceDir, { recursive: true, force: true });
  });

  it("registers the HTTP routes: four with gateway bearer-token authentication, the website route with plugin authentication", async () => {
    const srv = await startPluginServer(workspaceDir);
    try {
      const summary = srv.routes.map((r) => ({ path: r.path, auth: r.auth, match: r.match ?? "exact" }));
      assert.deepEqual(summary, [
        { path: "/xrclaw/workspace", auth: "gateway", match: "exact" },
        { path: "/xrclaw/workspace/items", auth: "gateway", match: "exact" },
        { path: "/xrclaw/workspace/items/", auth: "gateway", match: "prefix" },
        { path: "/xrclaw/workspace/files/", auth: "gateway", match: "prefix" },
        { path: "/xrclaw/workspace/web/", auth: "plugin", match: "prefix" },
        { path: "/xrclaw/workspace/scroll/", auth: "gateway", match: "prefix" },
        { path: "/xrclaw/look/", auth: "gateway", match: "prefix" },
      ]);
    } finally {
      await srv.close();
    }
  });

  it("serves GET /xrclaw/workspace with pruned manifest items", async () => {
    const keptFile = path.join(workspaceDir, "kept.md");
    const goneFile = path.join(workspaceDir, "gone.md");
    fs.writeFileSync(keptFile, "# Kept");
    fs.writeFileSync(goneFile, "# Gone");

    const srv = await startPluginServer(workspaceDir);
    try {
      const open = srv.tool("open_workspace_item");
      await open.execute("c1", { title: "Kept", kind: "markdown", source: "kept.md" });
      await open.execute("c2", { title: "Gone", kind: "markdown", source: "gone.md" });
      fs.unlinkSync(goneFile);

      const res = await fetch(`${srv.baseUrl}/xrclaw/workspace`);
      assert.equal(res.status, 200);
      assert.match(res.headers.get("content-type") ?? "", /application\/json/);

      const body = (await res.json()) as { items: Array<{ id: string; title: string; source: string; revision: number }> };
      assert.deepEqual(body, {
        items: [
          {
            id: "kept",
            title: "Kept",
            kind: "markdown",
            source: "kept.md",
            revision: 1,
          },
        ],
      });
    } finally {
      await srv.close();
    }
  });

  it("silently removes an item on DELETE /xrclaw/workspace/items/:id and returns 404 when absent", async () => {
    fs.writeFileSync(path.join(workspaceDir, "notes.md"), "notes");

    const srv = await startPluginServer(workspaceDir);
    try {
      await srv.tool("open_workspace_item").execute("c1", { title: "Notes", kind: "markdown", source: "notes.md" });

      const del = await fetch(`${srv.baseUrl}/xrclaw/workspace/items/notes`, { method: "DELETE" });
      assert.equal(del.status, 204);

      const secondDel = await fetch(`${srv.baseUrl}/xrclaw/workspace/items/notes`, { method: "DELETE" });
      assert.equal(secondDel.status, 404);

      const manifestRes = await fetch(`${srv.baseUrl}/xrclaw/workspace`);
      assert.deepEqual(await manifestRes.json(), { items: [] });
    } finally {
      await srv.close();
    }
  });

  it("ticks and unticks a task item on POST /xrclaw/workspace/items/:id/tasks/:index, changing only the brackets and bumping the revision (#342)", async () => {
    const file = path.join(workspaceDir, "todo.md");
    fs.writeFileSync(file, "# Todo\r\n- [ ] a\r\n- [x] b\r\n");

    const srv = await startPluginServer(workspaceDir);
    try {
      await srv.tool("open_workspace_item").execute("c1", { title: "Todo", kind: "markdown", source: "todo.md" });
      const post = (index: number, body: unknown) =>
        fetch(`${srv.baseUrl}/xrclaw/workspace/items/todo/tasks/${index}`, { method: "POST", body: JSON.stringify(body) });

      const ticked = await post(0, { checked: true, revision: 1 });
      assert.equal(ticked.status, 200);
      assert.deepEqual(await ticked.json(), { item: { id: "todo", title: "Todo", kind: "markdown", source: "todo.md", revision: 2 } });
      assert.equal(fs.readFileSync(file, "utf8"), "# Todo\r\n- [x] a\r\n- [x] b\r\n");

      const unticked = await post(1, { checked: false, revision: 2 });
      assert.equal(unticked.status, 200);
      assert.equal(fs.readFileSync(file, "utf8"), "# Todo\r\n- [x] a\r\n- [ ] b\r\n");
    } finally {
      await srv.close();
    }
  });

  it("keeps the file mode of a note and leaves no temporary file after a task toggle (#342)", async () => {
    const file = path.join(workspaceDir, "todo.md");
    fs.writeFileSync(file, "- [ ] a\n");
    fs.chmodSync(file, 0o640);

    const srv = await startPluginServer(workspaceDir);
    try {
      await srv.tool("open_workspace_item").execute("c1", { title: "Todo", kind: "markdown", source: "todo.md" });
      const res = await fetch(`${srv.baseUrl}/xrclaw/workspace/items/todo/tasks/0`, {
        method: "POST",
        body: JSON.stringify({ checked: true, revision: 1 }),
      });
      assert.equal(res.status, 200);
      assert.equal(fs.statSync(file).mode & 0o777, 0o640);
      assert.deepEqual(fs.readdirSync(workspaceDir).filter((f) => f.includes(".tmp.")), []);
    } finally {
      await srv.close();
    }
  });

  it("refuses a task toggle with 409 for an outdated revision, 404 for an unknown item or index, 400 for a bad request, and leaves the file alone (#342)", async () => {
    const file = path.join(workspaceDir, "todo.md");
    fs.writeFileSync(file, "- [ ] a\n");
    fs.writeFileSync(path.join(workspaceDir, "main.cs"), "// - [ ] not a note\n");

    const srv = await startPluginServer(workspaceDir);
    try {
      const open = srv.tool("open_workspace_item");
      await open.execute("c1", { title: "Todo", kind: "markdown", source: "todo.md" });
      await open.execute("c2", { title: "Code", kind: "code", source: "main.cs" });
      await open.execute("c3", { title: "Site", kind: "web", source: "https://example.com" });
      const post = (id: string, index: number, body: string) =>
        fetch(`${srv.baseUrl}/xrclaw/workspace/items/${id}/tasks/${index}`, { method: "POST", body });
      const good = JSON.stringify({ checked: true, revision: 1 });

      const outdated = await post("todo", 0, JSON.stringify({ checked: true, revision: 7 }));
      assert.equal(outdated.status, 409);
      assert.equal((await post("nope", 0, good)).status, 404);
      assert.equal((await post("todo", 1, good)).status, 404);
      assert.equal((await post("code", 0, good)).status, 400);
      assert.equal((await post("site", 0, good)).status, 400);
      assert.equal((await post("todo", 0, "not json")).status, 400);
      assert.equal((await post("todo", 0, JSON.stringify({ checked: "yes", revision: 1 }))).status, 400);
      assert.equal((await post("todo", 0, JSON.stringify({ checked: true }))).status, 400);

      assert.equal(fs.readFileSync(file, "utf8"), "- [ ] a\n");
      const manifest = (await (await fetch(`${srv.baseUrl}/xrclaw/workspace`)).json()) as { items: { id: string; revision: number }[] };
      assert.equal(manifest.items.find((i) => i.id === "todo")?.revision, 1);
    } finally {
      await srv.close();
    }
  });

  it("opens a website item on POST /xrclaw/workspace/items and rejects non-https URLs and bad bodies (#341)", async () => {
    const srv = await startPluginServer(workspaceDir);
    try {
      const post = (body: unknown) =>
        fetch(`${srv.baseUrl}/xrclaw/workspace/items`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify(body),
        });

      const ok = await post({ title: "example.com", source: "https://example.com/a" });
      assert.equal(ok.status, 201);
      assert.deepEqual(await ok.json(), { id: "example-com", title: "example.com", kind: "web", source: "https://example.com/a", revision: 1 });

      const manifest = (await (await fetch(`${srv.baseUrl}/xrclaw/workspace`)).json()) as { items: { id: string }[] };
      assert.deepEqual(manifest.items.map((i) => i.id), ["example-com"]);

      assert.equal((await post({ title: "x", source: "mailto:a@b.c" })).status, 400);
      assert.equal((await post({ title: "x", source: "notes.html" })).status, 400, "only URLs, no workspace files");
      assert.equal((await post({ title: "x" })).status, 400);

      const get = await fetch(`${srv.baseUrl}/xrclaw/workspace/items`);
      assert.equal(get.status, 405);
    } finally {
      await srv.close();
    }
  });

  it("serves workspace files with Content-Type, Accept-Ranges, HEAD, and 404 for missing files", async () => {
    fs.mkdirSync(path.join(workspaceDir, "sub"), { recursive: true });
    fs.writeFileSync(path.join(workspaceDir, "sub/readme.md"), "# Hello XR\n");

    const srv = await startPluginServer(workspaceDir);
    try {
      const res = await fetch(`${srv.baseUrl}/xrclaw/workspace/files/sub/readme.md`);
      assert.equal(res.status, 200);
      assert.match(res.headers.get("content-type") ?? "", /text\/markdown/);
      assert.equal(res.headers.get("accept-ranges"), "bytes");
      assert.equal(await res.text(), "# Hello XR\n");

      const head = await fetch(`${srv.baseUrl}/xrclaw/workspace/files/sub/readme.md`, { method: "HEAD" });
      assert.equal(head.status, 200);
      assert.equal(head.headers.get("content-length"), String(Buffer.byteLength("# Hello XR\n")));
      assert.equal(await head.text(), "");

      const missing = await fetch(`${srv.baseUrl}/xrclaw/workspace/files/sub/missing.md`);
      assert.equal(missing.status, 404);
    } finally {
      await srv.close();
    }
  });

  it("gives workspace .html website items a webKey in the manifest, and no other item", async () => {
    fs.mkdirSync(path.join(workspaceDir, "pages"), { recursive: true });
    fs.writeFileSync(path.join(workspaceDir, "pages/plan.html"), "<h1>Plan</h1>");
    fs.writeFileSync(path.join(workspaceDir, "notes.md"), "# Notes");

    const srv = await startPluginServer(workspaceDir);
    try {
      await srv.tool("open_workspace_item").execute("c1", { title: "Notes", kind: "markdown", source: "notes.md" });
      await srv.tool("open_workspace_item").execute("c2", { title: "Plan", kind: "web", source: "pages/plan.html" });

      const body = (await (await fetch(`${srv.baseUrl}/xrclaw/workspace`)).json()) as { items: Array<{ id: string; webKey?: string }> };
      assert.equal(body.items.find((item) => item.id === "notes")?.webKey, undefined);
      assert.match(body.items.find((item) => item.id === "plan")?.webKey ?? "", /^[0-9a-f]{32}$/);

      await srv.tool("open_workspace_item").execute("c3", { title: "Site", kind: "web", source: "https://example.com/" });
      const after = (await (await fetch(`${srv.baseUrl}/xrclaw/workspace`)).json()) as { items: Array<{ id: string; webKey?: string }> };
      assert.deepEqual(after.items.map((item) => item.id), ["notes", "plan", "site"], "multiple website items coexist in the manifest");
      assert.match(after.items.find((item) => item.id === "plan")?.webKey ?? "", /^[0-9a-f]{32}$/);
      assert.equal(after.items.find((item) => item.id === "site")?.webKey, undefined);
    } finally {
      await srv.close();
    }
  });

  it("gives a website a webVersion that changes when a file in its folder changes, and keeps it otherwise", async () => {
    fs.mkdirSync(path.join(workspaceDir, "pages"), { recursive: true });
    fs.writeFileSync(path.join(workspaceDir, "pages/plan.html"), "<h1>Plan</h1>");
    fs.utimesSync(path.join(workspaceDir, "pages/plan.html"), new Date(1_700_000_000_000), new Date(1_700_000_000_000));

    const srv = await startPluginServer(workspaceDir);
    try {
      await srv.tool("open_workspace_item").execute("c1", { title: "Plan", kind: "web", source: "pages/plan.html" });
      const version = async () =>
        ((await (await fetch(`${srv.baseUrl}/xrclaw/workspace`)).json()) as { items: Array<{ webVersion?: string }> }).items[0].webVersion;

      const first = await version();
      assert.match(first ?? "", /^\d+$/);
      assert.equal(await version(), first, "unchanged files keep the version");

      await srv.tool("update_workspace_item").execute("c2", { id: "plan", title: "Plan v2" });
      assert.equal(await version(), first, "a title update is not a content change");

      fs.writeFileSync(path.join(workspaceDir, "pages/style.css"), "body{}");
      assert.notEqual(await version(), first, "a changed file beside the page changes the version");
    } finally {
      await srv.close();
    }
  });

  it("serves a website's .html file and the files beside it under its webKey, without a bearer token", async () => {
    fs.mkdirSync(path.join(workspaceDir, "pages/img"), { recursive: true });
    fs.writeFileSync(path.join(workspaceDir, "pages/plan.html"), "<h1>Plan</h1>");
    fs.writeFileSync(path.join(workspaceDir, "pages/img/logo.svg"), "<svg/>");
    fs.writeFileSync(path.join(workspaceDir, "secret.txt"), "secret");

    const srv = await startPluginServer(workspaceDir);
    try {
      await srv.tool("open_workspace_item").execute("c1", { title: "Plan", kind: "web", source: "pages/plan.html" });
      const { items } = (await (await fetch(`${srv.baseUrl}/xrclaw/workspace`)).json()) as { items: Array<{ webKey: string }> };
      const web = `${srv.baseUrl}/xrclaw/workspace/web/${items[0].webKey}`;

      const page = await fetch(`${web}/plan.html`);
      assert.equal(page.status, 200);
      assert.match(page.headers.get("content-type") ?? "", /text\/html/);
      assert.equal(await page.text(), "<h1>Plan</h1>");
      assert.equal((await fetch(`${web}/plan.html?v=1700000000000`)).status, 200, "the version query does not change which file is served");

      const logo = await fetch(`${web}/img/logo.svg`);
      assert.equal(logo.status, 200);
      assert.equal(logo.headers.get("content-type"), "image/svg+xml");

      assert.equal((await fetch(`${web}/plan.html`, { method: "HEAD" })).status, 200);
      assert.equal((await fetch(`${web}/missing.html`)).status, 404);
      assert.equal((await fetch(`${web}/../secret.txt`)).status, 404, "outside the website's folder");
      assert.equal((await fetch(`${web}/%2e%2e/secret.txt`)).status, 404, "encoded traversal");
      assert.equal((await fetch(`${srv.baseUrl}/xrclaw/workspace/web/${"0".repeat(32)}/plan.html`)).status, 404, "unknown key");
      assert.equal((await fetch(`${srv.baseUrl}/xrclaw/workspace/web/`)).status, 404);
    } finally {
      await srv.close();
    }
  });

  it("stops serving a website's files when its item is closed", async () => {
    fs.writeFileSync(path.join(workspaceDir, "plan.html"), "<h1>Plan</h1>");

    const srv = await startPluginServer(workspaceDir);
    try {
      await srv.tool("open_workspace_item").execute("c1", { title: "Plan", kind: "web", source: "plan.html" });
      const { items } = (await (await fetch(`${srv.baseUrl}/xrclaw/workspace`)).json()) as { items: Array<{ id: string; webKey: string }> };
      const url = `${srv.baseUrl}/xrclaw/workspace/web/${items[0].webKey}/plan.html`;
      assert.equal((await fetch(url)).status, 200);

      await srv.tool("close_workspace_item").execute("c2", { id: items[0].id });
      assert.equal((await fetch(url)).status, 404);
    } finally {
      await srv.close();
    }
  });

  it("blocks path traversal and symlink escapes on GET /xrclaw/workspace/files/<path>", async () => {
    const outsideDir = fs.mkdtempSync(path.join(os.tmpdir(), "xrclaw-outside-"));
    const secretFile = path.join(outsideDir, "secret.txt");
    fs.writeFileSync(secretFile, "top-secret");
    fs.symlinkSync(secretFile, path.join(workspaceDir, "link.txt"));

    const srv = await startPluginServer(workspaceDir);
    const rawGet = (rawPath: string) =>
      new Promise<number>((resolve, reject) => {
        const req = http.request({ hostname: "127.0.0.1", port: srv.port, path: rawPath, method: "GET" }, (res) => {
          res.resume();
          resolve(res.statusCode ?? 0);
        });
        req.on("error", reject);
        req.end();
      });

    try {
      assert.equal(await rawGet("/xrclaw/workspace/files/../secret.txt"), 403);
      assert.equal(await rawGet("/xrclaw/workspace/files/%2e%2e/secret.txt"), 403);
      assert.equal(await rawGet("/xrclaw/workspace/files/sub/../../secret.txt"), 403);

      const symlinkEscape = await fetch(`${srv.baseUrl}/xrclaw/workspace/files/link.txt`);
      assert.equal(symlinkEscape.status, 403);
    } finally {
      await srv.close();
      fs.rmSync(outsideDir, { recursive: true, force: true });
    }
  });

  it("supports HTTP Range requests (206 Partial Content and 416 Range Not Satisfiable)", async () => {
    const payload = "0123456789abcdef"; // 16 bytes
    fs.writeFileSync(path.join(workspaceDir, "data.txt"), payload);

    const srv = await startPluginServer(workspaceDir);
    try {
      const part1 = await fetch(`${srv.baseUrl}/xrclaw/workspace/files/data.txt`, {
        headers: { Range: "bytes=0-4" },
      });
      assert.equal(part1.status, 206);
      assert.equal(part1.headers.get("content-range"), "bytes 0-4/16");
      assert.equal(part1.headers.get("content-length"), "5");
      assert.equal(await part1.text(), "01234");

      const openEnded = await fetch(`${srv.baseUrl}/xrclaw/workspace/files/data.txt`, {
        headers: { Range: "bytes=10-" },
      });
      assert.equal(openEnded.status, 206);
      assert.equal(openEnded.headers.get("content-range"), "bytes 10-15/16");
      assert.equal(await openEnded.text(), "abcdef");

      const suffix = await fetch(`${srv.baseUrl}/xrclaw/workspace/files/data.txt`, {
        headers: { Range: "bytes=-4" },
      });
      assert.equal(suffix.status, 206);
      assert.equal(suffix.headers.get("content-range"), "bytes 12-15/16");
      assert.equal(await suffix.text(), "cdef");

      const invalid = await fetch(`${srv.baseUrl}/xrclaw/workspace/files/data.txt`, {
        headers: { Range: "bytes=100-200" },
      });
      assert.equal(invalid.status, 416);
      assert.equal(invalid.headers.get("content-range"), "bytes */16");
    } finally {
      await srv.close();
    }
  });

  it("shares manifest and serves files across sandboxed tool workspaceDir and HTTP routes", async () => {
    const sandboxDir = fs.mkdtempSync(path.join(os.tmpdir(), "xrclaw-sandbox-"));
    fs.mkdirSync(path.join(sandboxDir, "workspace"), { recursive: true });
    fs.writeFileSync(path.join(sandboxDir, "workspace/sandbox-note.md"), "# From Sandbox\n");

    const srv = await startPluginServer(workspaceDir);
    try {
      const open = srv.tool("open_workspace_item", sandboxDir);
      const opened = await open.execute("c1", {
        title: "Sandbox Note",
        kind: "markdown",
        source: "workspace/sandbox-note.md",
      });
      assert.deepEqual(opened.details, {
        id: "sandbox-note",
        title: "Sandbox Note",
        kind: "markdown",
        source: "workspace/sandbox-note.md",
        revision: 1,
      });

      const manifestRes = await fetch(`${srv.baseUrl}/xrclaw/workspace`);
      assert.equal(manifestRes.status, 200);
      assert.deepEqual(await manifestRes.json(), {
        items: [
          {
            id: "sandbox-note",
            title: "Sandbox Note",
            kind: "markdown",
            source: "workspace/sandbox-note.md",
            revision: 1,
          },
        ],
      });

      const fileRes = await fetch(`${srv.baseUrl}/xrclaw/workspace/files/workspace/sandbox-note.md`);
      assert.equal(fileRes.status, 200);
      assert.equal(await fileRes.text(), "# From Sandbox\n");

      fs.writeFileSync(path.join(sandboxDir, "workspace/sandbox-note.md"), "# Updated Sandbox\n");
      const updated = await srv.tool("update_workspace_item", sandboxDir).execute("c2", { id: "sandbox-note" });
      assert.deepEqual(updated.details, {
        id: "sandbox-note",
        title: "Sandbox Note",
        kind: "markdown",
        source: "workspace/sandbox-note.md",
        revision: 2,
      });

      const updatedFileRes = await fetch(`${srv.baseUrl}/xrclaw/workspace/files/workspace/sandbox-note.md`);
      assert.equal(updatedFileRes.status, 200);
      assert.equal(await updatedFileRes.text(), "# Updated Sandbox\n");

      const del = await fetch(`${srv.baseUrl}/xrclaw/workspace/items/sandbox-note`, { method: "DELETE" });
      assert.equal(del.status, 204);

      const listed = await srv.tool("list_workspace_items", sandboxDir).execute("c3", {});
      assert.deepEqual(listed.details, { items: [] });
    } finally {
      await srv.close();
      fs.rmSync(sandboxDir, { recursive: true, force: true });
    }
  });

  it("get_workspace_item_scroll waits for client POST, first POST wins, and times out to unavailable (#310)", async () => {
    fs.writeFileSync(path.join(workspaceDir, "doc.md"), "# Doc");
    const srv = await startPluginServer(workspaceDir, { scrollQueryTimeoutMs: 80 });
    try {
      await srv.tool("open_workspace_item").execute("o1", { title: "Doc", kind: "markdown", source: "doc.md" });
      const getScroll = srv.tool("get_workspace_item_scroll");

      await assert.rejects(() => getScroll.execute("q0", { id: "missing" }), /not found/i);

      const pending = getScroll.execute("call-scroll-1", { id: "doc" });
      const firstPayload = {
        id: "doc",
        scrollable: true,
        atTop: false,
        atBottom: false,
        progress: 0.4,
        scrollOffset: 200,
        viewportHeight: 500,
        contentHeight: 1000,
      };
      const post1 = await fetch(`${srv.baseUrl}/xrclaw/workspace/scroll/call-scroll-1`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(firstPayload),
      });
      assert.equal(post1.status, 204);

      const post2 = await fetch(`${srv.baseUrl}/xrclaw/workspace/scroll/call-scroll-1`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ ...firstPayload, progress: 0.9 }),
      });
      assert.equal(post2.status, 404, "duplicate POST after resolution is ignored");

      const result = await pending;
      assert.deepEqual(result.details, firstPayload);
      assert.deepEqual(JSON.parse(result.content[0].text), firstPayload);

      const timedOut = await getScroll.execute("call-scroll-timeout", { id: "doc" });
      assert.equal(timedOut.content[0].text, "scroll position unavailable");

      const badMethod = await fetch(`${srv.baseUrl}/xrclaw/workspace/scroll/call-scroll-1`, { method: "GET" });
      assert.equal(badMethod.status, 405);

      const badJson = await fetch(`${srv.baseUrl}/xrclaw/workspace/scroll/call-scroll-bad`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: "{not json",
      });
      assert.equal(badJson.status, 400);
    } finally {
      await srv.close();
    }
  });
});
