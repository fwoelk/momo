import assert from "node:assert/strict";
import { describe, it } from "node:test";
import Value from "typebox/value";
import { REPORT_EMOTION_CATEGORIES, createReportEmotionTool } from "../src/tools.js";

const tool = createReportEmotionTool();

describe("report_emotion", () => {
  it("is a direct-only tool", () => {
    assert.equal(tool.name, "report_emotion");
    assert.equal(tool.catalogMode, "direct-only");
  });

  it("accepts the nine categories with intensities in 0..1", () => {
    assert.deepEqual(
      [...REPORT_EMOTION_CATEGORIES],
      ["joy", "trust", "fear", "surprise", "sadness", "disgust", "anger", "anticipation", "neutral"],
    );
    for (const category of REPORT_EMOTION_CATEGORIES) {
      for (const intensity of [0, 0.5, 1]) {
        assert.ok(Value.Check(tool.parameters as never, { category, intensity }), `${category} ${intensity}`);
      }
    }
  });

  it("rejects other categories, intensities outside 0..1, and malformed calls", () => {
    const rejected: unknown[] = [
      { category: "love", intensity: 0.5 },
      { category: "Joy", intensity: 0.5 },
      { category: "joy", intensity: -0.1 },
      { category: "joy", intensity: 1.1 },
      { category: "joy", intensity: "0.5" },
      { category: "joy" },
      { intensity: 0.5 },
      {},
    ];
    for (const params of rejected) {
      assert.equal(Value.Check(tool.parameters as never, params), false, JSON.stringify(params));
    }
  });

  it("returns at once with the report as its details", async () => {
    const result = await tool.execute("call_1", { category: "joy", intensity: 0.8 });
    assert.deepEqual(result.details, { category: "joy", intensity: 0.8 });
    assert.match(result.content[0].text, /joy/);
  });
});
