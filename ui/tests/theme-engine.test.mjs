import test from "node:test";
import assert from "node:assert/strict";
import {
  MATERIAL_PRESETS,
  CURATED_SWATCHES,
  sanitizeHex,
  hexToRgb,
  rgbToHsl,
  hslToHex,
  relativeLuminance,
  computeMaterialTokens,
} from "../src/theme-engine.mjs";

test("all 4 optical presets exist and 7 curated swatches are valid hex colors", () => {
  assert.deepEqual(Object.keys(MATERIAL_PRESETS), ["obsidian", "smoked", "pearl", "crystal"]);
  assert.equal(CURATED_SWATCHES.length, 7);
  for (const sw of CURATED_SWATCHES) {
    assert.match(sw.hex, /^#[0-9A-F]{6}$/);
  }
});

test("pearl switches to dark obsidian ink while obsidian uses light ink and no native acrylic", () => {
  const obs = computeMaterialTokens({ material: "obsidian", tintHex: "#000000", opacity: 96 }, true);
  assert.equal(obs.isLightSurface, false);
  assert.equal(obs.useNativeAcrylic, false);
  assert.equal(obs.cssVars["--island-ink-primary"], "#F8FAFC");

  const pearl = computeMaterialTokens({ material: "pearl", tintHex: "#F4F7FC", opacity: 80 }, true);
  assert.equal(pearl.isLightSurface, true);
  assert.equal(pearl.useNativeAcrylic, true);
  assert.equal(pearl.cssVars["--island-ink-primary"], "#0F172A");
  assert.ok(relativeLuminance(hexToRgb("#F4F7FC")) > 0.44);
});

test("crystal disables native acrylic when OS transparency is off and computes packed AABBGGRR tint", () => {
  const withAcrylic = computeMaterialTokens({ material: "crystal", tintHex: "#1A2233", opacity: 44 }, true);
  assert.equal(withAcrylic.useNativeAcrylic, true);
  assert.equal(typeof withAcrylic.tintArgb, "number");
  assert.equal(withAcrylic.tintArgb & 0xff, 0x1a);
  assert.equal((withAcrylic.tintArgb >> 8) & 0xff, 0x22);
  assert.equal((withAcrylic.tintArgb >> 16) & 0xff, 0x33);

  const withoutAcrylic = computeMaterialTokens({ material: "crystal", tintHex: "#1A2233", opacity: 44 }, false);
  assert.equal(withoutAcrylic.useNativeAcrylic, false);
});

test("invalid hex and out-of-range opacity fall back safely without throwing", () => {
  assert.equal(sanitizeHex("#zzz", "#000000"), "#000000");
  assert.equal(sanitizeHex("#abc"), "#AABBCC");
  const safe = computeMaterialTokens({ material: "unknown", tintHex: "not-a-color", opacity: -5 }, true);
  assert.match(safe.cssVars["--island-bg"], /^rgba\(/);
  assert.equal(safe.isLightSurface, false);
});

test("HSL <-> Hex round-trip preserves color within rounding tolerance", () => {
  const hsl = rgbToHsl(hexToRgb("#38BDF8"));
  const back = hexToRgb(hslToHex(hsl));
  assert.ok(Math.abs(back.r - 0x38) <= 3);
  assert.ok(Math.abs(back.g - 0xbd) <= 3);
  assert.ok(Math.abs(back.b - 0xf8) <= 3);
});
