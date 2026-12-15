export interface WorkspaceScrollState {
  id: string;
  scrollable: boolean;
  atTop: boolean;
  atBottom: boolean;
  progress: number;
  scrollOffset: number;
  viewportHeight: number;
  contentHeight: number;
}

export const DEFAULT_SCROLL_QUERY_TIMEOUT_MS = 3000;

export function parseWorkspaceScrollState(raw: unknown): WorkspaceScrollState | null {
  if (!raw || typeof raw !== "object") {
    return null;
  }
  const obj = raw as Record<string, unknown>;
  if (
    typeof obj.id !== "string" ||
    obj.id.length === 0 ||
    typeof obj.scrollable !== "boolean" ||
    typeof obj.atTop !== "boolean" ||
    typeof obj.atBottom !== "boolean" ||
    typeof obj.progress !== "number" ||
    !Number.isFinite(obj.progress) ||
    obj.progress < 0 ||
    obj.progress > 1 ||
    typeof obj.scrollOffset !== "number" ||
    !Number.isFinite(obj.scrollOffset) ||
    obj.scrollOffset < 0 ||
    typeof obj.viewportHeight !== "number" ||
    !Number.isFinite(obj.viewportHeight) ||
    obj.viewportHeight < 0 ||
    typeof obj.contentHeight !== "number" ||
    !Number.isFinite(obj.contentHeight) ||
    obj.contentHeight < 0
  ) {
    return null;
  }
  return {
    id: obj.id,
    scrollable: obj.scrollable,
    atTop: obj.atTop,
    atBottom: obj.atBottom,
    progress: obj.scrollable ? obj.progress : 0,
    scrollOffset: obj.scrollOffset,
    viewportHeight: obj.viewportHeight,
    contentHeight: obj.contentHeight,
  };
}

interface PendingQuery {
  expectedItemId: string;
  resolve: (state: WorkspaceScrollState | null) => void;
  timer: NodeJS.Timeout;
}

export class ScrollQueryBroker {
  private readonly pending = new Map<string, PendingQuery>();
  private readonly timeoutMs: number;

  constructor(timeoutMs: number = DEFAULT_SCROLL_QUERY_TIMEOUT_MS) {
    this.timeoutMs = timeoutMs;
  }

  waitFor(toolCallId: string, expectedItemId: string): Promise<WorkspaceScrollState | null> {
    return new Promise((resolve) => {
      const existing = this.pending.get(toolCallId);
      if (existing) {
        clearTimeout(existing.timer);
        existing.resolve(null);
      }

      const timer = setTimeout(() => {
        this.pending.delete(toolCallId);
        resolve(null);
      }, this.timeoutMs);
      timer.unref?.();

      this.pending.set(toolCallId, { expectedItemId, resolve, timer });
    });
  }

  deliver(toolCallId: string, state: WorkspaceScrollState): boolean {
    const entry = this.pending.get(toolCallId);
    if (!entry || entry.expectedItemId !== state.id) {
      return false;
    }
    this.pending.delete(toolCallId);
    clearTimeout(entry.timer);
    entry.resolve(state);
    return true;
  }
}
