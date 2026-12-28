export const WIDGET_CONSTRAINTS = Object.freeze({
  clock: Object.freeze({ minW: 240, minH: 130, maxW: 720, maxH: 380, defW: 440, defH: 250 }),
  calendar: Object.freeze({ minW: 280, minH: 300, maxW: 680, maxH: 740, defW: 490, defH: 500 }),
  folder: Object.freeze({ minW: 120, minH: 120, maxW: 420, maxH: 450, defW: 154, defH: 174 }),
  favapps: Object.freeze({ minW: 260, minH: 200, maxW: 680, maxH: 520, defW: 490, defH: 360 }),
  allapps: Object.freeze({ minW: 260, minH: 190, maxW: 680, maxH: 520, defW: 490, defH: 340 }),
});

const PAD_X = 12;
const PAD_TOP = 46;
const PAD_BOTTOM = 20;

function getBounds(kind) {
  return WIDGET_CONSTRAINTS[kind] || WIDGET_CONSTRAINTS.folder;
}

function clampNum(v, lo, hi) {
  return Math.max(lo, Math.min(hi, v));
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

function computeWingMetrics(vw, vh) {
  const mx = Math.round(clampNum(vw * 0.044, 34, 76));
  const wingW = Math.round(clampNum(vw * 0.312, 340, 540));
  const topSafe = 68;
  const bottomSafe = 92;
  const availH = Math.max(360, vh - topSafe - bottomSafe);
  const wingH = Math.min(availH, Math.round(vh * 0.76));
  const startY = Math.round(topSafe + (availH - wingH) / 2);
  const gap = 16;
  return { mx, wingW, wingH, startY, gap };
}

export function getDefaultWidgetRect(kind, index = 0, viewportW = 1600, viewportH = 900, widgetId = "") {
  const vw = Math.max(400, Number(viewportW) || 1600);
  const vh = Math.max(320, Number(viewportH) || 900);
  const { mx, wingW, wingH, startY, gap } = computeWingMetrics(vw, vh);

  // Center: Recessed Giant Sculpted 3D Clock
  if (kind === "clock") {
    const w = Math.round(clampNum(vw * 0.27, 290, 520));
    const h = Math.round(clampNum(vh * 0.30, 210, 320));
    return clampWidgetRect(
      { x: Math.round((vw - w) / 2), y: Math.round(vh * 0.5 - h * 0.54), w, h },
      "clock",
      vw,
      vh,
    );
  }

  const calH = Math.round(wingH * 0.665);

  // Left Wing Upper: Giant Sculpted 3D Anniversary Calendar
  if (kind === "calendar") {
    return clampWidgetRect({ x: mx, y: startY, w: wingW, h: calH }, "calendar", vw, vh);
  }

  const favH = Math.round(wingH * 0.50);

  // Right Wing Upper: Enlarged Favorite Quick Apps (3x2)
  if (kind === "favapps" || widgetId === "folder:fav-apps") {
    return clampWidgetRect({ x: vw - mx - wingW, y: startY, w: wingW, h: favH }, "favapps", vw, vh);
  }

  // Right Wing Lower: Enlarged All Apps Live Preview Hub (4x2 + Launchpad)
  if (kind === "allapps" || widgetId === "folder:all-apps") {
    const allY = startY + favH + gap;
    const allH = Math.max(190, wingH - favH - gap);
    return clampWidgetRect({ x: vw - mx - wingW, y: allY, w: wingW, h: allH }, "allapps", vw, vh);
  }

  // Left Wing Lower: 3 Flush-Aligned Smart Collection Cards (Folders, Word, PDF)
  const smartY = startY + calH + gap;
  const smartH = Math.max(132, wingH - calH - gap);
  const smartW = Math.floor((wingW - gap * 2) / 3);
  const idx = Math.max(0, Number(index) || 0);
  if (idx < 3) {
    const extraW = idx === 2 ? wingW - smartW * 3 - gap * 2 : 0;
    return clampWidgetRect(
      { x: mx + idx * (smartW + gap), y: smartY, w: smartW + extraW, h: smartH },
      "folder",
      vw,
      vh,
    );
  }

  // Extra custom folders neatly stack above the lower row
  const extraIdx = idx - 3;
  return clampWidgetRect(
    {
      x: mx + (extraIdx % 3) * (smartW + gap),
      y: Math.max(startY, smartY - (smartH + gap) * (Math.floor(extraIdx / 3) + 1)),
      w: smartW,
      h: smartH,
    },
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
