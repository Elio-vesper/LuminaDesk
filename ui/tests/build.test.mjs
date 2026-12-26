import test from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { bundleUi } from "../build.mjs";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const srcDir = path.resolve(__dirname, "..", "src");

test("bundleUi creates self-contained index.html, index.css, index.js without ES import/export statements", () => {
  const tmpDir = fs.mkdtempSync(path.join(os.tmpdir(), "windi-build-"));
  try {
    const result = bundleUi(srcDir, tmpDir);
    assert.deepEqual(result.files.sort(), ["index.css", "index.html", "index.js"]);
    const js = fs.readFileSync(path.join(tmpDir, "index.js"), "utf8");
    const html = fs.readFileSync(path.join(tmpDir, "index.html"), "utf8");
    const css = fs.readFileSync(path.join(tmpDir, "index.css"), "utf8");
    assert.ok(js.length > 1000);
    assert.ok(css.length > 500);
    assert.match(html, /index\.js/);
    assert.doesNotMatch(js, /^\s*import\s+/m);
    assert.doesNotMatch(js, /^\s*export\s+/m);
  } finally {
    fs.rmSync(tmpDir, { recursive: true, force: true });
  }
});
