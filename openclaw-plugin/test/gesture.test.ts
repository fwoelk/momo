import assert from "node:assert/strict";
import { describe, it } from "node:test";
import Value from "typebox/value";
import { GESTURE_NAMES, createGestureTool } from "../src/tools.js";

const tool = createGestureTool();

describe("gesture", () => {
  it("is a direct-only tool", () => {
    assert.equal(tool.name, "gesture");
    assert.equal(tool.catalogMode, "direct-only");
  });

  it("accepts the three gestures", () => {
    assert.deepEqual([...GESTURE_NAMES], ["nod", "shake", "doubt"]);
    for (const name of GESTURE_NAMES) {
      assert.ok(Value.Check(tool.parameters as never, { name }), name);
    }
  });

  it("rejects other names and malformed calls", () => {
    for (const params of [{ name: "wave" }, { name: "Nod" }, { name: 1 }, {}] as unknown[]) {
      assert.equal(Value.Check(tool.parameters as never, params), false, JSON.stringify(params));
    }
  });

  it("returns at once with the gesture as its details", async () => {
    const result = await tool.execute("call_1", { name: "nod" });
    assert.deepEqual(result.details, { name: "nod" });
    assert.match(result.content[0].text, /nod/);
  });
});
