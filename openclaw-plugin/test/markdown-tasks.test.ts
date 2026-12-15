import assert from "node:assert/strict";
import fs from "node:fs";
import { describe, it } from "node:test";
import { findTaskItems } from "../src/tasks.js";

interface FixtureCase {
  name: string;
  markdown: string;
  tasks: [string, boolean][];
}

// Shared with the headset's MarkdownTaskFixtureTests: both sides must count the same task items (#342).
const fixture = JSON.parse(
  fs.readFileSync(new URL("../../test/fixtures/markdown-tasks.json", import.meta.url), "utf8"),
) as FixtureCase[];

describe("findTaskItems", () => {
  for (const c of fixture) {
    it(c.name, () => {
      const found = findTaskItems(c.markdown).map((t) => [t.text, t.checked]);
      assert.deepEqual(found, c.tasks);
    });
  }

  it("points at the character between the brackets", () => {
    const md = "- [ ] a\n- [x] b\n";
    const items = findTaskItems(md);
    assert.equal(md[items[0].boxOffset], " ");
    assert.equal(md[items[1].boxOffset], "x");
  });
});
