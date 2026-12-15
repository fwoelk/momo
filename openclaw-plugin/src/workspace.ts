import { randomBytes } from "node:crypto";
import fs from "node:fs";
import path from "node:path";
import { findTaskItems } from "./tasks.js";

export const ALL_WORKSPACE_KINDS = [
  "markdown",
  "code",
  "text",
  "image",
  "video",
  "audio",
  "web",
  "model3d",
] as const;

export type WorkspaceItemKind = (typeof ALL_WORKSPACE_KINDS)[number];

export const SUPPORTED_WORKSPACE_KINDS = ["markdown", "code", "text", "web"] as const;

export type SupportedWorkspaceItemKind = (typeof SUPPORTED_WORKSPACE_KINDS)[number];

export interface WorkspaceItemRecord {
  id: string;
  title: string;
  kind: WorkspaceItemKind;
  source: string;
  revision: number;
}

export interface WorkspaceManifest {
  items: WorkspaceItemRecord[];
}

/**
 * A manifest entry as the headset reads it. A website item backed by a workspace file also carries its `webKey`, the
 * unguessable path segment under which `/xrclaw/workspace/web/` serves that file's folder to the Remote Browser (#214), and
 * its `webVersion`, the newest modification time (ms) of the files in that folder: the headset reloads the page when it changes.
 */
export interface WorkspaceManifestEntry extends WorkspaceItemRecord {
  webKey?: string;
  webVersion?: string;
}

interface StoredWorkspaceItem extends WorkspaceItemRecord {
  workspaceDir?: string;
  webKey?: string;
}

interface StoredWorkspaceManifest {
  items: StoredWorkspaceItem[];
}

function toPublicRecord(item: StoredWorkspaceItem): WorkspaceItemRecord {
  return {
    id: item.id,
    title: item.title,
    kind: item.kind,
    source: item.source,
    revision: item.revision,
  };
}

function newWebKey(): string {
  return randomBytes(16).toString("hex");
}

export const MANIFEST_FILENAME = ".xrclaw-workspace.json";

export function isHttpsUrl(value: string): boolean {
  return /^https:\/\//i.test(value);
}

export function isSupportedKind(kind: string): kind is SupportedWorkspaceItemKind {
  return (SUPPORTED_WORKSPACE_KINDS as readonly string[]).includes(kind);
}

export function slugifyTitle(title: string): string {
  const normalized = title
    .normalize("NFKD")
    .replace(/[\u0300-\u036f]/g, "")
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-+|-+$/g, "")
    .slice(0, 64)
    .replace(/-+$/g, "");
  return normalized.length > 0 ? normalized : "item";
}

/** A refused task toggle (#342): `status` is the HTTP status the route answers with. */
export class TaskToggleError extends Error {
  constructor(
    readonly status: 400 | 404 | 409,
    message: string,
  ) {
    super(message);
    this.name = "TaskToggleError";
  }
}

export class WorkspacePathError extends Error {
  readonly code: "FORBIDDEN" | "NOT_FOUND" | "INVALID";

  constructor(code: "FORBIDDEN" | "NOT_FOUND" | "INVALID", message: string) {
    super(message);
    this.name = "WorkspacePathError";
    this.code = code;
  }
}

/**
 * Resolves a workspace-relative path to an existing regular file strictly inside `workspaceDir`.
 * Rejects traversal (`..`), absolute paths, null bytes, and symlinks escaping `workspaceDir`.
 */
export function resolveWorkspaceFile(
  workspaceDir: string,
  relativePath: string,
): { absolutePath: string; normalizedRelativePath: string } {
  if (!relativePath || relativePath.trim().length === 0) {
    throw new WorkspacePathError("INVALID", "Source path must not be empty.");
  }
  if (relativePath.includes("\0")) {
    throw new WorkspacePathError("FORBIDDEN", "Source path contains invalid null byte.");
  }
  if (path.isAbsolute(relativePath) || relativePath.startsWith("/") || relativePath.startsWith("\\")) {
    throw new WorkspacePathError(
      "FORBIDDEN",
      `Source path "${relativePath}" must be relative to the workspace directory.`,
    );
  }

  const rootReal = fs.realpathSync(workspaceDir);
  const candidate = path.resolve(rootReal, relativePath);
  const relFromRoot = path.relative(rootReal, candidate);

  if (!relFromRoot || relFromRoot === "." || relFromRoot.startsWith("..") || path.isAbsolute(relFromRoot)) {
    throw new WorkspacePathError(
      "FORBIDDEN",
      `Source path "${relativePath}" resolves outside the agent workspace.`,
    );
  }

  if (!fs.existsSync(candidate)) {
    throw new WorkspacePathError(
      "NOT_FOUND",
      `Workspace file "${relativePath}" does not exist.`,
    );
  }

  const realTarget = fs.realpathSync(candidate);
  const realRel = path.relative(rootReal, realTarget);
  if (!realRel || realRel === "." || realRel.startsWith("..") || path.isAbsolute(realRel)) {
    throw new WorkspacePathError(
      "FORBIDDEN",
      `Source path "${relativePath}" escapes the agent workspace via symlink.`,
    );
  }

  const stat = fs.statSync(realTarget);
  if (!stat.isFile()) {
    throw new WorkspacePathError(
      "INVALID",
      `Workspace path "${relativePath}" is not a regular file.`,
    );
  }

  const normalizedRelativePath = relFromRoot.split(path.sep).join("/");
  return { absolutePath: realTarget, normalizedRelativePath };
}

export function validateSource(workspaceDir: string, rawSource: string): string {
  const source = rawSource.trim();
  if (!source) {
    throw new Error("Source must not be empty.");
  }

  if (/^[a-zA-Z][a-zA-Z0-9+.-]*:\/\//.test(source)) {
    let parsed: URL;
    try {
      parsed = new URL(source);
    } catch {
      throw new Error(`Invalid URL source "${source}".`);
    }
    if (parsed.protocol !== "https:" || !parsed.hostname) {
      throw new Error(`Only https:// URLs or workspace-relative file paths are supported (got "${source}").`);
    }
    return source;
  }

  const { normalizedRelativePath } = resolveWorkspaceFile(workspaceDir, source);
  return normalizedRelativePath;
}

export class WorkspaceStore {
  readonly workspaceDir: string;
  readonly manifestPath: string;

  constructor(workspaceDir: string, manifestPath?: string) {
    this.workspaceDir = workspaceDir;
    this.manifestPath = manifestPath ?? path.join(workspaceDir, MANIFEST_FILENAME);
  }

  private readRawManifest(): StoredWorkspaceManifest {
    if (!fs.existsSync(this.manifestPath)) {
      return { items: [] };
    }
    try {
      const parsed = JSON.parse(fs.readFileSync(this.manifestPath, "utf8")) as Partial<StoredWorkspaceManifest>;
      if (!parsed || !Array.isArray(parsed.items)) {
        return { items: [] };
      }
      return { items: parsed.items.map((item) => ({ ...item })) };
    } catch {
      return { items: [] };
    }
  }

  private writeManifest(manifest: StoredWorkspaceManifest): void {
    fs.mkdirSync(path.dirname(this.manifestPath), { recursive: true });
    const tmpPath = `${this.manifestPath}.tmp.${process.pid}.${Math.random().toString(36).slice(2)}`;
    fs.writeFileSync(tmpPath, JSON.stringify(manifest, null, 2) + "\n", "utf8");
    fs.renameSync(tmpPath, this.manifestPath);
  }

  private pruneMissingLocalFiles(manifest: StoredWorkspaceManifest): { manifest: StoredWorkspaceManifest; changed: boolean } {
    const kept: StoredWorkspaceItem[] = [];
    let changed = false;

    for (const item of manifest.items) {
      if (isHttpsUrl(item.source)) {
        kept.push(item);
        continue;
      }
      try {
        resolveWorkspaceFile(item.workspaceDir ?? this.workspaceDir, item.source);
        kept.push(item);
      } catch {
        changed = true;
      }
    }

    return { manifest: { items: kept }, changed };
  }

  private listStoredItems(): StoredWorkspaceItem[] {
    const raw = this.readRawManifest();
    const { manifest, changed } = this.pruneMissingLocalFiles(raw);
    if (changed) {
      this.writeManifest(manifest);
    }
    return manifest.items;
  }

  listItems(): WorkspaceItemRecord[] {
    return this.listStoredItems().map(toPublicRecord);
  }

  /** The manifest served to the headset: the public records plus the `webKey` of website items backed by a workspace file. */
  listManifestEntries(): WorkspaceManifestEntry[] {
    return this.listStoredItems().map((item) =>
      item.webKey ? { ...toPublicRecord(item), webKey: item.webKey, webVersion: this.webVersionOf(item) } : toPublicRecord(item),
    );
  }

  /** The newest modification time (ms) of the files in the folder of a website's `.html` file; "0" when the folder cannot be read. */
  private webVersionOf(item: StoredWorkspaceItem): string {
    try {
      const { absolutePath } = resolveWorkspaceFile(item.workspaceDir ?? this.workspaceDir, item.source);
      const folder = path.dirname(absolutePath);
      let newest = 0;
      for (const entry of fs.readdirSync(folder, { withFileTypes: true })) {
        if (entry.isFile()) {
          newest = Math.max(newest, Math.floor(fs.statSync(path.join(folder, entry.name)).mtimeMs));
        }
      }
      return String(newest);
    } catch {
      return "0";
    }
  }

  /**
   * Resolves a file of a website item's folder by its `webKey`. The Remote Browser cannot send the gateway token, so the key is the
   * capability: it reaches the folder of the item's `.html` file, not the rest of the workspace.
   */
  resolveWebFile(webKey: string, relativePath: string): { absolutePath: string } {
    const item = this.listStoredItems().find((candidate) => candidate.webKey !== undefined && candidate.webKey === webKey);
    if (!item || isHttpsUrl(item.source)) {
      throw new WorkspacePathError("NOT_FOUND", "Website not found.");
    }
    const folder = path.posix.dirname(item.source);
    const candidate = path.posix.normalize(path.posix.join(folder, relativePath.replace(/\\/g, "/")));
    if (folder !== "." && !candidate.startsWith(`${folder}/`)) {
      throw new WorkspacePathError("NOT_FOUND", `File "${relativePath}" is outside the website's folder.`);
    }
    const { absolutePath } = resolveWorkspaceFile(item.workspaceDir ?? this.workspaceDir, candidate);
    return { absolutePath };
  }

  resolveFile(relativePath: string): { absolutePath: string; normalizedRelativePath: string } {
    const normalizedCandidate = relativePath.replace(/\\/g, "/").replace(/^\.\//, "");
    const matchingItem = this.listStoredItems().find(
      (item) => !isHttpsUrl(item.source) && item.workspaceDir && item.source === normalizedCandidate,
    );
    if (matchingItem?.workspaceDir) {
      return resolveWorkspaceFile(matchingItem.workspaceDir, relativePath);
    }
    return resolveWorkspaceFile(this.workspaceDir, relativePath);
  }

  openItem(params: { title: string; kind: string; source: string }): WorkspaceItemRecord {
    const title = params.title.trim();
    if (!title) {
      throw new Error("Title must not be empty.");
    }

    if (!isSupportedKind(params.kind)) {
      throw new Error(
        `Unsupported workspace item kind "${params.kind}". Currently supported kinds in XR Claw are: ${SUPPORTED_WORKSPACE_KINDS.join(", ")}.`,
      );
    }

    const normalizedSource = validateSource(this.workspaceDir, params.source);
    if (params.kind === "web" && !isHttpsUrl(normalizedSource) && !/\.html$/i.test(normalizedSource)) {
      throw new Error(`A website is an https:// URL or a workspace .html file (got "${params.source}").`);
    }

    const existing = this.listStoredItems();
    const usedIds = new Set(existing.map((item) => item.id));
    const baseSlug = slugifyTitle(title);
    let id = baseSlug;
    let suffix = 2;
    while (usedIds.has(id)) {
      id = `${baseSlug}-${suffix}`;
      suffix += 1;
    }

    const record: StoredWorkspaceItem = {
      id,
      title,
      kind: params.kind,
      source: normalizedSource,
      revision: 1,
    };
    if (!isHttpsUrl(normalizedSource) && path.resolve(this.workspaceDir) !== path.resolve(path.dirname(this.manifestPath))) {
      record.workspaceDir = this.workspaceDir;
    }
    if (params.kind === "web" && !isHttpsUrl(normalizedSource)) {
      record.webKey = newWebKey();
    }

    this.writeManifest({ items: [...existing, record] });
    return toPublicRecord(record);
  }

  updateItem(params: { id: string; title?: string; source?: string }): WorkspaceItemRecord {
    const items = this.listStoredItems();
    const index = items.findIndex((item) => item.id === params.id);
    if (index === -1) {
      throw new Error(`Workspace item "${params.id}" not found.`);
    }

    const current = items[index];
    let nextTitle = current.title;
    if (params.title !== undefined) {
      const trimmed = params.title.trim();
      if (!trimmed) {
        throw new Error("Title must not be empty.");
      }
      nextTitle = trimmed;
    }

    let nextSource = current.source;
    let nextWorkspaceDir = current.workspaceDir;
    if (params.source !== undefined) {
      nextSource = validateSource(this.workspaceDir, params.source);
      nextWorkspaceDir =
        !isHttpsUrl(nextSource) && path.resolve(this.workspaceDir) !== path.resolve(path.dirname(this.manifestPath))
          ? this.workspaceDir
          : undefined;
    } else if (!isHttpsUrl(current.source)) {
      resolveWorkspaceFile(current.workspaceDir ?? this.workspaceDir, current.source);
    }

    const updated: StoredWorkspaceItem = {
      ...current,
      title: nextTitle,
      source: nextSource,
      revision: current.revision + 1,
    };
    if (nextWorkspaceDir) {
      updated.workspaceDir = nextWorkspaceDir;
    } else {
      delete updated.workspaceDir;
    }
    if (updated.kind === "web" && !isHttpsUrl(updated.source) && !updated.webKey) {
      updated.webKey = newWebKey();
    }

    const nextItems = [...items];
    nextItems[index] = updated;
    this.writeManifest({ items: nextItems });
    return toPublicRecord(updated);
  }

  /**
   * Ticks or unticks one task item of a markdown note on the user's behalf (#342): rewrites only the character between the
   * brackets, through a temporary file, and bumps the revision. `revision` is the one the client rendered.
   */
  setTaskChecked(params: { id: string; index: number; checked: boolean; revision: number }): WorkspaceItemRecord {
    const items = this.listStoredItems();
    const position = items.findIndex((item) => item.id === params.id);
    if (position === -1) {
      throw new TaskToggleError(404, `Workspace item "${params.id}" not found.`);
    }
    const current = items[position];
    if (current.kind !== "markdown" || isHttpsUrl(current.source)) {
      throw new TaskToggleError(400, `Workspace item "${params.id}" is not a markdown note in a workspace file.`);
    }
    if (current.revision !== params.revision) {
      throw new TaskToggleError(409, `Workspace item "${params.id}" changed (revision ${current.revision}, not ${params.revision}).`);
    }
    const { absolutePath } = resolveWorkspaceFile(current.workspaceDir ?? this.workspaceDir, current.source);
    const text = fs.readFileSync(absolutePath, "utf8");
    const task = findTaskItems(text)[params.index];
    if (!task) {
      throw new TaskToggleError(404, `Workspace item "${params.id}" has no task item ${params.index}.`);
    }
    const next = text.slice(0, task.boxOffset) + (params.checked ? "x" : " ") + text.slice(task.boxOffset + 1);
    const tmpPath = `${absolutePath}.tmp.${process.pid}.${Math.random().toString(36).slice(2)}`;
    try {
      fs.writeFileSync(tmpPath, next, "utf8");
      fs.chmodSync(tmpPath, fs.statSync(absolutePath).mode & 0o777);
      fs.renameSync(tmpPath, absolutePath);
    } finally {
      fs.rmSync(tmpPath, { force: true });
    }

    const updated: StoredWorkspaceItem = { ...current, revision: current.revision + 1 };
    const nextItems = [...items];
    nextItems[position] = updated;
    this.writeManifest({ items: nextItems });
    return toPublicRecord(updated);
  }

  closeItem(id: string): { id: string } | null {
    const raw = this.readRawManifest();
    const index = raw.items.findIndex((item) => item.id === id);
    if (index === -1) {
      return null;
    }
    const nextItems = raw.items.filter((item) => item.id !== id);
    this.writeManifest({ items: nextItems });
    return { id };
  }
}
