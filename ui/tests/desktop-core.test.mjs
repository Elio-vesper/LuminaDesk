import test from "node:test";
import assert from "node:assert/strict";
import {
  classifyFileKind,
  buildCalendarGrid,
  renderFileTypeSvg,
} from "../src/desktop-core.mjs";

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
