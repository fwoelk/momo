import type { IncomingMessage, ServerResponse } from "node:http";
import path from "node:path";
import { createLookHttpRoutes, createWorkspaceHttpRoutes } from "./http.js";
import { ScrollQueryBroker } from "./scroll-broker.js";
import { MANIFEST_FILENAME, WorkspaceStore } from "./workspace.js";
import {
  createCloseWorkspaceItemTool,
  createGetWorkspaceItemScrollTool,
  createListWorkspaceItemsTool,
  createLookTool,
  createOpenWorkspaceItemTool,
  createGestureTool,
  createReportEmotionTool,
  createReportLessonTool,
  createReportUserTool,
  createScrollWorkspaceItemTool,
  createUpdateWorkspaceItemTool,
  LookBroker,
  type ToolLike,
} from "./tools.js";

export type { ToolLike, ToolResultLike } from "./tools.js";

export interface PluginToolContextLike {
  workspaceDir?: string;
  agentId?: string;
  config?: unknown;
  sessionKey?: string;
}

export interface RegisteredHttpRoute {
  path: string;
  auth: "gateway" | "plugin";
  match?: "exact" | "prefix";
  handler: (req: IncomingMessage, res: ServerResponse) => Promise<boolean> | boolean;
}

export interface PluginApiLike {
  config?: unknown;
  registerTool: (
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    toolOrFactory: ToolLike<any, any, any> | ((ctx: PluginToolContextLike) => ToolLike<any, any, any>),
    opts?: { name?: string },
  ) => void;
  registerHttpRoute: (route: RegisteredHttpRoute) => void;
}

function resolveConfiguredWorkspaceDir(config: unknown): string | undefined {
  const cfg = config as
    | { agents?: { entries?: { xrclaw?: { workspace?: string } }; defaults?: { workspace?: string } } }
    | undefined;
  const fromConfig = cfg?.agents?.entries?.xrclaw?.workspace ?? cfg?.agents?.defaults?.workspace;
  if (fromConfig && fromConfig.trim().length > 0) {
    return fromConfig;
  }
  const fromEnv = process.env.XRCLAW_WORKSPACE_DIR;
  if (fromEnv && fromEnv.trim().length > 0) {
    return fromEnv;
  }
  return undefined;
}

export function resolveWorkspaceDir(config: unknown, contextWorkspaceDir?: string): string {
  if (contextWorkspaceDir && contextWorkspaceDir.trim().length > 0) {
    return contextWorkspaceDir;
  }
  const configured = resolveConfiguredWorkspaceDir(config);
  if (configured) {
    return configured;
  }
  throw new Error("Could not resolve xrclaw workspace directory from tool context or gateway config.");
}

export function resolveManifestDir(config: unknown, fallbackWorkspaceDir?: string): string {
  const configured = resolveConfiguredWorkspaceDir(config);
  if (configured) {
    return configured;
  }
  if (fallbackWorkspaceDir && fallbackWorkspaceDir.trim().length > 0) {
    return fallbackWorkspaceDir;
  }
  throw new Error("Could not resolve xrclaw manifest directory from gateway config or tool context.");
}

export interface RegisterXrClawPluginOptions {
  scrollQueryTimeoutMs?: number;
}

export function registerXrClawPlugin(api: PluginApiLike, options?: RegisterXrClawPluginOptions): void {
  const scrollBroker = new ScrollQueryBroker(options?.scrollQueryTimeoutMs);
  const storeFor = (ctx?: PluginToolContextLike): WorkspaceStore => {
    const cfg = ctx?.config ?? api.config;
    const workspaceDir = resolveWorkspaceDir(cfg, ctx?.workspaceDir);
    const manifestDir = resolveManifestDir(cfg, workspaceDir);
    return new WorkspaceStore(workspaceDir, path.join(manifestDir, MANIFEST_FILENAME));
  };

  api.registerTool(() => createReportUserTool(), { name: "report_user" });
  api.registerTool(() => createReportEmotionTool(), { name: "report_emotion" });
  api.registerTool(() => createGestureTool(), { name: "gesture" });
  api.registerTool(() => createReportLessonTool(), { name: "report_lesson" });
  api.registerTool((ctx) => createOpenWorkspaceItemTool(() => storeFor(ctx)), { name: "open_workspace_item" });
  api.registerTool((ctx) => createUpdateWorkspaceItemTool(() => storeFor(ctx)), { name: "update_workspace_item" });
  api.registerTool((ctx) => createCloseWorkspaceItemTool(() => storeFor(ctx)), { name: "close_workspace_item" });
  api.registerTool((ctx) => createListWorkspaceItemsTool(() => storeFor(ctx)), { name: "list_workspace_items" });
  api.registerTool((ctx) => createScrollWorkspaceItemTool(() => storeFor(ctx)), { name: "scroll_workspace_item" });
  api.registerTool((ctx) => createGetWorkspaceItemScrollTool(() => storeFor(ctx), scrollBroker), {
    name: "get_workspace_item_scroll",
  });

  // The look tool waits for the headset to post a picture to its route under the tool call's id (ADR 0025).
  const looks = new LookBroker();
  api.registerTool(() => createLookTool(looks), { name: "look" });

  for (const route of createWorkspaceHttpRoutes(() => storeFor(), scrollBroker)) {
    api.registerHttpRoute(route);
  }
  for (const route of createLookHttpRoutes(looks)) {
    api.registerHttpRoute(route);
  }
}
