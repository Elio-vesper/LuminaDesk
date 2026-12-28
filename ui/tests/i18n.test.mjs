import test from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import {
  SUPPORTED_LOCALES,
  MESSAGES,
  resolveLocale,
  t,
  formatRelativeTime,
} from "../src/i18n.mjs";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const srcDir = path.resolve(__dirname, "..", "src");

test("every t() translation key referenced across ui/src exists in zh-CN and en-US", () => {
  const missing = [];
  for (const file of fs.readdirSync(srcDir).filter((f) => f.endsWith(".mjs") && f !== "i18n.mjs")) {
    const code = fs.readFileSync(path.join(srcDir, file), "utf8");
    for (const m of code.matchAll(/\bt\(\s*[^,]+,\s*["']([A-Za-z0-9_]+)["']/g)) {
      const key = m[1];
      if (!Object.prototype.hasOwnProperty.call(MESSAGES["zh-CN"], key)) {
        missing.push(`${file}:${key}`);
      }
    }
  }
  assert.deepEqual(missing, []);
});

test("zh-CN and en-US dictionaries have identical key sets and no empty strings", () => {
  assert.deepEqual(SUPPORTED_LOCALES, ["zh-CN", "en-US"]);
  const zhKeys = Object.keys(MESSAGES["zh-CN"]).sort();
  const enKeys = Object.keys(MESSAGES["en-US"]).sort();
  assert.deepEqual(zhKeys, enKeys);
  for (const key of zhKeys) {
    assert.ok(MESSAGES["zh-CN"][key].length > 0, `Empty zh-CN key: ${key}`);
    assert.ok(MESSAGES["en-US"][key].length > 0, `Empty en-US key: ${key}`);
  }
});

test("resolveLocale maps auto + zh* to zh-CN and unknown OS locales (ja-JP) to en-US", () => {
  assert.equal(resolveLocale("auto", "zh-CN"), "zh-CN");
  assert.equal(resolveLocale("auto", "zh-TW"), "zh-CN");
  assert.equal(resolveLocale("auto", "zh-Hans"), "zh-CN");
  assert.equal(resolveLocale("auto", "ja-JP"), "en-US");
  assert.equal(resolveLocale("auto", "de-DE"), "en-US");
  assert.equal(resolveLocale("en-US", "zh-CN"), "en-US");
  assert.equal(resolveLocale("zh-CN", "en-US"), "zh-CN");
  assert.equal(resolveLocale("invalid", "en-GB"), "en-US");
});

test("t interpolates parameters and falls back cleanly on unknown locale", () => {
  assert.equal(t("en-US", "extraAppsToggle", { count: 4 }), "Other Running Apps (4)");
  assert.equal(t("zh-CN", "extraAppsToggle", { count: 4 }), "其余运行中程序（4）");
  assert.equal(t("fr-FR", "tabApps"), MESSAGES["en-US"].tabApps);
});

test("formatRelativeTime localizes seconds, minutes, hours, and days", () => {
  assert.equal(formatRelativeTime(1000, "zh-CN", 5000), "刚刚");
  assert.equal(formatRelativeTime(1000, "en-US", 5000), "Just now");
  assert.equal(formatRelativeTime(0, "zh-CN", 180_000), "3分钟前");
  assert.equal(formatRelativeTime(0, "en-US", 180_000), "3m ago");
  assert.equal(formatRelativeTime(0, "zh-CN", 7_200_000), "2小时前");
  assert.equal(formatRelativeTime(0, "en-US", 7_200_000), "2h ago");
  assert.equal(formatRelativeTime(0, "en-US", 172_800_000), "2d ago");
});
