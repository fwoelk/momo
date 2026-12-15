import assert from "node:assert/strict";
import { describe, it } from "node:test";
import Value from "typebox/value";
import { LESSON_LANGUAGES, LESSON_LEVELS, createReportLessonTool } from "../src/tools.js";

const tool = createReportLessonTool();
const accepts = (params: unknown) => Value.Check(tool.parameters as never, params);

describe("report_lesson", () => {
  it("is a direct-only tool", () => {
    assert.equal(tool.name, "report_lesson");
    assert.equal(tool.catalogMode, "direct-only");
  });

  it("accepts a start with every language and level, and an end", () => {
    assert.deepEqual([...LESSON_LANGUAGES], ["English", "French", "German", "Chinese", "Japanese"]);
    assert.deepEqual([...LESSON_LEVELS], ["A1", "A2", "B1", "B2", "C1", "C2"]);
    for (const language of LESSON_LANGUAGES) {
      for (const level of LESSON_LEVELS) {
        assert.ok(accepts({ state: "start", language, level }), `${language} ${level}`);
      }
    }
    assert.ok(accepts({ state: "end" }));
  });

  it("rejects an unknown state, language or level, and malformed calls", () => {
    const rejected: unknown[] = [
      { state: "pause" },
      { state: "Start", language: "French", level: "B2" },
      { state: "start", language: "Spanish", level: "B2" },
      { state: "start", language: "french", level: "B2" },
      { state: "start", language: "French", level: "D1" },
      { state: "start", language: "French", level: "b2" },
      { state: "start", language: "French" },
      { state: "start", level: "B2" },
      { state: "start" },
      { language: "French", level: "B2" },
      {},
    ];
    for (const params of rejected) {
      assert.equal(accepts(params), false, JSON.stringify(params));
    }
  });

  it("returns at once with the report as its details", async () => {
    const start = await tool.execute("call_1", { state: "start", language: "French", level: "B2" });
    assert.deepEqual(start.details, { state: "start", language: "French", level: "B2" });
    assert.match(start.content[0].text, /French/);
    const end = await tool.execute("call_2", { state: "end" });
    assert.deepEqual(end.details, { state: "end" });
  });
});
