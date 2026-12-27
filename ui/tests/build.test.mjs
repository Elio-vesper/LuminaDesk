import test from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { bundleUi } from "../build.mjs";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const srcDir = path.resolve(__dirname, "..", "src");

test("bundleUi builds the 3 LuminaDesk surfaces (index, desktop, dock) without topbar or ES import/export syntax", () => {
  const tmpDir = fs.mkdtempSync(path.join(os.tmpdir(), "luminadesk-build-"));
  try {
    const result = bundleUi(srcDir, tmpDir);
    for (const expected of [
      "index.html",
      "index.css",
      "index.js",
      "desktop.html",
      "desktop.css",
      "desktop.js",
      "dock.html",
      "dock.css",
      "dock.js",
    ]) {
      assert.ok(result.files.includes(expected), `Missing bundle output: ${expected}`);
      assert.ok(fs.existsSync(path.join(tmpDir, expected)));
    }
    assert.ok(!result.files.includes("topbar.html"), "TopBar should be removed from bundle");
    assert.ok(!fs.existsSync(path.join(tmpDir, "topbar.html")));
    for (const jsFile of ["index.js", "desktop.js", "dock.js"]) {
      const js = fs.readFileSync(path.join(tmpDir, jsFile), "utf8");
      assert.ok(js.length > 500, `Empty bundle: ${jsFile}`);
      assert.doesNotMatch(js, /^\s*import\s+/m);
      assert.doesNotMatch(js, /^\s*export\s+/m);
    }
  } finally {
    fs.rmSync(tmpDir, { recursive: true, force: true });
  }
});
