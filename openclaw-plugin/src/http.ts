import fs from "node:fs";
import type { IncomingMessage, ServerResponse } from "node:http";
import path from "node:path";
import { parseWorkspaceScrollState, type ScrollQueryBroker } from "./scroll-broker.js";
import { LOOK_MAX_BYTES, type LookBroker } from "./tools.js";
import { isHttpsUrl, TaskToggleError, WorkspacePathError, type WorkspaceStore } from "./workspace.js";

export interface HttpRouteSpec {
  path: string;
  auth: "gateway" | "plugin";
  match: "exact" | "prefix";
  handler: (req: IncomingMessage, res: ServerResponse) => Promise<boolean> | boolean;
}

const MIME_BY_EXT: Record<string, string> = {
  ".md": "text/markdown; charset=utf-8",
  ".markdown": "text/markdown; charset=utf-8",
  ".txt": "text/plain; charset=utf-8",
  ".log": "text/plain; charset=utf-8",
  ".csv": "text/csv; charset=utf-8",
  ".json": "application/json; charset=utf-8",
  ".js": "text/javascript; charset=utf-8",
  ".mjs": "text/javascript; charset=utf-8",
  ".ts": "text/typescript; charset=utf-8",
  ".tsx": "text/typescript; charset=utf-8",
  ".cs": "text/plain; charset=utf-8",
  ".py": "text/x-python; charset=utf-8",
  ".sh": "text/x-shellscript; charset=utf-8",
  ".yaml": "text/yaml; charset=utf-8",
  ".yml": "text/yaml; charset=utf-8",
  ".xml": "application/xml; charset=utf-8",
  ".html": "text/html; charset=utf-8",
  ".htm": "text/html; charset=utf-8",
  ".css": "text/css; charset=utf-8",
  ".svg": "image/svg+xml",
  ".png": "image/png",
  ".jpg": "image/jpeg",
  ".jpeg": "image/jpeg",
  ".webp": "image/webp",
  ".gif": "image/gif",
  ".mp4": "video/mp4",
  ".webm": "video/webm",
  ".mp3": "audio/mpeg",
  ".wav": "audio/wav",
  ".ogg": "audio/ogg",
  ".glb": "model/gltf-binary",
  ".gltf": "model/gltf+json",
  ".pdf": "application/pdf",
};

function contentTypeFor(filePath: string): string {
  const ext = path.extname(filePath).toLowerCase();
  return MIME_BY_EXT[ext] ?? "application/octet-stream";
}

function sendJson(res: ServerResponse, statusCode: number, body: unknown): void {
  const payload = JSON.stringify(body);
  res.statusCode = statusCode;
  res.setHeader("Content-Type", "application/json; charset=utf-8");
  res.setHeader("Content-Length", Buffer.byteLength(payload));
  res.end(payload);
}

function parseByteRange(
  rangeHeader: string,
  fileSize: number,
): { start: number; end: number } | "unsatisfiable" | "ignore" {
  const match = /^bytes=(\d*)-(\d*)$/i.exec(rangeHeader.trim());
  if (!match) {
    return "ignore";
  }

  const [, startStr, endStr] = match;
  if (!startStr && !endStr) {
    return "unsatisfiable";
  }
  if (fileSize === 0) {
    return "unsatisfiable";
  }

  let start: number;
  let end: number;

  if (!startStr) {
    // Suffix byte range: bytes=-N
    const suffixLength = Number.parseInt(endStr, 10);
    if (!Number.isFinite(suffixLength) || suffixLength <= 0) {
      return "unsatisfiable";
    }
    start = Math.max(0, fileSize - suffixLength);
    end = fileSize - 1;
  } else {
    start = Number.parseInt(startStr, 10);
    end = endStr ? Number.parseInt(endStr, 10) : fileSize - 1;
    if (!Number.isFinite(start) || !Number.isFinite(end) || start < 0 || start >= fileSize || start > end) {
      return "unsatisfiable";
    }
    end = Math.min(end, fileSize - 1);
  }

  return { start, end };
}

function streamFile(res: ServerResponse, filePath: string, start?: number, end?: number): Promise<void> {
  return new Promise((resolve, reject) => {
    const stream =
      start !== undefined && end !== undefined
        ? fs.createReadStream(filePath, { start, end })
        : fs.createReadStream(filePath);
    stream.on("error", (err) => {
      if (!res.headersSent) {
        res.statusCode = 500;
        res.end("Internal Server Error");
      } else {
        res.destroy(err);
      }
      reject(err);
    });
    res.on("finish", resolve);
    stream.pipe(res);
  });
}

function requestPathname(req: IncomingMessage): string {
  const raw = req.url ?? "/";
  const qIndex = raw.indexOf("?");
  return qIndex === -1 ? raw : raw.slice(0, qIndex);
}

async function serveFile(req: IncomingMessage, res: ServerResponse, absolutePath: string): Promise<boolean> {
  const stat = fs.statSync(absolutePath);
  const fileSize = stat.size;
  const contentType = contentTypeFor(absolutePath);
  res.setHeader("Content-Type", contentType);
  res.setHeader("Accept-Ranges", "bytes");

  const rangeHeader = req.headers.range;
  if (typeof rangeHeader === "string" && rangeHeader.trim().length > 0) {
    const parsed = parseByteRange(rangeHeader, fileSize);
    if (parsed === "unsatisfiable") {
      res.statusCode = 416;
      res.setHeader("Content-Range", `bytes */${fileSize}`);
      res.end();
      return true;
    }
    if (parsed !== "ignore") {
      const length = parsed.end - parsed.start + 1;
      res.statusCode = 206;
      res.setHeader("Content-Range", `bytes ${parsed.start}-${parsed.end}/${fileSize}`);
      res.setHeader("Content-Length", length);
      if (req.method === "HEAD") {
        res.end();
        return true;
      }
      await streamFile(res, absolutePath, parsed.start, parsed.end);
      return true;
    }
  }

  res.statusCode = 200;
  res.setHeader("Content-Length", fileSize);
  if (req.method === "HEAD") {
    res.end();
    return true;
  }
  await streamFile(res, absolutePath);
  return true;
}

const MAX_SCROLL_BODY_BYTES = 16 * 1024;

function readJsonBody(req: IncomingMessage): Promise<{ ok: true; value: unknown } | { ok: false; status: number; error: string }> {
  return new Promise((resolve) => {
    const chunks: Buffer[] = [];
    let total = 0;
    let done = false;
    req.on("data", (chunk: Buffer) => {
      if (done) return;
      total += chunk.length;
      if (total > MAX_SCROLL_BODY_BYTES) {
        done = true;
        resolve({ ok: false, status: 413, error: "Payload Too Large" });
        return;
      }
      chunks.push(chunk);
    });
    req.on("end", () => {
      if (done) return;
      done = true;
      try {
        const text = Buffer.concat(chunks).toString("utf8");
        resolve({ ok: true, value: JSON.parse(text) });
      } catch {
        resolve({ ok: false, status: 400, error: "Invalid JSON body" });
      }
    });
    req.on("error", () => {
      if (done) return;
      done = true;
      resolve({ ok: false, status: 400, error: "Failed to read request body" });
    });
  });
}

async function handleTaskToggle(
  req: IncomingMessage,
  res: ServerResponse,
  store: WorkspaceStore,
  id: string,
  index: number,
): Promise<void> {
  const body = await readJsonBody(req);
  if (!body.ok) {
    sendJson(res, body.status, { error: body.error });
    return;
  }
  const { checked, revision } = (body.value ?? {}) as { checked?: unknown; revision?: unknown };
  if (typeof checked !== "boolean" || typeof revision !== "number") {
    sendJson(res, 400, { error: "Body must be { checked: boolean, revision: number }" });
    return;
  }
  try {
    sendJson(res, 200, { item: store.setTaskChecked({ id, index, checked, revision }) });
  } catch (error) {
    if (error instanceof TaskToggleError) {
      sendJson(res, error.status, { error: error.message });
    } else if (error instanceof WorkspacePathError) {
      sendJson(res, 404, { error: error.message });
    } else {
      sendJson(res, 500, { error: "Failed to toggle the task item" });
    }
  }
}

export function createWorkspaceHttpRoutes(
  getStore: () => WorkspaceStore,
  scrollBroker?: ScrollQueryBroker,
): HttpRouteSpec[] {
  const manifestRoute: HttpRouteSpec = {
    path: "/xrclaw/workspace",
    auth: "gateway",
    match: "exact",
    handler: (req, res) => {
      if (req.method !== "GET") {
        res.setHeader("Allow", "GET");
        sendJson(res, 405, { error: "Method Not Allowed" });
        return true;
      }

      const items = getStore().listManifestEntries();
      sendJson(res, 200, { items });
      return true;
    },
  };

  // The headset opens a website item for a link the user clicked in a note (#341); the agent's tool takes the same path.
  const openRoute: HttpRouteSpec = {
    path: "/xrclaw/workspace/items",
    auth: "gateway",
    match: "exact",
    handler: async (req, res) => {
      if (req.method !== "POST") {
        res.setHeader("Allow", "POST");
        sendJson(res, 405, { error: "Method Not Allowed" });
        return true;
      }

      const parsedBody = await readJsonBody(req);
      if (!parsedBody.ok) {
        sendJson(res, parsedBody.status, { error: parsedBody.error });
        return true;
      }

      const { title, source } = (parsedBody.value ?? {}) as { title?: unknown; source?: unknown };
      if (typeof title !== "string" || typeof source !== "string" || !isHttpsUrl(source)) {
        sendJson(res, 400, { error: "Expected {title, source} with an https:// source" });
        return true;
      }

      try {
        sendJson(res, 201, getStore().openItem({ title, kind: "web", source }));
      } catch (err) {
        sendJson(res, 400, { error: err instanceof Error ? err.message : String(err) });
      }
      return true;
    },
  };

  const itemsPrefix = "/xrclaw/workspace/items/";
  const itemRoute: HttpRouteSpec = {
    path: itemsPrefix,
    auth: "gateway",
    match: "prefix",
    handler: (req, res) => {
      const pathname = requestPathname(req);
      const taskMatch = /^([^/]+)\/tasks\/(\d+)$/.exec(pathname.slice(itemsPrefix.length));
      if (req.method === "POST" && taskMatch) {
        void handleTaskToggle(req, res, getStore(), decodeURIComponent(taskMatch[1]), Number(taskMatch[2]));
        return true;
      }

      if (req.method !== "DELETE") {
        res.setHeader("Allow", "DELETE, POST");
        sendJson(res, 405, { error: "Method Not Allowed" });
        return true;
      }

      const rawId = pathname.slice(itemsPrefix.length);
      let id: string;
      try {
        id = decodeURIComponent(rawId);
      } catch {
        sendJson(res, 400, { error: "Invalid item id encoding" });
        return true;
      }

      if (!id || id.includes("/")) {
        sendJson(res, 404, { error: "Workspace item not found" });
        return true;
      }

      const closed = getStore().closeItem(id);
      if (!closed) {
        sendJson(res, 404, { error: `Workspace item "${id}" not found` });
        return true;
      }

      res.statusCode = 204;
      res.end();
      return true;
    },
  };

  const filesPrefix = "/xrclaw/workspace/files/";
  const filesRoute: HttpRouteSpec = {
    path: filesPrefix,
    auth: "gateway",
    match: "prefix",
    handler: async (req, res) => {
      if (req.method !== "GET" && req.method !== "HEAD") {
        res.setHeader("Allow", "GET, HEAD");
        sendJson(res, 405, { error: "Method Not Allowed" });
        return true;
      }

      const pathname = requestPathname(req);
      const rawRelative = pathname.slice(filesPrefix.length);
      let relativePath: string;
      try {
        relativePath = decodeURIComponent(rawRelative);
      } catch {
        sendJson(res, 400, { error: "Invalid file path encoding" });
        return true;
      }

      if (!relativePath) {
        sendJson(res, 404, { error: "File not found" });
        return true;
      }

      let absolutePath: string;
      try {
        ({ absolutePath } = getStore().resolveFile(relativePath));
      } catch (err) {
        if (err instanceof WorkspacePathError) {
          const status = err.code === "FORBIDDEN" ? 403 : err.code === "NOT_FOUND" ? 404 : 400;
          sendJson(res, status, { error: err.message });
          return true;
        }
        throw err;
      }

      return serveFile(req, res, absolutePath);
    },
  };

  // The Remote Browser (headless Chrome) cannot send the gateway token, so the webKey in the path is the capability (#214).
  const webPrefix = "/xrclaw/workspace/web/";
  const webRoute: HttpRouteSpec = {
    path: webPrefix,
    auth: "plugin",
    match: "prefix",
    handler: async (req, res) => {
      if (req.method !== "GET" && req.method !== "HEAD") {
        res.setHeader("Allow", "GET, HEAD");
        sendJson(res, 405, { error: "Method Not Allowed" });
        return true;
      }

      const rest = requestPathname(req).slice(webPrefix.length);
      const slash = rest.indexOf("/");
      let webKey = "";
      let relativePath = "";
      try {
        webKey = slash === -1 ? rest : rest.slice(0, slash);
        relativePath = slash === -1 ? "" : decodeURIComponent(rest.slice(slash + 1));
      } catch {
        sendJson(res, 400, { error: "Invalid file path encoding" });
        return true;
      }
      if (!webKey || !relativePath) {
        sendJson(res, 404, { error: "File not found" });
        return true;
      }

      let absolutePath: string;
      try {
        ({ absolutePath } = getStore().resolveWebFile(webKey, relativePath));
      } catch (err) {
        if (err instanceof WorkspacePathError) {
          const status = err.code === "FORBIDDEN" ? 403 : err.code === "NOT_FOUND" ? 404 : 400;
          sendJson(res, status, { error: err.message });
          return true;
        }
        throw err;
      }
      return serveFile(req, res, absolutePath);
    },
  };

  const scrollPrefix = "/xrclaw/workspace/scroll/";
  const scrollRoute: HttpRouteSpec = {
    path: scrollPrefix,
    auth: "gateway",
    match: "prefix",
    handler: async (req, res) => {
      if (req.method !== "POST") {
        res.setHeader("Allow", "POST");
        sendJson(res, 405, { error: "Method Not Allowed" });
        return true;
      }

      const rawId = requestPathname(req).slice(scrollPrefix.length);
      let toolCallId: string;
      try {
        toolCallId = decodeURIComponent(rawId);
      } catch {
        sendJson(res, 400, { error: "Invalid toolCallId encoding" });
        return true;
      }
      if (!toolCallId || toolCallId.includes("/")) {
        sendJson(res, 404, { error: "Scroll query not found" });
        return true;
      }

      const parsedBody = await readJsonBody(req);
      if (!parsedBody.ok) {
        sendJson(res, parsedBody.status, { error: parsedBody.error });
        return true;
      }

      const state = parseWorkspaceScrollState(parsedBody.value);
      if (!state) {
        sendJson(res, 400, { error: "Invalid scroll state payload" });
        return true;
      }

      if (!scrollBroker || !scrollBroker.deliver(toolCallId, state)) {
        sendJson(res, 404, { error: "No pending scroll query for this toolCallId" });
        return true;
      }

      res.statusCode = 204;
      res.end();
      return true;
    },
  };

  return [manifestRoute, openRoute, itemRoute, filesRoute, webRoute, scrollRoute];
}

const LOOK_PREFIX = "/xrclaw/look/";

class BodyTooLargeError extends Error {}

function readBody(req: IncomingMessage, maxBytes: number): Promise<Buffer> {
  return new Promise((resolve, reject) => {
    const chunks: Buffer[] = [];
    let size = 0;
    let tooLarge = false;
    req.on("data", (chunk: Buffer) => {
      size += chunk.length;
      if (!tooLarge && size > maxBytes) {
        tooLarge = true;
        chunks.length = 0;
      }
      if (!tooLarge) {
        chunks.push(chunk);
      }
    });
    req.on("end", () => (tooLarge ? reject(new BodyTooLargeError()) : resolve(Buffer.concat(chunks))));
    req.on("error", reject);
  });
}

// The headset posts a look here under the tool call's id (ADR 0025): a JPEG, or {"state":"off"}.
export function createLookHttpRoutes(looks: LookBroker): HttpRouteSpec[] {
  return [
    {
      path: LOOK_PREFIX,
      auth: "gateway",
      match: "prefix",
      handler: async (req, res) => {
        if (req.method !== "POST") {
          res.setHeader("Allow", "POST");
          sendJson(res, 405, { error: "Method Not Allowed" });
          return true;
        }

        const rawId = requestPathname(req).slice(LOOK_PREFIX.length);
        let toolCallId: string;
        try {
          toolCallId = decodeURIComponent(rawId);
        } catch {
          sendJson(res, 400, { error: "Invalid tool call id encoding" });
          return true;
        }
        if (!toolCallId) {
          sendJson(res, 400, { error: "Tool call id required" });
          return true;
        }

        let body: Buffer;
        try {
          body = await readBody(req, LOOK_MAX_BYTES);
        } catch (err) {
          if (err instanceof BodyTooLargeError) {
            sendJson(res, 413, { error: `Look larger than ${LOOK_MAX_BYTES} bytes` });
            return true;
          }
          throw err;
        }
        const contentType = (req.headers["content-type"] ?? "").toLowerCase();
        if (contentType.includes("json")) {
          let state: unknown;
          try {
            ({ state } = JSON.parse(body.toString("utf8") || "{}") as { state?: unknown });
          } catch {
            sendJson(res, 400, { error: "Invalid JSON body" });
            return true;
          }
          if (state !== "off") {
            sendJson(res, 400, { error: 'state must be "off"' });
            return true;
          }
          looks.post(toolCallId, "off");
          sendJson(res, 200, { ok: true, toolCallId, state });
          return true;
        }

        if (!contentType.includes("image/jpeg")) {
          sendJson(res, 415, { error: "Send a JPEG as image/jpeg, or JSON {state: \"off\"}" });
          return true;
        }
        if (body.length === 0) {
          sendJson(res, 400, { error: "Empty look" });
          return true;
        }
        looks.post(toolCallId, body);
        sendJson(res, 200, { ok: true, toolCallId, bytes: body.length });
        return true;
      },
    },
  ];
}
