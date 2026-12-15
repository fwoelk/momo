// Task list items of a Markdown note (`- [ ] text`), found by a line scanner instead of a Markdown parser (#342).
// The headset renders the note with Markdig; both must count the same items in document order, which
// test/fixtures/markdown-tasks.json (asserted on both sides) keeps true.

export interface TaskItem {
  /** Zero-based position among the note's task items, in document order. */
  index: number;
  checked: boolean;
  /** The item's text after the box, trimmed. */
  text: string;
  /** Offset of the character between the brackets. */
  boxOffset: number;
}

const QUOTE_PREFIX = /^(?: {0,3}>[ ]?)+/;
const FENCE = /^ *(`{3,}|~{3,})/;
const LIST_MARKER = /^ *(?:[-*+]|\d{1,9}[.)])(?:[ \t]|$)/;
const TASK = /^ *(?:[-*+]|\d{1,9}[.)])[ \t]+\[( |x|X)\](?=[ \t]|$)[ \t]*(.*)$/;

export function findTaskItems(markdown: string): TaskItem[] {
  const items: TaskItem[] = [];
  let fence: string | null = null;
  let prevBlank = true;
  let listOpen = false;
  let lineStart = 0;

  for (const rawLine of markdown.split("\n")) {
    const start = lineStart;
    lineStart += rawLine.length + 1;
    const line = rawLine.endsWith("\r") ? rawLine.slice(0, -1) : rawLine;
    const prefixLength = QUOTE_PREFIX.exec(line)?.[0].length ?? 0;
    const body = line.slice(prefixLength);

    if (fence !== null) {
      const closing = new RegExp(`^ *${fence[0] === "`" ? "`" : "~"}{${fence.length},}[ \\t]*$`);
      if (closing.test(body)) fence = null;
      prevBlank = false;
      continue;
    }
    const opening = FENCE.exec(body);
    if (opening) {
      fence = opening[1];
      prevBlank = false;
      continue;
    }
    if (body.trim() === "") {
      prevBlank = true;
      continue;
    }

    const indent = body.length - body.trimStart().length;
    const isMarker = LIST_MARKER.test(body);
    if (indent >= 4 && prevBlank && !listOpen) {
      prevBlank = false;
      continue;
    }
    if (isMarker) listOpen = true;
    else if (indent === 0) listOpen = false;

    const task = isMarker ? TASK.exec(body) : null;
    if (task) {
      items.push({
        index: items.length,
        checked: task[1] !== " ",
        text: task[2].trim(),
        boxOffset: start + prefixLength + body.indexOf("[") + 1,
      });
    }
    prevBlank = false;
  }
  return items;
}
