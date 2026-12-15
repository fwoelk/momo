import { Type } from "typebox";
import { type ScrollQueryBroker, type WorkspaceScrollState } from "./scroll-broker.js";
import {
  ALL_WORKSPACE_KINDS,
  SUPPORTED_WORKSPACE_KINDS,
  WorkspaceStore,
  type WorkspaceItemRecord,
} from "./workspace.js";

export type TextContent = { type: "text"; text: string };
export type ImageContent = { type: "image"; data: string; mimeType: string };
export type ToolContent = TextContent | ImageContent;

export interface ToolResultLike<TDetails = unknown, TContent = TextContent> {
  content: TContent[];
  details?: TDetails;
}

export interface ToolLike<TParams = Record<string, unknown>, TDetails = unknown, TContent = TextContent> {
  name: string;
  label: string;
  description: string;
  parameters: unknown;
  catalogMode: "direct-only";
  execute: (toolCallId: string, params: TParams) => Promise<ToolResultLike<TDetails, TContent>>;
}

export function makeTextResult<TDetails>(text: string, details: TDetails): ToolResultLike<TDetails> {
  return {
    content: [{ type: "text", text }],
    details,
  };
}

const reportUserDescription =
  "Tell XR Claw who is speaking, at the end of an introduction: their name, and whether they agreed that you " +
  "remember their voice. See AGENTS.md, Introductions.";

const reportUserParameters = Type.Object({
  name: Type.String({ minLength: 1, description: "The person's name, as they said it." }),
  consent: Type.Boolean({ description: "Whether they agreed that you remember their voice." }),
});

export function createReportUserTool(): ToolLike<{ name: string; consent: boolean }> {
  return {
    name: "report_user",
    label: "Report user",
    description: reportUserDescription,
    parameters: reportUserParameters,
    catalogMode: "direct-only",
    execute: async (_toolCallId, params) =>
      makeTextResult(`XR Claw knows: ${params.name}, consent ${params.consent ? "yes" : "no"}.`, {
        name: params.name,
        consent: params.consent,
      }),
  };
}

export const REPORT_EMOTION_CATEGORIES = [
  "joy",
  "trust",
  "fear",
  "surprise",
  "sadness",
  "disgust",
  "anger",
  "anticipation",
  "neutral",
] as const;

const reportEmotionDescription =
  "Tell XR Claw how you feel, before you write the spoken reply, whenever your emotion shifts or you respond to the " +
  "user's emotion, so that your face, posture and voice change together. See AGENTS.md, Emotions.";

const reportEmotionParameters = Type.Object({
  category: Type.Union(
    REPORT_EMOTION_CATEGORIES.map((category) => Type.Literal(category)),
    { description: `The emotion (${REPORT_EMOTION_CATEGORIES.join(", ")}).` },
  ),
  intensity: Type.Number({ minimum: 0, maximum: 1, description: "How strongly you feel it, from 0 to 1." }),
});

export function createReportEmotionTool(): ToolLike<{ category: string; intensity: number }> {
  return {
    name: "report_emotion",
    label: "Report emotion",
    description: reportEmotionDescription,
    parameters: reportEmotionParameters,
    catalogMode: "direct-only",
    execute: async (_toolCallId, params) =>
      makeTextResult(`XR Claw shows: ${params.category}, intensity ${params.intensity}.`, {
        category: params.category,
        intensity: params.intensity,
      }),
  };
}

export const GESTURE_NAMES = ["nod", "shake", "doubt"] as const;

const gestureParameters = Type.Object({
  name: Type.Union(
    GESTURE_NAMES.map((name) => Type.Literal(name)),
    { description: `The head gesture (${GESTURE_NAMES.join(", ")}).` },
  ),
});

export function createGestureTool(): ToolLike<{ name: string }> {
  return {
    name: "gesture",
    label: "Gesture",
    description:
      "Make a one-off head movement in XR Claw. Call it before the spoken reply whenever your answer is a plain yes or agreement (nod), " +
      "a plain no or disagreement (shake), or you cannot know or are unsure, such as a question about the future, a guess, or an answer like \"maybe\" or \"I'm not sure\" (doubt, a tilt). Not for explanations, lists or greetings; " +
      "at most one per reply. See AGENTS.md, Emotions.",
    parameters: gestureParameters,
    catalogMode: "direct-only",
    execute: async (_toolCallId, params) =>
      makeTextResult(`XR Claw shows: ${params.name}.`, { name: params.name }),
  };
}

export const LESSON_LANGUAGES = ["English", "French", "German", "Chinese", "Japanese"] as const;
export const LESSON_LEVELS = ["A1", "A2", "B1", "B2", "C1", "C2"] as const;

const reportLessonParameters = Type.Union(
  [
    Type.Object({
      state: Type.Literal("start"),
      language: Type.Union(
        LESSON_LANGUAGES.map((language) => Type.Literal(language)),
        { description: `The lesson's language (${LESSON_LANGUAGES.join(", ")}).` },
      ),
      level: Type.Union(
        LESSON_LEVELS.map((level) => Type.Literal(level)),
        { description: `The user's CEFR level (${LESSON_LEVELS.join(", ")}).` },
      ),
    }),
    Type.Object({ state: Type.Literal("end") }),
  ],
  { description: 'A lesson starts ({state: "start", language, level}) or ends ({state: "end"}).' },
);

export function createReportLessonTool(): ToolLike<
  { state: "start"; language: string; level: string } | { state: "end" }
> {
  return {
    name: "report_lesson",
    label: "Report lesson",
    description:
      "Tell XR Claw that a language lesson starts (with the lesson's language and the user's CEFR level) or ends, " +
      "when you start or end it, before the spoken reply. See the lesson skill and AGENTS.md, Lessons.",
    parameters: reportLessonParameters,
    catalogMode: "direct-only",
    execute: async (_toolCallId, params) =>
      makeTextResult(
        params.state === "start"
          ? `XR Claw knows: lesson starts, ${params.language}, level ${params.level}.`
          : "XR Claw knows: lesson ends.",
        { ...params },
      ),
  };
}

const workspaceKindSchema = Type.Union(
  ALL_WORKSPACE_KINDS.map((kind) => Type.Literal(kind)),
  {
    description: `Content kind (${ALL_WORKSPACE_KINDS.join(", ")}). Currently rendered in XR Claw: ${SUPPORTED_WORKSPACE_KINDS.join(", ")}.`,
  },
);

const openWorkspaceItemParameters = Type.Object({
  title: Type.String({ minLength: 1, description: "Short readable title shown on the workspace item." }),
  kind: workspaceKindSchema,
  source: Type.String({
    minLength: 1,
    description: "Workspace-relative file path (inside your workspace directory) or an https:// URL.",
  }),
});

export const SCROLL_DIRECTIONS = ["up", "down", "top", "bottom"] as const;
export type ScrollDirection = (typeof SCROLL_DIRECTIONS)[number];
export const SCROLLABLE_WORKSPACE_KINDS = ["markdown", "code", "text", "web"] as const;
export const DEFAULT_SCROLL_PAGES = 0.8;

const scrollWorkspaceItemParameters = Type.Object({
  id: Type.String({ minLength: 1, description: "ID of the open workspace item to scroll." }),
  direction: Type.Union(
    SCROLL_DIRECTIONS.map((direction) => Type.Literal(direction)),
    { description: `Scroll direction (${SCROLL_DIRECTIONS.join(", ")}).` },
  ),
  pages: Type.Optional(
    Type.Number({
      exclusiveMinimum: 0,
      description:
        "Fraction of the visible viewport height to scroll for up/down (default 0.8, e.g. 0.3 for a little, 2 for two pages). Ignored for top/bottom.",
    }),
  ),
});

const updateWorkspaceItemParameters = Type.Object({
  id: Type.String({ minLength: 1, description: "ID of the existing workspace item to update." }),
  title: Type.Optional(Type.String({ minLength: 1, description: "Optional new title for the item." })),
  source: Type.Optional(
    Type.String({
      minLength: 1,
      description: "Optional new workspace-relative file path or https:// URL. Omit for in-place edits of the same file.",
    }),
  ),
});

const closeWorkspaceItemParameters = Type.Object({
  id: Type.String({ minLength: 1, description: "ID of the workspace item to close." }),
});

const listWorkspaceItemsParameters = Type.Object({});

export function createOpenWorkspaceItemTool(getStore: () => WorkspaceStore): ToolLike<
  { title: string; kind: string; source: string },
  WorkspaceItemRecord
> {
  return {
    name: "open_workspace_item",
    label: "Open workspace item",
    description:
      "Open a file or https:// URL as a new item in the user's shared XR workspace (on the headset, multiple website items can stay open alongside each other). Write the backing file to your workspace first.",
    parameters: openWorkspaceItemParameters,
    catalogMode: "direct-only",
    execute: async (_toolCallId, params) => {
      const record = getStore().openItem(params);
      return makeTextResult(JSON.stringify(record), record);
    },
  };
}

export function createUpdateWorkspaceItemTool(getStore: () => WorkspaceStore): ToolLike<
  { id: string; title?: string; source?: string },
  WorkspaceItemRecord
> {
  return {
    name: "update_workspace_item",
    label: "Update workspace item",
    description:
      "Refresh an open workspace item after editing its backing file in place, navigate an existing website item to a new URL, or change its title or source.",
    parameters: updateWorkspaceItemParameters,
    catalogMode: "direct-only",
    execute: async (_toolCallId, params) => {
      const record = getStore().updateItem(params);
      return makeTextResult(JSON.stringify(record), record);
    },
  };
}

export function createCloseWorkspaceItemTool(getStore: () => WorkspaceStore): ToolLike<
  { id: string },
  { id: string }
> {
  return {
    name: "close_workspace_item",
    label: "Close workspace item",
    description: "Close and remove an item from the shared XR workspace.",
    parameters: closeWorkspaceItemParameters,
    catalogMode: "direct-only",
    execute: async (_toolCallId, params) => {
      const closed = getStore().closeItem(params.id);
      if (!closed) {
        throw new Error(`Workspace item "${params.id}" not found.`);
      }
      return makeTextResult(JSON.stringify(closed), closed);
    },
  };
}

export function createListWorkspaceItemsTool(getStore: () => WorkspaceStore): ToolLike<
  Record<string, never>,
  { items: WorkspaceItemRecord[] }
> {
  return {
    name: "list_workspace_items",
    label: "List workspace items",
    description:
      "List all open items in the shared XR workspace, including each item's id, title, kind, backing source path or URL, and revision.",
    parameters: listWorkspaceItemsParameters,
    catalogMode: "direct-only",
    execute: async () => {
      const items = getStore().listItems();
      const summary =
        items.length === 0
          ? "The shared workspace is empty."
          : items
              .map((item) => `- ${item.id}: "${item.title}" (${item.kind}, source: ${item.source}, rev ${item.revision})`)
              .join("\n");
      return makeTextResult(summary, { items });
    },
  };
}

export interface ScrollWorkspaceItemDetails {
  id: string;
  direction: ScrollDirection;
  pages?: number;
}

function requireScrollableItem(getStore: () => WorkspaceStore, id: string): WorkspaceItemRecord {
  const item = getStore()
    .listItems()
    .find((entry) => entry.id === id);
  if (!item) {
    throw new Error(`Workspace item "${id}" not found.`);
  }
  if (!(SCROLLABLE_WORKSPACE_KINDS as readonly string[]).includes(item.kind)) {
    throw new Error(`Workspace item "${id}" (${item.kind}) is not scrollable.`);
  }
  return item;
}

export function createScrollWorkspaceItemTool(getStore: () => WorkspaceStore): ToolLike<
  { id: string; direction: string; pages?: number },
  ScrollWorkspaceItemDetails
> {
  return {
    name: "scroll_workspace_item",
    label: "Scroll workspace item",
    description:
      "Scroll an open scrollable workspace item (markdown, code, text, or web) up, down, to the top, or to the bottom. Use pointing_at or looking_at from the cue to pick the item when the user does not name one.",
    parameters: scrollWorkspaceItemParameters,
    catalogMode: "direct-only",
    execute: async (_toolCallId, params) => {
      if (!(SCROLL_DIRECTIONS as readonly string[]).includes(params.direction)) {
        throw new Error(
          `Invalid scroll direction "${params.direction}". Allowed directions: ${SCROLL_DIRECTIONS.join(", ")}.`,
        );
      }
      const direction = params.direction as ScrollDirection;
      const item = requireScrollableItem(getStore, params.id);

      if (direction === "top" || direction === "bottom") {
        const details: ScrollWorkspaceItemDetails = { id: item.id, direction };
        return makeTextResult(JSON.stringify(details), details);
      }

      const pages = params.pages ?? DEFAULT_SCROLL_PAGES;
      if (typeof pages !== "number" || !Number.isFinite(pages) || pages <= 0) {
        throw new Error(`Scroll pages must be a positive number (got ${String(params.pages)}).`);
      }

      const details: ScrollWorkspaceItemDetails = { id: item.id, direction, pages };
      return makeTextResult(JSON.stringify(details), details);
    },
  };
}

const getWorkspaceItemScrollParameters = Type.Object({
  id: Type.String({ minLength: 1, description: "ID of the open workspace item to inspect." }),
});

export type GetWorkspaceItemScrollDetails = WorkspaceScrollState | { id: string; available: false };

export function createGetWorkspaceItemScrollTool(
  getStore: () => WorkspaceStore,
  broker: ScrollQueryBroker,
): ToolLike<{ id: string }, GetWorkspaceItemScrollDetails> {
  return {
    name: "get_workspace_item_scroll",
    label: "Get workspace item scroll",
    description:
      "Query the current vertical scroll position (scrollable, atTop, atBottom, progress, scrollOffset, viewportHeight, contentHeight) of an open scrollable workspace item from the connected XR Claw client.",
    parameters: getWorkspaceItemScrollParameters,
    catalogMode: "direct-only",
    execute: async (toolCallId, params) => {
      const item = requireScrollableItem(getStore, params.id);

      const state = await broker.waitFor(toolCallId, item.id);
      if (!state) {
        return makeTextResult("scroll position unavailable", { id: item.id, available: false });
      }
      return makeTextResult(JSON.stringify(state), state);
    },
  };
}

// A look is one JPEG picture of the real room, or "off" when the headset has no picture to give.
export type Look = Buffer | "off";

// How long the look tool waits for the headset to post a picture (ADR 0025).
export const LOOK_WAIT_MS = 3_000;
// A post that arrives before the tool waits is kept this long if never asked for.
export const LOOK_POST_TTL_MS = 30_000;
// A half-size look is about 105 KB; this leaves room for a larger JPEG and bounds the body.
export const LOOK_MAX_BYTES = 1_048_576;

export class LookBroker {
  private readonly posted = new Map<string, { look: Look; timer: NodeJS.Timeout }>();
  private readonly waiters = new Map<string, (look: Look) => void>();

  constructor(private readonly postTtlMs = LOOK_POST_TTL_MS) {}

  post(toolCallId: string, look: Look): void {
    const waiter = this.waiters.get(toolCallId);
    if (waiter) {
      this.waiters.delete(toolCallId);
      waiter(look);
      return;
    }
    this.drop(toolCallId);
    const timer = setTimeout(() => this.posted.delete(toolCallId), this.postTtlMs);
    timer.unref();
    this.posted.set(toolCallId, { look, timer });
  }

  wait(toolCallId: string, timeoutMs = LOOK_WAIT_MS): Promise<Look> {
    const early = this.posted.get(toolCallId);
    if (early) {
      this.drop(toolCallId);
      return Promise.resolve(early.look);
    }
    return new Promise((resolve) => {
      const timer = setTimeout(() => {
        this.waiters.delete(toolCallId);
        resolve("off");
      }, timeoutMs);
      this.waiters.set(toolCallId, (look) => {
        clearTimeout(timer);
        resolve(look);
      });
    });
  }

  private drop(toolCallId: string): void {
    const early = this.posted.get(toolCallId);
    if (early) {
      clearTimeout(early.timer);
      this.posted.delete(toolCallId);
    }
  }
}

export function createLookTool(
  broker: LookBroker,
  timeoutMs = LOOK_WAIT_MS,
): ToolLike<Record<string, never>, { picture: boolean }, TextContent | ImageContent> {
  return {
    name: "look",
    label: "Look",
    description:
      "Take a look: one still picture of the real room through the user's headset camera. Look only when the " +
      "conversation gives a reason to see what the user sees. If the cue line says camera: \"off\", do not call " +
      "this tool; tell the user the camera is off.",
    parameters: Type.Object({}),
    catalogMode: "direct-only",
    execute: async (toolCallId) => {
      const look = await broker.wait(toolCallId, timeoutMs);
      if (look === "off") {
        return makeTextResult("camera off", { picture: false });
      }
      return {
        content: [
          { type: "image", data: look.toString("base64"), mimeType: "image/jpeg" },
          { type: "text", text: "This is what the user's headset camera sees now." },
        ],
        details: { picture: true },
      };
    },
  };
}
