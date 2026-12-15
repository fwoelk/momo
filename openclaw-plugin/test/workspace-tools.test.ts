import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { afterEach, beforeEach, describe, it } from "node:test";
import { registerXrClawPlugin, type PluginApiLike, type RegisteredHttpRoute, type ToolLike } from "../src/register.js";

function createHarness(workspaceDir: string) {
  const toolFactories = new Map<string, (ctx: { workspaceDir?: string }) => ToolLike>();
  const httpRoutes: RegisteredHttpRoute[] = [];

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
      httpRoutes.push(route);
    },
  };

  registerXrClawPlugin(api);

  return {
    httpRoutes,
    tool(name: string, ctx: { workspaceDir?: string } = { workspaceDir }): ToolLike {
      const factory = toolFactories.get(name);
      assert.ok(factory, `Expected tool "${name}" to be registered`);
      return factory(ctx);
    },
    toolNames(): string[] {
      return [...toolFactories.keys()];
    },
  };
}

describe("workspace tools — open and list", () => {
  let workspaceDir: string;

  beforeEach(() => {
    workspaceDir = fs.mkdtempSync(path.join(os.tmpdir(), "xrclaw-ws-"));
  });

  afterEach(() => {
    fs.rmSync(workspaceDir, { recursive: true, force: true });
  });

  it("registers report_user and all four workspace tools as direct-only and matches openclaw.plugin.json", async () => {
    const harness = createHarness(workspaceDir);
    const expectedTools = [
      "close_workspace_item",
      "gesture",
      "get_workspace_item_scroll",
      "list_workspace_items",
      "look",
      "open_workspace_item",
      "report_emotion",
      "report_lesson",
      "report_user",
      "scroll_workspace_item",
      "update_workspace_item",
    ];
    assert.deepEqual(harness.toolNames().sort(), expectedTools);

    for (const name of harness.toolNames()) {
      assert.equal(harness.tool(name).catalogMode, "direct-only", `${name} must be direct-only`);
    }

    const pluginManifest = JSON.parse(
      fs.readFileSync(new URL("../../openclaw.plugin.json", import.meta.url), "utf8"),
    ) as { contracts?: { tools?: string[] } };
    assert.deepEqual([...(pluginManifest.contracts?.tools ?? [])].sort(), expectedTools);

    const reportResult = await harness.tool("report_user").execute("r1", { name: "Jane", consent: true });
    assert.deepEqual(reportResult.details, { name: "Jane", consent: true });
  });

  it("opens a local workspace file with readable slug id, revision 1, and persists across reloads", async () => {
    fs.mkdirSync(path.join(workspaceDir, "notes"), { recursive: true });
    fs.writeFileSync(path.join(workspaceDir, "notes/project.md"), "# Project Notes\nHello\n");

    const harness = createHarness(workspaceDir);
    const open = harness.tool("open_workspace_item");

    const res = await open.execute("call-1", {
      title: "Project Notes!",
      kind: "markdown",
      source: "notes/project.md",
    });

    assert.deepEqual(res.details, {
      id: "project-notes",
      title: "Project Notes!",
      kind: "markdown",
      source: "notes/project.md",
      revision: 1,
    });
    assert.deepEqual(JSON.parse(res.content[0].text), res.details);

    // Fresh plugin instance reading from the same workspace directory sees the persisted item
    const freshHarness = createHarness(workspaceDir);
    const list = freshHarness.tool("list_workspace_items");
    const listed = await list.execute("call-2", {});
    assert.deepEqual(listed.details, {
      items: [
        {
          id: "project-notes",
          title: "Project Notes!",
          kind: "markdown",
          source: "notes/project.md",
          revision: 1,
        },
      ],
    });
  });

  it("disambiguates colliding slugs with -2, -3 suffixes and accepts https:// URLs", async () => {
    fs.writeFileSync(path.join(workspaceDir, "a.txt"), "one");
    fs.writeFileSync(path.join(workspaceDir, "b.ts"), "export const x = 1;");

    const harness = createHarness(workspaceDir);
    const open = harness.tool("open_workspace_item");

    const first = await open.execute("c1", { title: "Demo", kind: "text", source: "a.txt" });
    const second = await open.execute("c2", { title: "Demo", kind: "code", source: "b.ts" });
    const third = await open.execute("c3", {
      title: "Demo",
      kind: "markdown",
      source: "https://example.com/readme.md",
    });

    assert.equal((first.details as { id: string }).id, "demo");
    assert.equal((second.details as { id: string }).id, "demo-2");
    assert.equal((third.details as { id: string }).id, "demo-3");
    assert.equal((third.details as { source: string }).source, "https://example.com/readme.md");
  });

  it("opens web items from an https URL and from a workspace .html file", async () => {
    fs.mkdirSync(path.join(workspaceDir, "pages"), { recursive: true });
    fs.writeFileSync(path.join(workspaceDir, "pages/plan.html"), "<h1>Plan</h1>");

    const harness = createHarness(workspaceDir);
    const open = harness.tool("open_workspace_item");

    const remote = await open.execute("w1", { title: "Fahrplan", kind: "web", source: "https://example.com/fahrplan" });
    assert.deepEqual(remote.details, { id: "fahrplan", title: "Fahrplan", kind: "web", source: "https://example.com/fahrplan", revision: 1 });

    const local = await open.execute("w2", { title: "Plan", kind: "web", source: "pages/plan.html" });
    assert.deepEqual(local.details, { id: "plan", title: "Plan", kind: "web", source: "pages/plan.html", revision: 1 });
  });

  it("rejects a website source that is neither https nor a .html file", async () => {
    fs.writeFileSync(path.join(workspaceDir, "notes.md"), "# Notes");
    const harness = createHarness(workspaceDir);
    const open = harness.tool("open_workspace_item");
    await assert.rejects(() => open.execute("w1", { title: "Notes", kind: "web", source: "notes.md" }), /\.html/);
  });

  it("allows multiple website items to coexist in the manifest (#310)", async () => {
    fs.writeFileSync(path.join(workspaceDir, "a.md"), "# A");
    const harness = createHarness(workspaceDir);
    const open = harness.tool("open_workspace_item");
    const list = harness.tool("list_workspace_items");

    await open.execute("w1", { title: "First", kind: "web", source: "https://example.com/1" });
    await open.execute("m1", { title: "Notes", kind: "markdown", source: "a.md" });
    await open.execute("w2", { title: "Second", kind: "web", source: "https://example.com/2" });

    const { items } = (await list.execute("l1", {})).details as { items: Array<{ id: string }> };
    assert.deepEqual(items.map((item) => item.id).sort(), ["first", "notes", "second"]);
  });

  it("rejects missing files, path traversal, symlinks outside workspace, non-https URLs, and unrendered kinds", async () => {
    const outsideDir = fs.mkdtempSync(path.join(os.tmpdir(), "xrclaw-outside-"));
    const outsideFile = path.join(outsideDir, "secret.txt");
    fs.writeFileSync(outsideFile, "secret");
    fs.symlinkSync(outsideFile, path.join(workspaceDir, "escape.txt"));
    fs.writeFileSync(path.join(workspaceDir, "photo.png"), "fakepng");

    try {
      const harness = createHarness(workspaceDir);
      const open = harness.tool("open_workspace_item");

      await assert.rejects(
        () => open.execute("e1", { title: "Missing", kind: "markdown", source: "does-not-exist.md" }),
        /not found|does not exist/i,
      );

      await assert.rejects(
        () => open.execute("e2", { title: "Traversal", kind: "text", source: "../secret.txt" }),
        /outside|traversal|workspace/i,
      );

      await assert.rejects(
        () => open.execute("e3", { title: "Absolute", kind: "text", source: outsideFile }),
        /outside|relative|workspace/i,
      );

      await assert.rejects(
        () => open.execute("e4", { title: "Symlink", kind: "text", source: "escape.txt" }),
        /outside|workspace/i,
      );

      await assert.rejects(
        () => open.execute("e5", { title: "Http", kind: "text", source: "http://example.com/a.txt" }),
        /https/i,
      );

      await assert.rejects(
        () => open.execute("e6", { title: "Image", kind: "image", source: "photo.png" }),
        /markdown.*code.*text/i,
      );
    } finally {
      fs.rmSync(outsideDir, { recursive: true, force: true });
    }
  });

  it("prunes entries whose backing local file was deleted when listing, keeping https:// items", async () => {
    const notePath = path.join(workspaceDir, "ephemeral.md");
    fs.writeFileSync(notePath, "temp");

    const harness = createHarness(workspaceDir);
    const open = harness.tool("open_workspace_item");
    await open.execute("c1", { title: "Ephemeral", kind: "markdown", source: "ephemeral.md" });
    await open.execute("c2", { title: "Remote", kind: "markdown", source: "https://example.com/doc.md" });

    fs.unlinkSync(notePath);

    const list = harness.tool("list_workspace_items");
    const listed = await list.execute("c3", {});
    assert.deepEqual(listed.details, {
      items: [
        {
          id: "remote",
          title: "Remote",
          kind: "markdown",
          source: "https://example.com/doc.md",
          revision: 1,
        },
      ],
    });
  });

  it("keeps uppercase HTTPS:// URL items when listing instead of pruning them as missing local files", async () => {
    const harness = createHarness(workspaceDir);
    await harness.tool("open_workspace_item").execute("c1", {
      title: "Uppercase Remote",
      kind: "markdown",
      source: "HTTPS://example.com/doc.md",
    });

    const listed = await harness.tool("list_workspace_items").execute("c2", {});
    assert.deepEqual(listed.details, {
      items: [
        {
          id: "uppercase-remote",
          title: "Uppercase Remote",
          kind: "markdown",
          source: "HTTPS://example.com/doc.md",
          revision: 1,
        },
      ],
    });
  });
});

describe("workspace tools — update and close", () => {
  let workspaceDir: string;

  beforeEach(() => {
    workspaceDir = fs.mkdtempSync(path.join(os.tmpdir(), "xrclaw-ws-"));
  });

  afterEach(() => {
    fs.rmSync(workspaceDir, { recursive: true, force: true });
  });

  it("updates an item in place with id alone, and allows optional title and source updates with monotonic revision", async () => {
    fs.writeFileSync(path.join(workspaceDir, "v1.md"), "version 1");
    fs.writeFileSync(path.join(workspaceDir, "v2.md"), "version 2");

    const harness = createHarness(workspaceDir);
    const open = harness.tool("open_workspace_item");
    const update = harness.tool("update_workspace_item");
    const list = harness.tool("list_workspace_items");

    await open.execute("c1", { title: "Spec", kind: "markdown", source: "v1.md" });

    // In-place edit: only id provided
    fs.writeFileSync(path.join(workspaceDir, "v1.md"), "version 1 edited");
    const rev2 = await update.execute("c2", { id: "spec" });
    assert.deepEqual(rev2.details, {
      id: "spec",
      title: "Spec",
      kind: "markdown",
      source: "v1.md",
      revision: 2,
    });

    // Title + source swap
    const rev3 = await update.execute("c3", { id: "spec", title: "Spec v2", source: "v2.md" });
    assert.deepEqual(rev3.details, {
      id: "spec",
      title: "Spec v2",
      kind: "markdown",
      source: "v2.md",
      revision: 3,
    });

    // Persisted on disk
    const freshList = await createHarness(workspaceDir).tool("list_workspace_items").execute("c4", {});
    assert.deepEqual(freshList.details, {
      items: [
        {
          id: "spec",
          title: "Spec v2",
          kind: "markdown",
          source: "v2.md",
          revision: 3,
        },
      ],
    });

    // Also verify list on original harness matches
    assert.deepEqual((await list.execute("c5", {})).details, freshList.details);
  });

  it("rejects updating unknown id or invalid/missing source without mutating the manifest", async () => {
    fs.writeFileSync(path.join(workspaceDir, "doc.md"), "hello");
    const harness = createHarness(workspaceDir);
    await harness.tool("open_workspace_item").execute("c1", { title: "Doc", kind: "markdown", source: "doc.md" });

    const update = harness.tool("update_workspace_item");
    await assert.rejects(() => update.execute("e1", { id: "missing-id" }), /not found/i);
    await assert.rejects(() => update.execute("e2", { id: "doc", source: "../etc/passwd" }), /outside|workspace/i);
    await assert.rejects(() => update.execute("e3", { id: "doc", source: "nope.md" }), /does not exist|not found/i);

    const listed = await harness.tool("list_workspace_items").execute("c2", {});
    assert.equal((listed.details as { items: Array<{ revision: number }> }).items[0].revision, 1);
  });

  it("closes an existing item, persists removal, and rejects unknown ids cleanly", async () => {
    fs.writeFileSync(path.join(workspaceDir, "a.md"), "a");
    fs.writeFileSync(path.join(workspaceDir, "b.md"), "b");

    const harness = createHarness(workspaceDir);
    const open = harness.tool("open_workspace_item");
    const close = harness.tool("close_workspace_item");

    await open.execute("c1", { title: "First", kind: "markdown", source: "a.md" });
    await open.execute("c2", { title: "Second", kind: "markdown", source: "b.md" });

    const closed = await close.execute("c3", { id: "first" });
    assert.deepEqual(closed.details, { id: "first" });

    const remaining = await createHarness(workspaceDir).tool("list_workspace_items").execute("c4", {});
    assert.deepEqual(
      (remaining.details as { items: Array<{ id: string }> }).items.map((i) => i.id),
      ["second"],
    );

    await assert.rejects(() => close.execute("e1", { id: "first" }), /not found/i);
  });
});

describe("workspace tools — scroll_workspace_item", () => {
  let workspaceDir: string;

  beforeEach(() => {
    workspaceDir = fs.mkdtempSync(path.join(os.tmpdir(), "xrclaw-ws-scroll-"));
  });

  afterEach(() => {
    fs.rmSync(workspaceDir, { recursive: true, force: true });
  });

  it("scrolls an open workspace item with default pages 0.8, custom pages, and top/bottom", async () => {
    fs.writeFileSync(path.join(workspaceDir, "notes.md"), "# Notes");
    const harness = createHarness(workspaceDir);
    await harness.tool("open_workspace_item").execute("o1", { title: "Notes", kind: "markdown", source: "notes.md" });
    await harness.tool("open_workspace_item").execute("o2", { title: "Docs", kind: "web", source: "https://example.com/" });

    const scroll = harness.tool("scroll_workspace_item");

    const downDefault = await scroll.execute("s1", { id: "notes", direction: "down" });
    assert.deepEqual(downDefault.details, { id: "notes", direction: "down", pages: 0.8 });

    const upCustom = await scroll.execute("s2", { id: "docs", direction: "up", pages: 0.3 });
    assert.deepEqual(upCustom.details, { id: "docs", direction: "up", pages: 0.3 });

    const top = await scroll.execute("s3", { id: "docs", direction: "top", pages: 2 });
    assert.deepEqual(top.details, { id: "docs", direction: "top" });

    const bottom = await scroll.execute("s4", { id: "notes", direction: "bottom" });
    assert.deepEqual(bottom.details, { id: "notes", direction: "bottom" });
  });

  it("rejects unknown item ids, invalid directions, and non-positive pages", async () => {
    fs.writeFileSync(path.join(workspaceDir, "notes.md"), "# Notes");
    const harness = createHarness(workspaceDir);
    await harness.tool("open_workspace_item").execute("o1", { title: "Notes", kind: "markdown", source: "notes.md" });

    const scroll = harness.tool("scroll_workspace_item");
    await assert.rejects(() => scroll.execute("e1", { id: "missing", direction: "down" }), /not found/i);
    await assert.rejects(() => scroll.execute("e2", { id: "notes", direction: "left" }), /direction/i);
    await assert.rejects(() => scroll.execute("e3", { id: "notes", direction: "down", pages: 0 }), /pages/i);
    await assert.rejects(() => scroll.execute("e4", { id: "notes", direction: "down", pages: -1 }), /pages/i);
  });
});
