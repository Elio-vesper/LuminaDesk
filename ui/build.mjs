import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const MODULE_ORDER = [
  "i18n.mjs",
  "theme-engine.mjs",
  "message-parser.mjs",
  "running-apps.mjs",
  "state-machine.mjs",
  "ui-renderer.mjs",
  "host-bridge.mjs",
  "main.mjs",
];

function stripModuleSyntax(source) {
  let code = source.replace(/\r\n/g, "\n");
  // Remove single-line and multi-line ES import statements
  code = code.replace(/^\s*import\s+[\s\S]*?\s+from\s+["'][^"']+["'];?\s*$/gm, "");
  code = code.replace(/^\s*import\s+["'][^"']+["'];?\s*$/gm, "");
  // Strip `export ` prefixes cleanly
  code = code.replace(/^\s*export\s+(?=(?:async\s+)?(?:function|const|let|var|class)\b)/gm, "");
  code = code.replace(/^\s*export\s*\{[^}]*\};?\s*$/gm, "");
  return code.trim();
}

export function bundleUi(srcDir, outDir) {
  fs.mkdirSync(outDir, { recursive: true });

  const chunks = MODULE_ORDER.map((fileName) => {
    const fullPath = path.join(srcDir, fileName);
    const raw = fs.readFileSync(fullPath, "utf8");
    return `// --- ${fileName} ---\n${stripModuleSyntax(raw)}`;
  });

  const bundledJs = `(() => {\n"use strict";\n${chunks.join("\n\n")}\n})();\n`;

  fs.copyFileSync(path.join(srcDir, "index.html"), path.join(outDir, "index.html"));
  fs.copyFileSync(path.join(srcDir, "index.css"), path.join(outDir, "index.css"));
  fs.writeFileSync(path.join(outDir, "index.js"), bundledJs, "utf8");

  return { files: ["index.html", "index.css", "index.js"] };
}

const thisFile = fileURLToPath(import.meta.url);
if (process.argv[1] && path.resolve(process.argv[1]) === path.resolve(thisFile)) {
  const root = path.dirname(thisFile);
  const srcDir = path.join(root, "src");
  const outDir = path.join(root, "dist");
  const res = bundleUi(srcDir, outDir);
  console.log(`Bundled ${res.files.join(", ")} -> ${outDir}`);
}
