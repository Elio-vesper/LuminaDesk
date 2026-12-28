import test from "node:test";
import assert from "node:assert/strict";
import {
  resolveWidgetRect,
  applyDragDelta,
  applyResizeDelta,
} from "../src/desktop-layout.mjs";

test("resolveWidgetRect returns non-overlapping defaults for clock, calendar, and folders", () => {
  const clock = resolveWidgetRect("clock", null, 0, 1707, 1067);
  const cal = resolveWidgetRect("calendar", null, 0, 1707, 1067);
  const f0 = resolveWidgetRect("folder", null, 0, 1707, 1067);
  const f1 = resolveWidgetRect("folder", null, 1, 1707, 1067);

  assert.ok(cal.y >= clock.y + clock.h);
  assert.ok(f0.x >= clock.x + clock.w);
  assert.ok(f1.x >= f0.x + f0.w);
});

test("applyDragDelta moves widget smoothly while clamping inside viewport below Dynamic Island", () => {
  const start = { x: 100, y: 100, w: 200, h: 200 };
  const clampedTopLeft = applyDragDelta(start, -500, -500, "folder", 1600, 900);
  assert.equal(clampedTopLeft.x, 12);
  assert.equal(clampedTopLeft.y, 46);

  const clampedBottomRight = applyDragDelta(start, 3000, 3000, "folder", 1600, 900);
  assert.equal(clampedBottomRight.x + clampedBottomRight.w, 1600 - 12);
  assert.equal(clampedBottomRight.y + clampedBottomRight.h, 900 - 20);
});

test("applyResizeDelta respects min/max constraints and viewport boundaries", () => {
  const start = { x: 100, y: 100, w: 200, h: 200 };
  const shrunk = applyResizeDelta(start, -180, -180, "folder", 1600, 900);
  assert.equal(shrunk.w, 132);
  assert.equal(shrunk.h, 156);

  const grown = applyResizeDelta(start, 800, 800, "clock", 1600, 900);
  assert.ok(grown.w <= 640 && grown.h <= 320);
});
