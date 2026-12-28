import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const BUNDLES = [
  {
    name: "index",
    html: "index.html",
    css: "index.css",
    jsOut: "index.js",
    modules: [
      "i18n.mjs",
      "theme-engine.mjs",
      "desktop-filmstrip.mjs",
      "message-parser.mjs",
      "running-apps.mjs",
      "state-machine.mjs",
      "ui-renderer.mjs",
      "host-bridge.mjs",
      "main.mjs",
    ],
  },
  {
    name: "desktop",
    html: "desktop.html",
    css: "desktop.css",
    jsOut: "desktop.js",
    modules: [
      "i18n.mjs",
      "theme-engine.mjs",
      "desktop-core.mjs",
      "desktop-layout.mjs",
      "desktop-filmstrip.mjs",
      "host-bridge.mjs",
      "desktop-main.mjs",
    ],
  },
  {
    name: "dock",
    html: "dock.html",
    css: "dock.css",
    jsOut: "dock.js",
    modules: ["i18n.mjs", "theme-engine.mjs", "desktop-filmstrip.mjs", "dock-main.mjs"],
  },
  {
    name: "settings",
    html: "settings.html",
    css: "settings.css",
    jsOut: "settings.js",
    modules: [
      "i18n.mjs",
      "theme-engine.mjs",
      "desktop-filmstrip.mjs",
      "message-parser.mjs",
      "running-apps.mjs",
      "state-machine.mjs",
      "settings-main.mjs",
    ],
  },
];

function stripModuleSyntax(source) {
  let code = source.replace(/\r\n/g, "\n");
  code = code.replace(/^\s*import\s+[\s\S]*?\s+from\s+["'][^"']+["'];?\s*$/gm, "");
  code = code.replace(/^\s*import\s+["'][^"']+["'];?\s*$/gm, "");
  code = code.replace(/^\s*export\s+(?=(?:async\s+)?(?:function|const|let|var|class)\b)/gm, "");
  code = code.replace(/^\s*export\s*\{[^}]*\};?\s*$/gm, "");
  return code.trim();
}

export function bundleUi(srcDir, outDir) {
  fs.mkdirSync(outDir, { recursive: true });
  const produced = [];

  for (const b of BUNDLES) {
    const chunks = b.modules.map((fileName) => {
      const raw = fs.readFileSync(path.join(srcDir, fileName), "utf8");
      return `// --- ${fileName} ---\n${stripModuleSyntax(raw)}`;
    });
    const bundledJs = `(() => {\n"use strict";\n${chunks.join("\n\n")}\n})();\n`;

    fs.copyFileSync(path.join(srcDir, b.html), path.join(outDir, b.html));
    fs.copyFileSync(path.join(srcDir, b.css), path.join(outDir, b.css));
    fs.writeFileSync(path.join(outDir, b.jsOut), bundledJs, "utf8");
    produced.push(b.html, b.css, b.jsOut);
  }

  return { files: produced };
}

const thisFile = fileURLToPath(import.meta.url);
if (process.argv[1] && path.resolve(process.argv[1]) === path.resolve(thisFile)) {
  const root = path.dirname(thisFile);
  const srcDir = path.join(root, "src");
  const outDir = path.join(root, "dist");
  const res = bundleUi(srcDir, outDir);
  console.log(`Bundled ${res.files.length} assets -> ${outDir}`);
}
