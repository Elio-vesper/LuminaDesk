export const WIDGET_CONSTRAINTS = Object.freeze({
  clock: Object.freeze({ minW: 180, minH: 96, maxW: 640, maxH: 320, defW: 292, defH: 132 }),
  calendar: Object.freeze({ minW: 240, minH: 230, maxW: 520, maxH: 480, defW: 292, defH: 292 }),
  folder: Object.freeze({ minW: 132, minH: 156, maxW: 420, maxH: 450, defW: 178, defH: 212 }),
});

const PAD_X = 12;
const PAD_TOP = 46;
const PAD_BOTTOM = 20;

function getBounds(kind) {
  return WIDGET_CONSTRAINTS[kind] || WIDGET_CONSTRAINTS.folder;
}

export function clampWidgetRect(rect, kind, viewportW = 1600, viewportH = 900) {
  const b = getBounds(kind);
  const vw = Math.max(400, Number(viewportW) || 1600);
  const vh = Math.max(320, Number(viewportH) || 900);

  const maxAllowedW = Math.min(b.maxW, vw - PAD_X * 2);
  const maxAllowedH = Math.min(b.maxH, vh - PAD_TOP - PAD_BOTTOM);

  const w = Math.round(Math.max(b.minW, Math.min(maxAllowedW, Number(rect?.w) || b.defW)));
  const h = Math.round(Math.max(b.minH, Math.min(maxAllowedH, Number(rect?.h) || b.defH)));

  const maxX = Math.max(PAD_X, vw - PAD_X - w);
  const maxY = Math.max(PAD_TOP, vh - PAD_BOTTOM - h);
  const x = Math.round(Math.max(PAD_X, Math.min(maxX, Number(rect?.x) || PAD_X)));
  const y = Math.round(Math.max(PAD_TOP, Math.min(maxY, Number(rect?.y) || PAD_TOP)));

  return { x, y, w, h };
}

export function getDefaultWidgetRect(kind, index = 0, viewportW = 1600, viewportH = 900) {
  const b = getBounds(kind);
  if (kind === "clock") {
    return clampWidgetRect({ x: 44, y: 64, w: b.defW, h: b.defH }, "clock", viewportW, viewportH);
  }
  if (kind === "calendar") {
    return clampWidgetRect({ x: 44, y: 214, w: b.defW, h: b.defH }, "calendar", viewportW, viewportH);
  }

  const startX = 368;
  const startY = 64;
  const colStep = 200;
  const rowStep = 232;
  const availW = Math.max(colStep, (Number(viewportW) || 1600) - startX - 32);
  const cols = Math.max(1, Math.floor(availW / colStep));
  const idx = Math.max(0, Number(index) || 0);
  const col = idx % cols;
  const row = Math.floor(idx / cols);

  return clampWidgetRect(
    { x: startX + col * colStep, y: startY + row * rowStep, w: b.defW, h: b.defH },
    "folder",
    viewportW,
    viewportH,
  );
}

export function resolveWidgetRect(kind, savedRect, index = 0, viewportW = 1600, viewportH = 900) {
  if (
    savedRect &&
    typeof savedRect === "object" &&
    Number.isFinite(Number(savedRect.x)) &&
    Number.isFinite(Number(savedRect.y))
  ) {
    return clampWidgetRect(savedRect, kind, viewportW, viewportH);
  }
  return getDefaultWidgetRect(kind, index, viewportW, viewportH);
}

export function applyDragDelta(startRect, dx, dy, kind, viewportW = 1600, viewportH = 900) {
  return clampWidgetRect(
    {
      x: (Number(startRect?.x) || 0) + (Number(dx) || 0),
      y: (Number(startRect?.y) || 0) + (Number(dy) || 0),
      w: Number(startRect?.w) || getBounds(kind).defW,
      h: Number(startRect?.h) || getBounds(kind).defH,
    },
    kind,
    viewportW,
    viewportH,
  );
}

export function applyResizeDelta(startRect, dx, dy, kind, viewportW = 1600, viewportH = 900) {
  const b = getBounds(kind);
  const vw = Math.max(400, Number(viewportW) || 1600);
  const vh = Math.max(320, Number(viewportH) || 900);
  const x = Math.round(Math.max(PAD_X, Number(startRect?.x) || PAD_X));
  const y = Math.round(Math.max(PAD_TOP, Number(startRect?.y) || PAD_TOP));

  const maxW = Math.min(b.maxW, vw - PAD_X - x);
  const maxH = Math.min(b.maxH, vh - PAD_BOTTOM - y);
  const w = Math.round(Math.max(b.minW, Math.min(maxW, (Number(startRect?.w) || b.defW) + (Number(dx) || 0))));
  const h = Math.round(Math.max(b.minH, Math.min(maxH, (Number(startRect?.h) || b.defH) + (Number(dy) || 0))));

  return { x, y, w, h };
}
