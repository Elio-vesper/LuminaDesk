import test from "node:test";
import assert from "node:assert/strict";
import {
  classifyFileKind,
  buildCalendarGrid,
  renderFileTypeSvg,
  sanitizeIconDataUri,
} from "../src/desktop-core.mjs";

test("sanitizeIconDataUri permits valid base64 image data URIs and rejects HTML/XSS payloads", () => {
  assert.equal(sanitizeIconDataUri("data:image/png;base64,iVBORw0KGgo="), "data:image/png;base64,iVBORw0KGgo=");
  assert.equal(sanitizeIconDataUri('data:image/png;base64,AAA" onerror="alert(1)'), "");
  assert.equal(sanitizeIconDataUri("javascript:alert(1)"), "");
  assert.equal(sanitizeIconDataUri("https://evil.example/x.png"), "");
});

test("renderFileTypeSvg generates unique gradient IDs across consecutive calls", () => {
  const s1 = renderFileTypeSvg("archive", "a.zip");
  const s2 = renderFileTypeSvg("archive", "b.zip");
  const id1 = s1.match(/id="(macArchiveBlue[^"]+)"/)?.[1];
  const id2 = s2.match(/id="(macArchiveBlue[^"]+)"/)?.[1];
  assert.ok(id1 && id2 && id1 !== id2);
});

test("classifyFileKind identifies archives (.zip/.7z/.rar/.tar/.gz), folders, docs, media, and code", () => {
  assert.equal(classifyFileKind({ isDirectory: true, name: "Projects" }), "folder");
  assert.equal(classifyFileKind({ isDirectory: false, name: "backup.zip" }), "archive");
  assert.equal(classifyFileKind({ isDirectory: false, name: "dataset.7z" }), "archive");
  assert.equal(classifyFileKind({ isDirectory: false, name: "slides.RAR" }), "archive");
  assert.equal(classifyFileKind({ isDirectory: false, name: "source.tar.gz" }), "archive");
  assert.equal(classifyFileKind({ isDirectory: false, name: "paper.pdf" }), "pdf");
  assert.equal(classifyFileKind({ isDirectory: false, name: "report.docx" }), "doc");
  assert.equal(classifyFileKind({ isDirectory: false, name: "photo.png" }), "image");
});

test("archive SVG renders crisp macOS blue zipper design with extension badge", () => {
  const svg = renderFileTypeSvg("archive", "homework.7z");
  assert.match(svg, /#2EA3FF|#007AFF/i);
  assert.match(svg, /7Z/);
});

test("buildCalendarGrid returns 42 aligned calendar cells with accurate today highlight", () => {
  const grid = buildCalendarGrid(2026, 11, new Date(2026, 11, 27)); // Dec 2026
  assert.equal(grid.cells.length, 42);
  const todayCells = grid.cells.filter((c) => c.isToday);
  assert.equal(todayCells.length, 1);
  assert.equal(todayCells[0].day, 27);
  assert.equal(todayCells[0].inMonth, true);
});
