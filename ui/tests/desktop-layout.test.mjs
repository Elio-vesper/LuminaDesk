import test from "node:test";
import assert from "node:assert/strict";
import {
  resolveWidgetRect,
  applyDragDelta,
  applyResizeDelta,
} from "../src/desktop-layout.mjs";
import { normalizeConfig } from "../src/state-machine.mjs";

test("resolveWidgetRect places clock in center, calendar top-left, 3 modules bottom-left, fav-apps top-right, all-apps bottom-right", () => {
  const vw = 1707;
  const vh = 1067;
  const clock = resolveWidgetRect("clock", null, 0, vw, vh, "clock");
  const cal = resolveWidgetRect("calendar", null, 0, vw, vh, "calendar");
  const f0 = resolveWidgetRect("folder", null, 0, vw, vh, "folder:smart-folders");
  const f1 = resolveWidgetRect("folder", null, 1, vw, vh, "folder:smart-word");
  const fav = resolveWidgetRect("favapps", null, 0, vw, vh, "folder:fav-apps");
  const all = resolveWidgetRect("allapps", null, 0, vw, vh, "folder:all-apps");

  // Clock roughly centered
  assert.ok(Math.abs(clock.x + clock.w / 2 - vw / 2) < 10);
  // Enlarged Calendar on Left Wing upper
  assert.ok(cal.x < 100 && cal.y < 140);
  assert.ok(cal.w >= 460 && cal.h >= 460);
  // 3 smart modules flush-aligned directly below Calendar
  const f2 = resolveWidgetRect("folder", null, 2, vw, vh, "folder:smart-pdf");
  assert.ok(f0.y >= cal.y + cal.h && f1.x >= f0.x + f0.w);
  assert.equal(f0.x, cal.x);
  assert.equal(f2.x + f2.w, cal.x + cal.w);
  // Favorite apps top-right, All apps bottom-right mirroring Left Wing width
  assert.ok(fav.x > vw / 2 && fav.y === cal.y && fav.w === cal.w);
  assert.ok(all.x === fav.x && all.y >= fav.y + fav.h && all.w === fav.w);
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
  assert.equal(shrunk.w, 120);
  assert.equal(shrunk.h, 120);

  const grown = applyResizeDelta(start, 800, 800, "clock", 1600, 900);
  assert.ok(grown.w <= 720 && grown.h <= 380);
});

test("normalizeConfig preserves desktop.locked boolean and defaults to false", () => {
  const defCfg = normalizeConfig({});
  assert.equal(defCfg.desktop.locked, false);

  const lockedCfg = normalizeConfig({ desktop: { locked: true, layout: { clock: { x: 10, y: 20, w: 300, h: 150 } } } });
  assert.equal(lockedCfg.desktop.locked, true);
  assert.equal(lockedCfg.desktop.layout.clock.x, 10);
});
