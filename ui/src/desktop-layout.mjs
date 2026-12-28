export const WIDGET_CONSTRAINTS = Object.freeze({
  clock: Object.freeze({ minW: 220, minH: 112, maxW: 720, maxH: 340, defW: 420, defH: 176 }),
  calendar: Object.freeze({ minW: 260, minH: 270, maxW: 520, maxH: 560, defW: 306, defH: 382 }),
  folder: Object.freeze({ minW: 132, minH: 146, maxW: 420, maxH: 450, defW: 158, defH: 174 }),
  favapps: Object.freeze({ minW: 210, minH: 160, maxW: 460, maxH: 380, defW: 278, defH: 226 }),
  allapps: Object.freeze({ minW: 144, minH: 148, maxW: 360, maxH: 360, defW: 178, defH: 174 }),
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

export function getDefaultWidgetRect(kind, index = 0, viewportW = 1600, viewportH = 900, widgetId = "") {
  const vw = Math.max(400, Number(viewportW) || 1600);
  const vh = Math.max(320, Number(viewportH) || 900);
  const b = getBounds(kind);

  // Center: 3D Dimensional Clock
  if (kind === "clock") {
    return clampWidgetRect(
      { x: Math.round((vw - b.defW) / 2), y: Math.round((vh - b.defH) / 2) - 24, w: b.defW, h: b.defH },
      "clock",
      vw,
      vh,
    );
  }

  // Top-Left: Anniversary & Important Days Calendar
  if (kind === "calendar") {
    return clampWidgetRect({ x: 32, y: 56, w: b.defW, h: b.defH }, "calendar", vw, vh);
  }

  // Top-Right: Favorite Quick Apps (Antigravity, ChatGPT, QQ, WeChat, Steam, Bilibili)
  if (kind === "favapps" || widgetId === "folder:fav-apps") {
    const fb = WIDGET_CONSTRAINTS.favapps;
    return clampWidgetRect({ x: vw - fb.defW - 32, y: 56, w: fb.defW, h: fb.defH }, "favapps", vw, vh);
  }

  // Bottom-Right: All Apps Launchpad Hub
  if (kind === "allapps" || widgetId === "folder:all-apps") {
    const ab = WIDGET_CONSTRAINTS.allapps;
    return clampWidgetRect(
      { x: vw - ab.defW - 32, y: vh - ab.defH - 36, w: ab.defW, h: ab.defH },
      "allapps",
      vw,
      vh,
    );
  }

  // Bottom-Left: 3 Compact Smart Modules (Folders, Word, PDF) + any extra user folders
  const bottomY = vh - b.defH - 36;
  const stepX = b.defW + 16;
  const idx = Math.max(0, Number(index) || 0);
  if (idx < 3) {
    return clampWidgetRect({ x: 32 + idx * stepX, y: bottomY, w: b.defW, h: b.defH }, "folder", vw, vh);
  }

  // Extra custom folders neatly stack right above the bottom-left row
  const extraIdx = idx - 3;
  return clampWidgetRect(
    { x: 32 + (extraIdx % 3) * stepX, y: Math.max(56, bottomY - (b.defH + 18) * (Math.floor(extraIdx / 3) + 1)), w: b.defW, h: b.defH },
    "folder",
    vw,
    vh,
  );
}

export function resolveWidgetRect(kind, savedRect, index = 0, viewportW = 1600, viewportH = 900, widgetId = "") {
  if (
    savedRect &&
    typeof savedRect === "object" &&
    Number.isFinite(Number(savedRect.x)) &&
    Number.isFinite(Number(savedRect.y))
  ) {
    return clampWidgetRect(savedRect, kind, viewportW, viewportH);
  }
  return getDefaultWidgetRect(kind, index, viewportW, viewportH, widgetId);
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
