import {
  buildCalendarGrid,
  classifyFileKind,
  computeUpcomingDays,
  formatIsoDate,
  getEventsForDate,
  renderFileTypeSvg,
  sanitizeIconDataUri,
} from "./desktop-core.mjs";
import {
  applyDragDelta,
  applyResizeDelta,
  resolveWidgetRect,
} from "./desktop-layout.mjs";
import {
  applyGlobalUiFont,
  buildChronoFilmstripHeaderHtml,
  buildChronoFilmstripHtml,
  buildFilmstripLayerHtml,
  computeLoveElapsed,
  isBrightAtmosphere,
  isChronoTemplate,
  normalizeDesktopTemplate,
  resolveClockFontStack,
  resolveFilmstripPaused,
  createFilmstripMotionClock,
  filmstripOffset,
} from "./desktop-filmstrip.mjs";
import { resolveLocale, t } from "./i18n.mjs";
import { MATERIAL_PRESETS, computeMaterialTokens } from "./theme-engine.mjs";

const EVENT_TAG_OPTIONS = [
  { icon: "💖", color: "#FB7185" },
  { icon: "🎂", color: "#F59E0B" },
  { icon: "📚", color: "#38BDF8" },
  { icon: "⭐", color: "#A78BFA" },
];

function esc(v) {
  return String(v ?? "")
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&#39;");
}

function applyDesktopTheme(rootEl, desktopMaterial, transparentInk = "light", desktopTemplate = "classic") {
  const tpl = normalizeDesktopTemplate(desktopTemplate);
  rootEl.dataset.template = tpl;
  const s = document.documentElement.style;

  if (isChronoTemplate(tpl)) {
    const isSilver = tpl === "chrono-silver";
    rootEl.dataset.material = tpl;
    rootEl.dataset.dark = isSilver ? "false" : "true";
    rootEl.dataset.ink = isSilver ? "dark" : "light";
    s.setProperty("--desk-text-shadow", "none");
    s.setProperty("--desk-blur", "20px");
    if (isSilver) {
      s.setProperty("--desk-ink-primary", "#16191F");
      s.setProperty("--desk-ink-body", "#242933");
      s.setProperty("--desk-ink-muted", "#5F6673");
      s.setProperty("--desk-well", "rgba(20, 24, 32, 0.045)");
      s.setProperty("--desk-cell-bg", "rgba(255, 255, 255, 0.72)");
      s.setProperty("--desk-modal-bg", "rgba(250, 251, 249, 0.97)");
      s.setProperty("--desk-modal-ink", "#16191F");
      s.setProperty("--desk-modal-muted", "#5F6673");
      s.setProperty("--desk-modal-well", "rgba(20, 24, 32, 0.045)");
      s.setProperty("--desk-modal-well-hover", "rgba(166, 120, 60, 0.13)");
      s.setProperty("--desk-outer-ring", "rgba(20, 24, 32, 0.14)");
      s.setProperty("--desk-rim", "rgba(255, 255, 255, 0.96)");
      s.setProperty("--desk-accent", "#A6783C");
    } else {
      s.setProperty("--desk-ink-primary", "#F4F2ED");
      s.setProperty("--desk-ink-body", "#E5E2DB");
      s.setProperty("--desk-ink-muted", "#949BA8");
      s.setProperty("--desk-well", "rgba(255, 255, 255, 0.045)");
      s.setProperty("--desk-cell-bg", "rgba(255, 255, 255, 0.05)");
      s.setProperty("--desk-modal-bg", "rgba(16, 20, 28, 0.96)");
      s.setProperty("--desk-modal-ink", "#F4F2ED");
      s.setProperty("--desk-modal-muted", "#949BA8");
      s.setProperty("--desk-modal-well", "rgba(255, 255, 255, 0.055)");
      s.setProperty("--desk-modal-well-hover", "rgba(222, 185, 130, 0.16)");
      s.setProperty("--desk-outer-ring", "rgba(222, 185, 130, 0.28)");
      s.setProperty("--desk-rim", "rgba(255, 255, 255, 0.16)");
      s.setProperty("--desk-accent", "#DEB982");
    }
    return;
  }

  const isTransparent = !desktopMaterial || desktopMaterial === "transparent";
  rootEl.dataset.material = isTransparent ? "transparent" : desktopMaterial;
  rootEl.dataset.ink = transparentInk === "dark" ? "dark" : "light";
  s.setProperty("--desk-accent", "#0A84FF");
  if (isTransparent) {
    const darkInk = transparentInk === "dark";
    rootEl.dataset.dark = darkInk ? "false" : "true";
    s.setProperty("--desk-bg", darkInk ? "rgba(255, 255, 255, 0.56)" : "rgba(15, 23, 42, 0.42)");
    s.setProperty("--desk-card-border", darkInk ? "rgba(255, 255, 255, 0.88)" : "rgba(255, 255, 255, 0.32)");
    s.setProperty("--desk-card-top-rim", darkInk ? "rgba(255, 255, 255, 0.96)" : "rgba(255, 255, 255, 0.52)");
    s.setProperty("--desk-card-hover-bg", darkInk ? "rgba(255, 255, 255, 0.68)" : "rgba(15, 23, 42, 0.52)");
    s.setProperty("--desk-card-hover-border", darkInk ? "rgba(15, 23, 42, 0.22)" : "rgba(255, 255, 255, 0.50)");
    s.setProperty(
      "--desk-card-shadow",
      darkInk
        ? "0 22px 46px rgba(30, 58, 138, 0.16), 0 6px 14px rgba(15, 23, 42, 0.10), inset 0 1.5px 0 var(--desk-card-top-rim)"
        : "0 24px 48px rgba(0, 0, 0, 0.40), 0 8px 18px rgba(0, 0, 0, 0.24), inset 0 1.5px 0 var(--desk-card-top-rim), inset 0 -1px 0 rgba(0, 0, 0, 0.18)",
    );
    s.setProperty("--desk-blur", "22px");
    s.setProperty("--desk-well", darkInk ? "rgba(255, 255, 255, 0.52)" : "rgba(255, 255, 255, 0.09)");
    s.setProperty("--desk-cell-bg", darkInk ? "rgba(255, 255, 255, 0.58)" : "rgba(255, 255, 255, 0.09)");
    s.setProperty("--desk-ink-primary", darkInk ? "#0F172A" : "#FFFFFF");
    s.setProperty("--desk-ink-body", darkInk ? "#1E293B" : "rgba(255, 255, 255, 0.95)");
    s.setProperty("--desk-ink-muted", darkInk ? "#334155" : "rgba(226, 232, 240, 0.82)");
    s.setProperty(
      "--desk-text-shadow",
      darkInk
        ? "0 1px 6px rgba(255, 255, 255, 0.85)"
        : "0 2px 10px rgba(0, 0, 0, 0.46), 0 1px 2px rgba(0, 0, 0, 0.38)",
    );
    s.setProperty("--desk-modal-bg", darkInk ? "rgba(248, 251, 255, 0.97)" : "rgba(15, 23, 42, 0.92)");
    s.setProperty("--desk-modal-ink", darkInk ? "#0F172A" : "#F8FAFC");
    s.setProperty("--desk-modal-muted", darkInk ? "#475569" : "#94A3B8");
    s.setProperty("--desk-modal-well", darkInk ? "rgba(15, 23, 42, 0.06)" : "rgba(255, 255, 255, 0.07)");
    s.setProperty("--desk-modal-well-hover", darkInk ? "rgba(15, 23, 42, 0.11)" : "rgba(56, 189, 248, 0.18)");
    s.setProperty("--desk-outer-ring", darkInk ? "rgba(15, 23, 42, 0.12)" : "rgba(255, 255, 255, 0.22)");
    s.setProperty("--desk-rim", darkInk ? "rgba(255, 255, 255, 0.90)" : "rgba(255, 255, 255, 0.24)");
    return;
  }

  const preset = MATERIAL_PRESETS[desktopMaterial] || MATERIAL_PRESETS.pearl;
  const tokens = computeMaterialTokens(
    { material: preset.id, tintHex: preset.defaultHex, opacity: preset.defaultOpacity },
    false,
  );
  const dark = !tokens.isLightSurface;
  rootEl.dataset.dark = dark ? "true" : "false";
  s.setProperty("--desk-text-shadow", "none");
  s.setProperty("--desk-blur", "24px");

  if (dark) {
    s.setProperty("--desk-bg", preset.id === "obsidian" ? "rgba(10, 13, 20, 0.86)" : "rgba(18, 24, 36, 0.68)");
    s.setProperty("--desk-card-border", "rgba(255, 255, 255, 0.18)");
    s.setProperty("--desk-card-top-rim", "rgba(255, 255, 255, 0.28)");
    s.setProperty("--desk-card-hover-bg", "rgba(24, 32, 48, 0.80)");
    s.setProperty("--desk-card-hover-border", "rgba(255, 255, 255, 0.30)");
    s.setProperty("--desk-card-shadow", "0 22px 48px rgba(0, 0, 0, 0.36), inset 0 1px 0 rgba(255, 255, 255, 0.24)");
    s.setProperty("--desk-well", "rgba(255, 255, 255, 0.08)");
    s.setProperty("--desk-cell-bg", "rgba(255, 255, 255, 0.08)");
    s.setProperty("--desk-ink-primary", "#F8FAFC");
    s.setProperty("--desk-ink-body", "#E2E8F0");
    s.setProperty("--desk-ink-muted", "#94A3B8");
    s.setProperty("--desk-modal-bg", "rgba(16, 22, 34, 0.94)");
    s.setProperty("--desk-modal-ink", "#F8FAFC");
    s.setProperty("--desk-modal-muted", "#94A3B8");
    s.setProperty("--desk-modal-well", "rgba(255, 255, 255, 0.08)");
    s.setProperty("--desk-modal-well-hover", "rgba(255, 255, 255, 0.14)");
    s.setProperty("--desk-outer-ring", "rgba(255, 255, 255, 0.14)");
    s.setProperty("--desk-rim", "rgba(255, 255, 255, 0.20)");
  } else {
    s.setProperty("--desk-bg", "rgba(246, 249, 253, 0.72)");
    s.setProperty("--desk-card-border", "rgba(255, 255, 255, 0.76)");
    s.setProperty("--desk-card-top-rim", "rgba(255, 255, 255, 0.96)");
    s.setProperty("--desk-card-hover-bg", "rgba(246, 249, 253, 0.84)");
    s.setProperty("--desk-card-hover-border", "rgba(15, 23, 42, 0.18)");
    s.setProperty("--desk-card-shadow", "0 20px 44px rgba(15, 23, 42, 0.18), inset 0 1px 0 rgba(255, 255, 255, 0.95)");
    s.setProperty("--desk-well", "rgba(15, 23, 42, 0.055)");
    s.setProperty("--desk-cell-bg", "rgba(255, 255, 255, 0.50)");
    s.setProperty("--desk-ink-primary", "#0F172A");
    s.setProperty("--desk-ink-body", "#1E293B");
    s.setProperty("--desk-ink-muted", "#475569");
    s.setProperty("--desk-modal-bg", "rgba(250, 252, 255, 0.94)");
    s.setProperty("--desk-modal-ink", "#0F172A");
    s.setProperty("--desk-modal-muted", "#475569");
    s.setProperty("--desk-modal-well", "rgba(15, 23, 42, 0.06)");
    s.setProperty("--desk-modal-well-hover", "rgba(15, 23, 42, 0.11)");
    s.setProperty("--desk-outer-ring", "rgba(15, 23, 42, 0.12)");
    s.setProperty("--desk-rim", "rgba(255, 255, 255, 0.85)");
  }
}

// Coordinates, labels and card order affect layout, not the source of folder entries.
export function desktopPreviewKey(f) {
  return JSON.stringify([f?.id || "", f?.kind || "", f?.path || ""]);
}
export function desktopChangedPreviewIds(previous, current) {
  const oldKeys = new Map(previous.map(f => [f.id, desktopPreviewKey(f)]));
  return new Set(current.filter(f => oldKeys.get(f.id) !== desktopPreviewKey(f)).map(f => f.id));
}
export function desktopLatestNavigation() {
  let generation = 0;
  return { begin() { const own = ++generation; return () => own === generation; }, cancel() { generation++; } };
}

export async function bootDesktopCanvas() {
  const rootEl = document.getElementById("desktop-root");
  const filmRootEl = document.getElementById("filmstrip-root");
  if (!rootEl) return;

  const state = {
    osLocale: navigator.language || "zh-CN",
    config: null,
    filmstripBaseUrl: "https://filmstrip.lumina.local/",
    isFullscreen: false,
    isDesktopOccluded: false,
    sessionInteractive: true,
    lastFilmstripSig: "",
    lastChronoFilmSig: "",

    folderPreviews: {},
    openFolderId: null,
    currentSubPath: null,
    openEntries: [],
    searchQuery: "",
    appPickerOpen: false,
    installedApps: [],
    eventModalOpen: false,
    eventDraftDate: formatIsoDate(new Date().getFullYear(), new Date().getMonth(), new Date().getDate()),
    eventDraftTitle: "",
    eventDraftIcon: "💖",
    eventDraftColor: "#FB7185",
    eventDraftRepeat: true,
    calYear: new Date().getFullYear(),
    calMonth: new Date().getMonth(),
    ctxMenu: null, // { x, y }
    fileCtxMenu: null, // { x, y, path, name, isDir }
    createModal: null, // { kind: "folder"|"docx"|"txt"|"xlsx"|"pptx", targetDir: string|null, draftName: string }
    toastText: "",
  };

  const navigation = desktopLatestNavigation();
  const previewVersions = new Map();
  let lastServerFolders = [];
  const invalidatedBootPreviewIds = new Set();
  let suppressNextClickUntil = 0;
  let toastTimer = null;

  function showToast(text) {
    state.toastText = text;
    if (toastTimer) clearTimeout(toastTimer);
    render();
    toastTimer = setTimeout(() => {
      toastTimer = null;
      state.toastText = "";
      render();
    }, 1700);
  }

  function getLocale() {
    return resolveLocale(state.config?.ui?.language || "auto", state.osLocale);
  }

  function getViewport() {
    return {
      w: Math.max(400, window.innerWidth || 1600),
      h: Math.max(320, window.innerHeight || 900),
    };
  }

  function formatClock() {
    const now = new Date();
    const hh = String(now.getHours()).padStart(2, "0");
    const mm = String(now.getMinutes()).padStart(2, "0");
    const locale = getLocale();
    const dateStr = now.toLocaleDateString(locale === "zh-CN" ? "zh-CN" : "en-US", {
      month: "long",
      day: "numeric",
      weekday: "long",
    });
    return { hh, mm, timeStr: `${hh}:${mm}`, dateStr };
  }

  let motionClock = createFilmstripMotionClock();
  let tracks = [];
  let motionRaf = 0, motionTimer = 0;
  let lastRaf = 0, lastPaint = 0, lastSample = 0;
  let rafPaints = 0, timerPaints = 0;

  function paintFilmstrip(now, source) {
    if (filmRootEl.dataset.paused === "true" || now - lastPaint < 2) return;
    lastPaint = now;
    const elapsed = motionClock.elapsed(now);
    const distance = motionClock.distance(now);
    for (const track of tracks) {
      if (!track.halfWidth) track.halfWidth = track.el.scrollWidth / 2;
      if (track.halfWidth > 10) {
        const x = filmstripOffset(track.halfWidth, track.duration, distance, track.direction, track.phase);
        track.el.style.transform = `translate3d(${x.toFixed(2)}px, 0, 0)`;
      }
    }
    if (source === "raf") rafPaints++; else timerPaints++;
    if (now - lastSample >= 5000) {
      // Local-only diagnostic counters, not photo URLs/content. These are transform updates,
      // not a claim about actual physical screen presents.
      void sendHost("filmstrip.motionSample", {
        rafHz: Math.round(rafPaints * 1000 / (now - lastSample)),
        fallbackHz: Math.round(timerPaints * 1000 / (now - lastSample)),
        elapsedMs: Math.round(elapsed),
        hidden: document.hidden === true,
        occluded: state.isDesktopOccluded,
        fullscreen: state.isFullscreen,
        tracks: tracks.length,
      });
      rafPaints = timerPaints = 0;
      lastSample = now;
    }
  }

  function stopFilmstripMotion() {
    motionClock.setRunning(performance.now(), false);
    if (motionRaf) cancelAnimationFrame(motionRaf);
    if (motionTimer) clearTimeout(motionTimer);
    motionRaf = motionTimer = 0;
  }

  function startFilmstripMotion() {
    if (filmRootEl.dataset.paused === "true" || tracks.length === 0 || motionRaf || motionTimer) return;
    const now = performance.now();
    motionClock.setRunning(now, true);
    lastRaf = lastPaint = lastSample = now;
    rafPaints = timerPaints = 0;
    const onFrame = (ts) => {
      motionRaf = 0;
      if (filmRootEl.dataset.paused === "true") return;
      lastRaf = ts;
      paintFilmstrip(ts, "raf");
      motionRaf = requestAnimationFrame(onFrame);
    };
    const onTimer = () => {
      motionTimer = 0;
      if (filmRootEl.dataset.paused === "true") return;
      const ts = performance.now();
      const rafStalled = ts - lastRaf > 30;
      if (rafStalled) paintFilmstrip(ts, "timer");
      // When WebView2 suspends rAF for an unfocused window, use an independent
      // high-rate wall-clock fallback. Normal foreground uses display VSync.
      motionTimer = setTimeout(onTimer, rafStalled ? 8 : 32);
    };
    motionRaf = requestAnimationFrame(onFrame);
    motionTimer = setTimeout(onTimer, 32);
  }

  function applyChronoImageAspect(img) {
    if (!img || !img.closest) return;
    const box = img.closest(".chrono-photo-box");
    if (!box || box.dataset.fitMode !== "natural") return;
    const nw = Number(img.naturalWidth) || 0;
    const nh = Number(img.naturalHeight) || 0;
    if (nw <= 0 || nh <= 0) return;
    const ratio = Math.max(0.62, Math.min(1.58, nw / nh));
    box.style.setProperty("--chrono-aspect", ratio.toFixed(4));
    for (const tr of tracks) tr.halfWidth = 0;
  }

  function syncFilmstripLayer() {
    if (!filmRootEl) return;
    const desk = state.config?.desktop || {};
    const tpl = normalizeDesktopTemplate(desk.template);
    const fsCfg = desk.filmstrip || null;

    if (isChronoTemplate(tpl)) {
      rootEl.dataset.filmActive = "false";
      rootEl.dataset.atmo = "default";
      if (state.lastFilmstripSig !== "off-chrono") {
        state.lastFilmstripSig = "off-chrono";
        filmRootEl.innerHTML = "";
      }

      const shouldPause =
        Boolean(fsCfg?.paused) ||
        !state.sessionInteractive ||
        (fsCfg?.pauseOnFullscreen !== false && state.isFullscreen);
      const pauseValue = shouldPause ? "true" : "false";
      if (filmRootEl.dataset.paused !== pauseValue) filmRootEl.dataset.paused = pauseValue;

      const chronoMount = document.getElementById("chrono-film-mount");
      if (!chronoMount) {
        stopFilmstripMotion();
        tracks = [];
        return;
      }
      chronoMount.dataset.paused = pauseValue;
      chronoMount.dataset.clockDriven = "true";

      const locale = getLocale();
      const fitMode = fsCfg?.fitMode === "portrait" ? "portrait" : "natural";
      const reverse = Boolean(fsCfg?.reverse);
      const chronoSig = JSON.stringify({
        fit: fitMode,
        rev: reverse,
        p: (fsCfg?.photos || []).map((x) => x?.fileName || x?.url || ""),
      });

      if (chronoSig !== state.lastChronoFilmSig || !chronoMount.querySelector(".chrono-film-track")) {
        state.lastChronoFilmSig = chronoSig;
        stopFilmstripMotion();
        motionClock = createFilmstripMotionClock();
        chronoMount.innerHTML = buildChronoFilmstripHtml(
          fsCfg || {},
          state.filmstripBaseUrl,
          locale,
          shouldPause,
        );
        tracks = Array.from(chronoMount.querySelectorAll(".film-track")).map((el) => {
          const direction = el.dataset.filmDir === "right" ? "right" : "left";
          return {
            el,
            direction,
            duration: Math.max(12, Number(el.dataset.filmDur) || 44),
            halfWidth: el.scrollWidth / 2,
            phase: direction === "right" ? 0.5 : 0,
          };
        });
        if (fitMode === "natural") {
          for (const img of chronoMount.querySelectorAll("img.chrono-photo-img")) {
            if (img.complete && img.naturalWidth > 0) applyChronoImageAspect(img);
          }
        }
      } else {
        const curBar = chronoMount.querySelector(".chrono-gate-bar");
        if (curBar) {
          curBar.outerHTML = buildChronoFilmstripHeaderHtml(fsCfg || {}, locale, shouldPause);
        }
      }

      motionClock.setRate(performance.now(), fsCfg?.speed);
      if (shouldPause) stopFilmstripMotion();
      else startFilmstripMotion();
      return;
    }

    state.lastChronoFilmSig = "";
    const isActive = Boolean(fsCfg?.enabled && Array.isArray(fsCfg.photos) && fsCfg.photos.length > 0);
    const activeAtmo = isActive ? (fsCfg?.atmosphere || "default") : "default";
    rootEl.dataset.filmActive = isActive ? "true" : "false";
    rootEl.dataset.atmo = activeAtmo;
    const shouldPause = resolveFilmstripPaused(fsCfg, {
      sessionInteractive: state.sessionInteractive,
      fullscreen: state.isFullscreen,
    });
    const pauseValue = shouldPause ? "true" : "false";
    if (filmRootEl.dataset.paused !== pauseValue) filmRootEl.dataset.paused = pauseValue;

    const sig = fsCfg?.enabled
      ? JSON.stringify({
          e: true,
          s: fsCfg.style || "C",
          a: fsCfg.atmosphere || "default",
          z: fsCfg.scale || 1,
          p: (fsCfg.photos || []).map((x) => x?.fileName || x?.url || ""),
        })
      : "off";

    if (sig !== state.lastFilmstripSig) {
      state.lastFilmstripSig = sig;
      // Keep track DOM and active-time clock through unrelated focus/occlusion events.
      stopFilmstripMotion();
      motionClock = createFilmstripMotionClock();
      filmRootEl.dataset.clockDriven = "true";
      filmRootEl.innerHTML = buildFilmstripLayerHtml(fsCfg ? { ...fsCfg, speed: 1 } : fsCfg, state.filmstripBaseUrl);
      tracks = Array.from(filmRootEl.querySelectorAll(".film-track")).map((el, idx) => {
        const direction = el.dataset.filmDir === "right" ? "right" : "left";
        return { el, direction, duration: Math.max(12, Number(el.dataset.filmDur) || 70),
          halfWidth: el.scrollWidth / 2, phase: direction === "right" ? 0.5 : idx * 0.03 };
      });
    }
    motionClock.setRate(performance.now(), fsCfg?.speed);
    if (shouldPause) stopFilmstripMotion();
    else startFilmstripMotion();
  }

  function renderEntryIcon(entry) {
    const kind = classifyFileKind(entry);
    if (kind === "archive" || kind === "folder") {
      return renderFileTypeSvg(kind, entry.name);
    }
    const safeUri = sanitizeIconDataUri(entry.iconDataUri);
    if (safeUri) {
      return `<img src="${esc(safeUri)}" alt="" draggable="false" />`;
    }
    return renderFileTypeSvg(kind, entry.name);
  }

  function rectStyle(rect, wingPivotX = null) {
    const pivot = wingPivotX !== null ? `--x:${rect.x}px;--wing-pivot-x:${wingPivotX}px;` : `--x:${rect.x}px;`;
    return `left:${rect.x}px;top:${rect.y}px;width:${rect.w}px;height:${rect.h}px;--w:${rect.w}px;--h:${rect.h}px;${pivot}`;
  }

  function getWingPivots() {
    const { w, h } = getViewport();
    const layoutMap = state.config?.desktop?.layout || {};
    const calRect = resolveWidgetRect("calendar", layoutMap.calendar || null, 0, w, h, "calendar");
    const favRect = resolveWidgetRect("favapps", layoutMap["folder:fav-apps"] || null, 0, w, h, "folder:fav-apps");
    return {
      leftPivotX: calRect.x + calRect.w,
      rightPivotX: favRect.x,
    };
  }

  function syncModalFocus() {
    const needsKeyboard = Boolean(state.openFolderId || state.eventModalOpen || state.createModal);
    sendHost("desktop.setInputFocus", { active: needsKeyboard });
  }

  function renderClockHtml() {
    if (state.config?.desktop?.showClock === false) return "";
    const { w, h } = getViewport();
    const desk = state.config?.desktop || {};
    const saved = desk.layout?.clock || null;
    const rect = resolveWidgetRect("clock", saved, 0, w, h, "clock");
    const { hh, mm, dateStr } = formatClock();
    const locale = getLocale();
    const clockStyle = desk.clockStyle || "liquid-glass";
    const clockFontStack = resolveClockFontStack(clockStyle, desk.clockFont || "");
    document.documentElement.style.setProperty("--lumina-clock-font", clockFontStack);

    const lt = desk.loveTimer;
    let loveHtml = "";
    if (lt?.enabled && lt.startIso) {
      const elapsed = computeLoveElapsed(lt.startIso, new Date(), locale);
      if (elapsed.valid) {
        const label = lt.label || t(locale, "loveTimerLabel");
        const suffix = t(locale, "loveDaySuffix");
        const rightSeg = lt.mode === "minimal" ? elapsed.sinceText : elapsed.hmsText;
        loveHtml = `
          <div class="clock-love-ribbon" id="clock-love-ribbon">
            <span class="love-main-seg">
              <span class="love-pulse-dot" aria-hidden="true"></span>
              <span>${esc(label)}</span>
              <span class="love-days-num" id="love-days-val">${elapsed.days}</span>
              <span>${esc(suffix)}</span>
            </span>
            <span class="love-hms-seg" id="love-hms-val">${esc(rightSeg)}</span>
          </div>
        `;
      }
    }

    const nearest = computeUpcomingDays(desk.importantDays || [], new Date()).find((e) => e.diffDays >= 0);
    const nearestPill = nearest
      ? `<div class="clock-anniv-pill">${esc(nearest.icon || "⭐")} ${esc(nearest.title)} · ${esc(
          nearest.diffDays === 0 ? t(locale, "importantToday") : t(locale, "importantDaysLeft", { n: nearest.diffDays }),
        )}</div>`
      : "";
    return `
      <section
        class="desktop-widget clock-card clock-3d"
        data-widget-kind="clock"
        data-widget-id="clock"
        data-wing="center"
        data-clock-style="${esc(clockStyle)}"
        style="${rectStyle(rect)}"
        aria-label="Clock"
      >
        <div id="clock-time-val" class="clock-time"><span id="clock-hh-val">${hh}</span><span class="clock-colon">:</span><span id="clock-mm-val">${mm}</span></div>
        <div id="clock-date-val" class="clock-date-pill">${esc(dateStr)}</div>
        ${loveHtml}
        ${nearestPill}
        <div class="widget-resize-handle" data-resize="true" aria-hidden="true"></div>
      </section>
    `;
  }

  function renderCalendarHtml() {
    if (state.config?.desktop?.showCalendar === false) return "";
    const { w, h } = getViewport();
    const saved = state.config?.desktop?.layout?.calendar || null;
    const rect = resolveWidgetRect("calendar", saved, 0, w, h, "calendar");
    const { leftPivotX } = getWingPivots();
    const locale = getLocale();
    const importantDays = state.config?.desktop?.importantDays || [];
    const grid = buildCalendarGrid(state.calYear, state.calMonth, new Date());
    const upcoming = computeUpcomingDays(importantDays, new Date()).slice(0, 3);

    const dows =
      locale === "zh-CN"
        ? ["一", "二", "三", "四", "五", "六", "日"]
        : ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];
    const monthTitle =
      locale === "zh-CN"
        ? `${grid.year}年 ${grid.monthIndex + 1}月`
        : new Date(grid.year, grid.monthIndex, 1).toLocaleDateString("en-US", {
            month: "long",
            year: "numeric",
          });

    const upcomingHtml =
      upcoming.length === 0
        ? ""
        : `<div class="cal-events-box">
            ${upcoming
              .map((ev) => {
                const badge =
                  ev.diffDays === 0
                    ? t(locale, "importantToday")
                    : ev.diffDays > 0
                      ? t(locale, "importantDaysLeft", { n: ev.diffDays })
                      : t(locale, "importantDaysAgo", { n: Math.abs(ev.diffDays) });
                return `
                  <div class="cal-event-chip">
                    <span class="cal-event-left">
                      <span class="cal-event-ico">${esc(ev.icon || "⭐")}</span>
                      <span class="cal-event-title">${esc(ev.title)}</span>
                    </span>
                    <span class="cal-event-right">
                      <span class="cal-event-badge" style="--ev-color:${esc(ev.color || "#FB7185")}">${esc(badge)}</span>
                      <button type="button" class="cal-event-del" data-act="delete-event" data-ev-id="${esc(ev.id)}" title="Delete">×</button>
                    </span>
                  </div>
                `;
              })
              .join("")}
          </div>`;

    return `
      <section
        class="desktop-widget bento-3d calendar-card"
        data-widget-kind="calendar"
        data-widget-id="calendar"
        data-wing="left"
        style="${rectStyle(rect, leftPivotX)}"
        aria-label="Calendar"
      >
        <div class="cal-head">
          <span class="cal-month">${esc(monthTitle)}</span>
          <div class="cal-nav">
            <button type="button" class="cal-btn" data-act="cal-prev" aria-label="Previous month">‹</button>
            <button type="button" class="cal-btn" data-act="cal-today">${esc(t(locale, "desktopToday"))}</button>
            <button type="button" class="cal-btn" data-act="cal-next" aria-label="Next month">›</button>
            <button type="button" class="cal-btn cal-btn-add" data-act="open-event-modal">${esc(t(locale, "addImportantDay"))}</button>
          </div>
        </div>
        <div class="cal-grid">
          ${dows.map((d, idx) => `<div class="cal-dow" data-weekend="${idx >= 5}">${d}</div>`).join("")}
          ${grid.cells
            .map((c) => {
              const iso = formatIsoDate(c.year, c.month, c.day);
              const evs = getEventsForDate(importantDays, c.year, c.month, c.day);
              const tip = evs.map((e) => `${e.icon || "⭐"} ${e.title}`).join(" · ");
              const dotColor = evs[0]?.color || "#FB7185";
              return `
                <button
                  type="button"
                  class="cal-cell"
                  data-act="pick-cal-date"
                  data-date="${iso}"
                  data-muted="${!c.inMonth}"
                  data-weekend="${c.isWeekend}"
                  data-today="${c.isToday}"
                  data-has-event="${evs.length > 0}"
                  title="${esc(tip)}"
                >
                  <span>${c.day}</span>
                  ${evs.length > 0 ? `<span class="cal-ev-dot" style="background:${esc(dotColor)}"></span>` : ""}
                </button>
              `;
            })
            .join("")}
        </div>
        ${upcomingHtml}
        <div class="widget-resize-handle" data-resize="true" aria-hidden="true"></div>
      </section>
    `;
  }

  function renderFolderCardsHtml() {
    const locale = getLocale();
    const { w, h } = getViewport();
    const folders = state.config?.desktop?.folders || [];
    const layoutMap = state.config?.desktop?.layout || {};
    const { leftPivotX, rightPivotX } = getWingPivots();
    let bottomLeftIdx = 0;

    return folders
      .map((f) => {
        const widgetId = `folder:${f.id}`;
        const isFav = f.kind === "fav-apps";
        const isAll = f.kind === "all-apps";
        const isSmart = f.kind === "smart-folders" || f.kind === "smart-word" || f.kind === "smart-pdf";
        const layoutKind = isFav ? "favapps" : isAll ? "allapps" : "folder";
        const slotIdx = isFav || isAll ? 0 : bottomLeftIdx++;
        const saved = layoutMap[widgetId] || f.rect || null;
        const rect = resolveWidgetRect(layoutKind, saved, slotIdx, w, h, widgetId);
        const wing = isFav || isAll ? "right" : "left";
        const pivotX = wing === "left" ? leftPivotX : rightPivotX;

        // Right Wing Upper: Direct 3x2 Favorite Apps Launcher Card (zero subtitle/count clutter)
        if (isFav) {
          const apps = Array.isArray(f.apps) ? f.apps : [];
          return `
            <section
              class="desktop-widget bento-3d fav-apps-card"
              data-widget-kind="favapps"
              data-widget-id="${esc(widgetId)}"
              data-wing="${wing}"
              style="${rectStyle(rect, pivotX)}"
            >
              <div class="fav-head">
                <span class="wing-card-title">${esc(f.title || t(locale, "favAppsTitle"))}</span>
                <button type="button" class="cal-btn" data-act="open-folder" data-id="${esc(f.id)}" title="${esc(t(locale, "desktopAddApp"))}">+</button>
              </div>
              <div class="fav-grid">
                ${apps
                  .slice(0, 6)
                  .map(
                    (app) => `
                      <button type="button" class="fav-app-tile" data-act="launch-fav-app" data-path="${esc(app.targetPath)}" title="${esc(app.name)}">
                        <span class="fav-app-ico">${renderEntryIcon({ name: app.name, isDirectory: false, isApp: true, iconDataUri: app.iconDataUri })}</span>
                        <span class="fav-app-name">${esc(app.name)}</span>
                      </button>
                    `,
                  )
                  .join("")}
              </div>
              <div class="widget-resize-handle" data-resize="true" aria-hidden="true"></div>
            </section>
          `;
        }

        // Right Wing Lower: Enlarged Live 4x2 Genuine All Apps Hub (zero subtitle/count clutter)
        if (isAll) {
          const previewApps = (state.folderPreviews[f.id] || []).slice(0, 8);
          return `
            <section
              class="desktop-widget bento-3d all-apps-card"
              data-widget-kind="allapps"
              data-widget-id="${esc(widgetId)}"
              data-wing="${wing}"
              data-act="open-folder"
              data-id="${esc(f.id)}"
              style="${rectStyle(rect, pivotX)}"
            >
              <div class="fav-head">
                <span class="wing-card-title">${esc(f.title || t(locale, "allAppsTitle"))}</span>
                <button type="button" class="cal-btn cal-btn-add" data-act="open-folder" data-id="${esc(f.id)}">${esc(t(locale, "allAppsOpenAll"))} ›</button>
              </div>
              <div class="all-apps-mini-grid">
                ${previewApps
                  .map(
                    (app) => `
                      <button type="button" class="fav-app-tile all-mini-tile" data-act="launch-fav-app" data-path="${esc(app.fullPath)}" title="${esc(app.name)}">
                        <span class="fav-app-ico all-mini-ico">${renderEntryIcon({ ...app, isApp: true })}</span>
                        <span class="fav-app-name">${esc(app.name)}</span>
                      </button>
                    `,
                  )
                  .join("")}
              </div>
              <div class="widget-resize-handle" data-resize="true" aria-hidden="true"></div>
            </section>
          `;
        }

        // Left Wing Lower: 3 Clean Sculpted Smart Collection Cards (Big Hero Icon + Title ONLY — ZERO item count!)
        if (isSmart) {
          const heroSvg =
            f.kind === "smart-word"
              ? renderFileTypeSvg("word-hero", "a.docx")
              : f.kind === "smart-pdf"
                ? renderFileTypeSvg("pdf-hero", "a.pdf")
                : renderFileTypeSvg("folder", "");
          return `
            <div
              role="button"
              tabindex="0"
              class="desktop-widget bento-3d smart-hero-card"
              data-widget-kind="${layoutKind}"
              data-widget-id="${esc(widgetId)}"
              data-wing="${wing}"
              data-act="open-folder"
              data-id="${esc(f.id)}"
              style="${rectStyle(rect, pivotX)}"
            >
              <div class="smart-hero-icon">${heroSvg}</div>
              <div class="smart-hero-title">${esc(f.title)}</div>
              <div class="widget-resize-handle" data-resize="true" aria-hidden="true"></div>
            </div>
          `;
        }

        // Extra user-added custom folders / app groups (clean title only)
        const previewItems =
          f.kind === "apps"
            ? (f.apps || []).map((a) => ({
                name: a.name,
                isDirectory: false,
                isApp: true,
                iconDataUri: a.iconDataUri || "",
              }))
            : state.folderPreviews[f.id] || [];
        const top4 = previewItems.slice(0, 4);
        const cells = [];
        for (let i = 0; i < 4; i++) {
          const item = top4[i];
          const content = item ? renderEntryIcon(item) : i === 0 && top4.length === 0 ? renderFileTypeSvg("folder", "") : "";
          cells.push(`<div class="folder-mini-cell">${content}</div>`);
        }

        return `
          <div
            role="button"
            tabindex="0"
            class="desktop-widget bento-3d large-folder-card"
            data-widget-kind="${layoutKind}"
            data-widget-id="${esc(widgetId)}"
            data-wing="${wing}"
            data-act="open-folder"
            data-id="${esc(f.id)}"
            style="${rectStyle(rect, pivotX)}"
          >
            <div class="folder-preview-box">${cells.join("")}</div>
            <div class="folder-meta">
              <span class="folder-title">${esc(f.title)}</span>
            </div>
            <div class="widget-resize-handle" data-resize="true" aria-hidden="true"></div>
          </div>
        `;
      })
      .join("");
  }

  function renderEventModalHtml(locale) {
    if (!state.eventModalOpen) return "";
    return `
      <div class="folder-backdrop" data-act="close-modals">
        <div class="folder-modal event-sheet" data-stop="true">
          <div class="modal-header">
            <span class="modal-title">${esc(t(locale, "importantDaysHeading"))}</span>
            <button type="button" class="modal-pill-btn" data-act="close-modals">×</button>
          </div>
          <input
            id="event-title-input"
            type="text"
            class="modal-search"
            value="${esc(state.eventDraftTitle)}"
            placeholder="${esc(t(locale, "importantTitlePlaceholder"))}"
          />
          <div class="event-form-row">
            <input id="event-date-input" type="date" class="modal-search" value="${esc(state.eventDraftDate)}" />
            <label class="event-repeat-chk">
              <input id="event-repeat-input" type="checkbox" ${state.eventDraftRepeat ? "checked" : ""} />
              <span>${esc(t(locale, "importantRepeatAnnual"))}</span>
            </label>
          </div>
          <div class="event-tag-row">
            ${EVENT_TAG_OPTIONS.map(
              (opt) => `
                <button
                  type="button"
                  class="event-tag-btn"
                  data-act="pick-event-tag"
                  data-icon="${opt.icon}"
                  data-color="${opt.color}"
                  aria-pressed="${state.eventDraftIcon === opt.icon ? "true" : "false"}"
                >${opt.icon}</button>
              `,
            ).join("")}
          </div>
          <div class="modal-actions" style="justify-content:flex-end">
            <button type="button" class="modal-pill-btn" data-act="close-modals">${esc(t(locale, "cancelLabel"))}</button>
            <button type="button" class="modal-pill-btn modal-pill-primary" data-act="save-event">${esc(t(locale, "saveLabel"))}</button>
          </div>
        </div>
      </div>
    `;
  }

  function buildAppPickerItemsHtml(locale) {
    const q = state.searchQuery.trim().toLowerCase();
    const apps = state.installedApps.filter((a) => !q || a.name.toLowerCase().includes(q));
    if (apps.length === 0) {
      return `<div class="modal-empty">${esc(t(locale, "notifNoMatch"))}</div>`;
    }
    return apps
      .map(
        (app, idx) => `
          <button type="button" class="folder-entry-btn" data-act="pick-installed-app" data-path="${esc(app.targetPath)}" data-name="${esc(app.name)}" data-idx="${idx}">
            <div class="entry-icon-wrap">${renderEntryIcon({ name: app.name, isDirectory: false, iconDataUri: app.iconDataUri })}</div>
            <span class="entry-label">${esc(app.name)}</span>
          </button>
        `,
      )
      .join("");
  }

  function buildFolderEntriesHtml(folder, locale) {
    const q = state.searchQuery.trim().toLowerCase();
    const isEditableAppGroup = folder.kind === "apps" || folder.kind === "fav-apps";
    const isRealFilesystem = !isEditableAppGroup && folder.kind !== "all-apps";
    const rawItems = isEditableAppGroup
      ? (folder.apps || []).map((a) => ({
          name: a.name,
          fullPath: a.targetPath,
          isDirectory: false,
          iconDataUri: a.iconDataUri || "",
        }))
      : state.openEntries;
    const items = q ? rawItems.filter((it) => it.name.toLowerCase().includes(q)) : rawItems;
    if (items.length === 0) {
      return `<div class="modal-empty">${esc(t(locale, "desktopEmptyFolder"))}</div>`;
    }
    const dragTip = isRealFilesystem ? t(locale, "desktopFileDragTip") : "";
    return items
      .map(
        (entry, idx) => `
          <button
            type="button"
            class="folder-entry-btn"
            draggable="false"
            data-act="${entry.isDirectory ? "enter-subdir" : "open-entry"}"
            data-path="${esc(entry.fullPath)}"
            data-name="${esc(entry.name)}"
            data-isdir="${entry.isDirectory ? "true" : "false"}"
            data-draggable-file="${isRealFilesystem ? "true" : "false"}"
            data-index="${idx}"
            ${dragTip ? `title="${esc(dragTip)}"` : ""}
          >
            ${isEditableAppGroup ? `<span class="entry-remove-dot" data-act="remove-app-from-group" data-path="${esc(entry.fullPath)}">×</span>` : ""}
            <div class="entry-icon-wrap">${renderEntryIcon(entry)}</div>
            <span class="entry-label">${esc(entry.name)}</span>
          </button>
        `,
      )
      .join("");
  }

  function getCreateMeta(kind, locale) {
    const map = {
      folder: { titleKey: "desktopNewFolderItem", defZh: "新建文件夹", defEn: "New Folder" },
      docx: { titleKey: "desktopNewWordItem", defZh: "新建 Word 文档", defEn: "New Document" },
      txt: { titleKey: "desktopNewTextItem", defZh: "新建文本文档", defEn: "New Text File" },
      xlsx: { titleKey: "desktopNewExcelItem", defZh: "新建 Excel 表格", defEn: "New Workbook" },
      pptx: { titleKey: "desktopNewPptItem", defZh: "新建 PPT 演示", defEn: "New Presentation" },
    };
    const cfg = map[kind] || map.folder;
    return {
      title: t(locale, cfg.titleKey),
      defaultName: locale === "zh-CN" ? cfg.defZh : cfg.defEn,
    };
  }

  function renderCreateModalHtml(locale) {
    if (!state.createModal) return "";
    const meta = getCreateMeta(state.createModal.kind, locale);
    return `
      <div class="folder-backdrop" data-act="close-create-modal">
        <div class="folder-modal event-sheet" data-stop="true">
          <div class="modal-header">
            <span class="modal-title">${esc(meta.title)}</span>
            <button type="button" class="modal-pill-btn" data-act="close-create-modal">×</button>
          </div>
          <input
            id="create-item-input"
            type="text"
            class="modal-search"
            value="${esc(state.createModal.draftName)}"
            placeholder="${esc(t(locale, "desktopNewNamePlaceholder"))}"
          />
          <div class="modal-actions" style="justify-content:flex-end">
            <button type="button" class="modal-pill-btn" data-act="close-create-modal">${esc(t(locale, "cancelLabel"))}</button>
            <button type="button" class="modal-pill-btn" data-act="confirm-create" data-open="false">${esc(t(locale, "desktopCreateBtn"))}</button>
            <button type="button" class="modal-pill-btn modal-pill-primary" data-act="confirm-create" data-open="true">${esc(t(locale, "desktopCreateAndOpenBtn"))}</button>
          </div>
        </div>
      </div>
    `;
  }

  function renderExpandedModalHtml() {
    const locale = getLocale();
    if (state.createModal) return renderCreateModalHtml(locale);
    if (state.eventModalOpen) return renderEventModalHtml(locale);
    if (!state.openFolderId) return "";
    const folder = (state.config?.desktop?.folders || []).find((f) => f.id === state.openFolderId);
    if (!folder) return "";

    if (state.appPickerOpen) {
      return `
        <div class="folder-backdrop" data-act="close-modals">
          <div class="folder-modal" data-stop="true">
            <div class="modal-header">
              <div class="modal-title-group">
                <button type="button" class="modal-pill-btn" data-act="close-app-picker">← ${esc(t(locale, "desktopBackUp"))}</button>
                <span class="modal-title">${esc(t(locale, "desktopAddApp"))}</span>
              </div>
              <button type="button" class="modal-pill-btn" data-act="close-modals">×</button>
            </div>
            <input id="folder-search-input" type="text" class="modal-search" value="${esc(state.searchQuery)}" placeholder="${esc(t(locale, "desktopSearchFiles"))}" />
            <div id="modal-items-grid" class="modal-items-grid">
              ${buildAppPickerItemsHtml(locale)}
            </div>
          </div>
        </div>
      `;
    }

    const isDir = folder.kind === "directory";
    const isEditableAppGroup = folder.kind === "apps" || folder.kind === "fav-apps";
    const isRealFilesystem = !isEditableAppGroup && folder.kind !== "all-apps";
    const canGoUp = Boolean(state.currentSubPath && (!isDir || state.currentSubPath !== folder.path));

    return `
      <div id="folder-backdrop" class="folder-backdrop" data-act="close-modals">
        <div class="folder-modal" data-stop="true">
          <div class="modal-header">
            <div class="modal-title-group">
              ${canGoUp ? `<button type="button" class="modal-pill-btn" data-act="dir-up">← ${esc(t(locale, "desktopBackUp"))}</button>` : ""}
              <div>
                <div class="modal-title">${esc(folder.title)}</div>
                ${state.currentSubPath ? `<div class="modal-subpath">${esc(state.currentSubPath)}</div>` : ""}
              </div>
            </div>
            <div class="modal-actions">
              ${isDir || state.currentSubPath || folder.kind === "smart-folders" || folder.kind === "smart-word"
                ? `<button type="button" class="modal-pill-btn" data-act="folder-new-item" data-kind="${folder.kind === "smart-word" ? "docx" : "folder"}">+ ${esc(t(locale, folder.kind === "smart-word" ? "desktopNewWordItem" : "desktopNewFolderItem"))}</button>`
                : ""}
              ${isDir || state.currentSubPath
                ? `<button type="button" class="modal-pill-btn" data-act="open-in-explorer">${esc(t(locale, "desktopOpenInExplorer"))}</button>`
                : isEditableAppGroup
                  ? `<button type="button" class="modal-pill-btn" data-act="open-app-picker">+ ${esc(t(locale, "desktopAddApp"))}</button>`
                  : ""}
              <button type="button" class="modal-pill-btn" data-act="close-modals">×</button>
            </div>
          </div>
          <input id="folder-search-input" type="text" class="modal-search" value="${esc(state.searchQuery)}" placeholder="${esc(t(locale, "desktopSearchFiles"))}" />
          ${isRealFilesystem ? `<div class="modal-drag-hint">✦ ${esc(t(locale, "desktopFileDragBar"))}</div>` : ""}
          <div id="modal-items-grid" class="modal-items-grid">
            ${buildFolderEntriesHtml(folder, locale)}
          </div>
        </div>
      </div>
    `;
  }

  function renderChronoDeckHtml() {
    const locale = getLocale();
    const desk = state.config?.desktop || {};
    const folders = desk.folders || [];
    const showCal = desk.showCalendar !== false;
    const showClock = desk.showClock !== false;

    const favFolder = folders.find((f) => f.kind === "fav-apps") || null;
    const allFolder = folders.find((f) => f.kind === "all-apps") || null;
    const collectionFolders = folders.filter((f) => f.kind !== "fav-apps" && f.kind !== "all-apps");

    // 1. Left Column: Calendar
    let calColumnHtml = "";
    if (showCal) {
      const importantDays = desk.importantDays || [];
      const grid = buildCalendarGrid(state.calYear, state.calMonth, new Date());
      const upcoming = computeUpcomingDays(importantDays, new Date()).slice(0, 3);
      const dows =
        locale === "zh-CN"
          ? ["一", "二", "三", "四", "五", "六", "日"]
          : ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];
      const monthTitle =
        locale === "zh-CN"
          ? `${grid.year}年${grid.monthIndex + 1}月`
          : new Date(grid.year, grid.monthIndex, 1).toLocaleDateString("en-US", {
              month: "long",
              year: "numeric",
            });
      const upcomingHtml =
        upcoming.length === 0
          ? ""
          : `<div class="chrono-cal-events">
              ${upcoming
                .map((ev) => {
                  const badge =
                    ev.diffDays === 0
                      ? t(locale, "importantToday")
                      : ev.diffDays > 0
                        ? t(locale, "importantDaysLeft", { n: ev.diffDays })
                        : t(locale, "importantDaysAgo", { n: Math.abs(ev.diffDays) });
                  return `
                    <div class="chrono-ev-chip">
                      <span class="cal-event-left">
                        <span class="cal-event-ico">${esc(ev.icon || "⭐")}</span>
                        <span class="cal-event-title">${esc(ev.title)}</span>
                      </span>
                      <span class="cal-event-right">
                        <span class="cal-event-badge" style="--ev-color:${esc(ev.color || "#E83E5C")}">${esc(badge)}</span>
                        <button type="button" class="cal-event-del" data-act="delete-event" data-ev-id="${esc(ev.id)}" title="Delete">×</button>
                      </span>
                    </div>
                  `;
                })
                .join("")}
            </div>`;

      calColumnHtml = `
        <section class="chrono-panel chrono-cal-panel" aria-label="Calendar">
          <div class="chrono-cal-head">
            <span class="chrono-panel-title">${esc(monthTitle)}</span>
            <div class="chrono-cal-actions">
              <div class="chrono-cal-nav-group">
                <button type="button" class="chrono-cal-nav-btn" data-act="cal-prev" aria-label="Previous month">‹</button>
                <button type="button" class="chrono-cal-nav-btn chrono-cal-today" data-act="cal-today">${esc(t(locale, "desktopToday"))}</button>
                <button type="button" class="chrono-cal-nav-btn" data-act="cal-next" aria-label="Next month">›</button>
              </div>
              <button type="button" class="chrono-brass-btn" data-act="open-event-modal">${esc(t(locale, "addImportantDay"))}</button>
            </div>
          </div>
          <div class="chrono-cal-grid">
            ${dows.map((d, idx) => `<div class="chrono-cal-dow" data-weekend="${idx >= 5}">${d}</div>`).join("")}
            ${grid.cells
              .map((c) => {
                const iso = formatIsoDate(c.year, c.month, c.day);
                const evs = getEventsForDate(importantDays, c.year, c.month, c.day);
                const tip = evs.map((e) => `${e.icon || "⭐"} ${e.title}`).join(" · ");
                const dotColor = evs[0]?.color || "";
                return `
                  <button
                    type="button"
                    class="chrono-cal-cell"
                    data-act="pick-cal-date"
                    data-date="${iso}"
                    data-muted="${!c.inMonth}"
                    data-weekend="${c.isWeekend}"
                    data-today="${c.isToday}"
                    data-has-event="${evs.length > 0}"
                    title="${esc(tip)}"
                  >
                    <span>${c.day}</span>
                    ${evs.length > 0 ? `<span class="chrono-cal-dot" ${dotColor ? `style="background:${esc(dotColor)}"` : ""}></span>` : ""}
                  </button>
                `;
              })
              .join("")}
          </div>
          ${upcomingHtml}
        </section>
      `;
    }

    // 2. Center Column: Sculpted Clock + Love Timer + Smart Collections & Custom Folders
    let clockHtml = "";
    if (showClock) {
      const { hh, mm, dateStr } = formatClock();
      const customFont = String(desk.clockFont || "").trim();
      const clockFontStack = customFont
        ? resolveClockFontStack("liquid-glass", customFont)
        : '"Bahnschrift", "Segoe UI Variable Display", "DIN Alternate", sans-serif';
      document.documentElement.style.setProperty("--lumina-clock-font", clockFontStack);

      const secPct = ((new Date().getSeconds() / 59) * 100).toFixed(2);
      const lt = desk.loveTimer;
      let loveHtml = "";
      if (lt?.enabled && lt.startIso) {
        const elapsed = computeLoveElapsed(lt.startIso, new Date(), locale);
        if (elapsed.valid) {
          const label = lt.label || t(locale, "loveTimerLabel");
          const suffix = t(locale, "loveDaySuffix");
          const rightSeg = lt.mode === "minimal" ? elapsed.sinceText : elapsed.hmsText;
          loveHtml = `
            <div class="chrono-love-pill" id="clock-love-ribbon">
              <span class="chrono-love-dot" aria-hidden="true"></span>
              <span class="chrono-love-main">
                <span>${esc(label)}</span>
                <strong class="chrono-love-days" id="love-days-val">${elapsed.days}</strong>
                <span>${esc(suffix)}</span>
              </span>
              <span class="chrono-love-sep" aria-hidden="true"></span>
              <span class="chrono-love-hms" id="love-hms-val">${esc(rightSeg)}</span>
            </div>
          `;
        }
      }
      const nearest = computeUpcomingDays(desk.importantDays || [], new Date()).find((e) => e.diffDays >= 0);
      const nearestHtml = nearest
        ? `<div class="chrono-anniv-pill">${esc(nearest.icon || "⭐")} ${esc(nearest.title)} · ${esc(
            nearest.diffDays === 0 ? t(locale, "importantToday") : t(locale, "importantDaysLeft", { n: nearest.diffDays }),
          )}</div>`
        : "";

      clockHtml = `
        <section class="chrono-panel chrono-clock-panel" aria-label="Clock">
          <div class="chrono-clock-hero">
            <div id="clock-time-val" class="chrono-clock-digits">
              <span id="clock-hh-val">${hh}</span><span class="chrono-clock-colon">:</span><span id="clock-mm-val">${mm}</span>
            </div>
            <div id="clock-date-val" class="chrono-clock-date">${esc(dateStr)}</div>
          </div>
          <div class="chrono-sec-rail" aria-hidden="true">
            <div id="chrono-sec-bar" class="chrono-sec-fill" style="width:${secPct}%"></div>
          </div>
          ${loveHtml}
          ${nearestHtml}
        </section>
      `;
    }

    const collectionCardsHtml = collectionFolders
      .map((f) => {
        const isSmart = f.kind === "smart-folders" || f.kind === "smart-word" || f.kind === "smart-pdf";
        if (isSmart) {
          const heroSvg =
            f.kind === "smart-word"
              ? renderFileTypeSvg("word-hero", "a.docx")
              : f.kind === "smart-pdf"
                ? renderFileTypeSvg("pdf-hero", "a.pdf")
                : renderFileTypeSvg("folder", "");
          return `
            <button type="button" class="chrono-panel chrono-drawer-card" data-act="open-folder" data-id="${esc(f.id)}">
              <span class="chrono-drawer-icon">${heroSvg}</span>
              <span class="chrono-drawer-title">${esc(f.title)}</span>
            </button>
          `;
        }
        const previewItems =
          f.kind === "apps"
            ? (f.apps || []).map((a) => ({
                name: a.name,
                isDirectory: false,
                isApp: true,
                iconDataUri: a.iconDataUri || "",
              }))
            : state.folderPreviews[f.id] || [];
        const firstItem = previewItems[0];
        const ico = firstItem ? renderEntryIcon(firstItem) : renderFileTypeSvg("folder", "");
        return `
          <button type="button" class="chrono-panel chrono-drawer-card" data-act="open-folder" data-id="${esc(f.id)}">
            <span class="chrono-drawer-icon">${ico}</span>
            <span class="chrono-drawer-title">${esc(f.title)}</span>
          </button>
        `;
      })
      .join("");

    const centerColHtml = `
      <div class="chrono-col chrono-col-center">
        ${clockHtml}
        ${collectionFolders.length > 0 ? `<div class="chrono-collections-grid" data-dense="${collectionFolders.length > 3 ? "true" : "false"}">${collectionCardsHtml}</div>` : ""}
      </div>
    `;

    // 3. Right Column: Favorite Apps (3x2) + All Apps Preview (4x2)
    let favCardHtml = "";
    if (favFolder) {
      const apps = Array.isArray(favFolder.apps) ? favFolder.apps : [];
      favCardHtml = `
        <section class="chrono-panel chrono-apps-panel chrono-fav-panel" aria-label="${esc(favFolder.title || t(locale, "favAppsTitle"))}">
          <div class="chrono-card-head">
            <span class="chrono-card-title">${esc(favFolder.title || t(locale, "favAppsTitle"))}</span>
            <button type="button" class="chrono-icon-btn" data-act="open-folder" data-id="${esc(favFolder.id)}" title="${esc(t(locale, "desktopAddApp"))}">+</button>
          </div>
          <div class="chrono-fav-grid">
            ${apps
              .slice(0, 6)
              .map(
                (app) => `
                  <button type="button" class="chrono-app-bay" data-act="launch-fav-app" data-path="${esc(app.targetPath)}" title="${esc(app.name)}">
                    <span class="chrono-app-ico">${renderEntryIcon({ name: app.name, isDirectory: false, isApp: true, iconDataUri: app.iconDataUri })}</span>
                    <span class="chrono-app-name">${esc(app.name)}</span>
                  </button>
                `,
              )
              .join("")}
          </div>
        </section>
      `;
    }

    let allCardHtml = "";
    if (allFolder) {
      const previewApps = (state.folderPreviews[allFolder.id] || []).slice(0, 8);
      allCardHtml = `
        <section class="chrono-panel chrono-apps-panel chrono-all-panel" aria-label="${esc(allFolder.title || t(locale, "allAppsTitle"))}">
          <div class="chrono-card-head">
            <span class="chrono-card-title">${esc(allFolder.title || t(locale, "allAppsTitle"))}</span>
            <button type="button" class="chrono-brass-pill" data-act="open-folder" data-id="${esc(allFolder.id)}">${esc(t(locale, "allAppsOpenAll"))} ›</button>
          </div>
          <div class="chrono-all-grid">
            ${previewApps
              .map(
                (app) => `
                  <button type="button" class="chrono-app-bay chrono-app-bay-sm" data-act="launch-fav-app" data-path="${esc(app.fullPath)}" title="${esc(app.name)}">
                    <span class="chrono-app-ico chrono-app-ico-sm">${renderEntryIcon({ ...app, isApp: true })}</span>
                    <span class="chrono-app-name chrono-app-name-sm">${esc(app.name)}</span>
                  </button>
                `,
              )
              .join("")}
          </div>
        </section>
      `;
    }

    const rightColHtml =
      favCardHtml || allCardHtml
        ? `<div class="chrono-col chrono-col-right">${favCardHtml}${allCardHtml}</div>`
        : "";

    const colsClass = showCal && rightColHtml
      ? "chrono-deck"
      : !showCal && rightColHtml
        ? "chrono-deck chrono-deck-no-cal"
        : showCal
          ? "chrono-deck chrono-deck-no-right"
          : "chrono-deck chrono-deck-center-only";

    return `<div class="${colsClass}">${calColumnHtml}${centerColHtml}${rightColHtml}</div>`;
  }

  function renderContextMenuHtml() {
    if (!state.ctxMenu) return "";
    const locale = getLocale();
    const isChrono = isChronoTemplate(state.config?.desktop?.template);
    const isLocked = Boolean(state.config?.desktop?.locked);
    const { w, h } = getViewport();
    const menuW = 236;
    const menuH = isChrono ? 286 : 342;
    const left = Math.max(12, Math.min(w - menuW - 12, state.ctxMenu.x));
    const top = Math.max(48, Math.min(h - menuH - 12, state.ctxMenu.y));

    return `
      <div class="desk-ctx-menu" data-stop="true" style="left:${left}px;top:${top}px;">
        <div class="desk-ctx-label">${esc(t(locale, "desktopNewHeading"))}</div>
        <button type="button" class="desk-ctx-item" data-act="ctx-new-item" data-kind="folder">
          <span class="desk-ctx-ico">📁</span>
          <span>${esc(t(locale, "desktopNewFolderItem"))}</span>
        </button>
        <button type="button" class="desk-ctx-item" data-act="ctx-new-item" data-kind="docx">
          <span class="desk-ctx-ico">📝</span>
          <span>${esc(t(locale, "desktopNewWordItem"))}</span>
        </button>
        <button type="button" class="desk-ctx-item" data-act="ctx-new-item" data-kind="txt">
          <span class="desk-ctx-ico">📄</span>
          <span>${esc(t(locale, "desktopNewTextItem"))}</span>
        </button>
        <button type="button" class="desk-ctx-item" data-act="ctx-new-item" data-kind="xlsx">
          <span class="desk-ctx-ico">📊</span>
          <span>${esc(t(locale, "desktopNewExcelItem"))}</span>
        </button>
        <button type="button" class="desk-ctx-item" data-act="ctx-new-item" data-kind="pptx">
          <span class="desk-ctx-ico">🎞</span>
          <span>${esc(t(locale, "desktopNewPptItem"))}</span>
        </button>
        ${isChrono ? "" : `
        <div class="desk-ctx-sep"></div>
        <button type="button" class="desk-ctx-item" data-act="ctx-toggle-lock">
          <span class="desk-ctx-ico">${isLocked ? "🔓" : "🔒"}</span>
          <span>${esc(t(locale, isLocked ? "desktopUnlockMenu" : "desktopLockMenu"))}</span>
        </button>
        <button type="button" class="desk-ctx-item" data-act="ctx-reset-layout">
          <span class="desk-ctx-ico">↺</span>
          <span>${esc(t(locale, "desktopResetLayout"))}</span>
        </button>`}
        <div class="desk-ctx-sep"></div>
        <button type="button" class="desk-ctx-item" data-act="ctx-film-add">
          <span class="desk-ctx-ico">🎞</span>
          <span>${esc(t(locale, "filmAddMenu"))}</span>
        </button>
        ${isChrono || state.config?.desktop?.filmstrip?.enabled ? `
        <button type="button" class="desk-ctx-item" data-act="ctx-film-pause">
          <span class="desk-ctx-ico">${state.config?.desktop?.filmstrip?.paused ? "▶" : "⏸"}</span>
          <span>${esc(t(locale, state.config?.desktop?.filmstrip?.paused ? "filmResumeMenu" : "filmPauseMenu"))}</span>
        </button>` : ""}
        <div class="desk-ctx-sep"></div>
        <button type="button" class="desk-ctx-item" data-act="ctx-open-settings">
          <span class="desk-ctx-ico">⚙</span>
          <span>${esc(t(locale, "desktopOpenControlCenter"))}</span>
        </button>
      </div>
    `;
  }

  function renderFileContextMenuHtml() {
    if (!state.fileCtxMenu) return "";
    const locale = getLocale();
    const { w, h } = getViewport();
    const menuW = 248;
    const menuH = 148;
    const left = Math.max(12, Math.min(w - menuW - 12, state.fileCtxMenu.x));
    const top = Math.max(48, Math.min(h - menuH - 12, state.fileCtxMenu.y));
    return `
      <div class="desk-ctx-menu desk-file-ctx-menu" data-stop="true" style="left:${left}px;top:${top}px;width:${menuW}px;">
        <div class="desk-ctx-label" style="overflow:hidden;text-overflow:ellipsis;white-space:nowrap;">${esc(state.fileCtxMenu.name)}</div>
        <button type="button" class="desk-ctx-item" data-act="file-ctx-copy">
          <span class="desk-ctx-ico">📋</span>
          <span>${esc(t(locale, "desktopFileCopyAction"))}</span>
        </button>
        <button type="button" class="desk-ctx-item" data-act="file-ctx-open">
          <span class="desk-ctx-ico">↗</span>
          <span>${esc(t(locale, "desktopFileOpenAction"))}</span>
        </button>
        <button type="button" class="desk-ctx-item" data-act="file-ctx-reveal">
          <span class="desk-ctx-ico">📂</span>
          <span>${esc(t(locale, "desktopFileRevealAction"))}</span>
        </button>
      </div>
    `;
  }

  function renderToastHtml() {
    if (!state.toastText) return "";
    return `<div class="desk-toast" role="status">${esc(state.toastText)}</div>`;
  }

  function render() {
    applyGlobalUiFont(state.config?.appearance?.uiFont || "");
    const desk = state.config?.desktop || {};
    const tpl = normalizeDesktopTemplate(desk.template);
    const fsCfg = desk.filmstrip;

    if (isChronoTemplate(tpl)) {
      applyDesktopTheme(
        rootEl,
        state.config?.appearance?.desktopMaterial || "transparent",
        "light",
        tpl,
      );
      rootEl.dataset.locked = "true";
      if (rootEl.dataset.renderedMode !== "chrono") {
        rootEl.dataset.renderedMode = "chrono";
        state.lastChronoFilmSig = "";
        rootEl.innerHTML = `
          <div class="chrono-shell">
            <section id="chrono-film-mount" class="chrono-cinema-gate" aria-label="35mm Filmstrip"></section>
            <div id="chrono-deck-mount" class="chrono-deck-mount"></div>
          </div>
          <div id="chrono-overlays-mount"></div>
        `;
      }
      syncFilmstripLayer();
      const deckMount = document.getElementById("chrono-deck-mount");
      if (deckMount) deckMount.innerHTML = renderChronoDeckHtml();
      const overlaysMount = document.getElementById("chrono-overlays-mount");
      if (overlaysMount) {
        overlaysMount.innerHTML = `
          ${renderExpandedModalHtml()}
          ${renderContextMenuHtml()}
          ${renderFileContextMenuHtml()}
          ${renderToastHtml()}
        `;
      }
      return;
    }

    delete rootEl.dataset.renderedMode;
    const effectiveInk =
      fsCfg?.enabled && (fsCfg.style === "B" || isBrightAtmosphere(fsCfg.atmosphere))
        ? "dark"
        : desk.transparentInk || "light";
    applyDesktopTheme(
      rootEl,
      state.config?.appearance?.desktopMaterial || "transparent",
      effectiveInk,
      tpl,
    );
    rootEl.dataset.locked = desk.locked ? "true" : "false";
    syncFilmstripLayer();

    rootEl.innerHTML = `
      ${renderClockHtml()}
      ${renderCalendarHtml()}
      ${renderFolderCardsHtml()}
      ${renderExpandedModalHtml()}
      ${renderContextMenuHtml()}
      ${renderFileContextMenuHtml()}
      ${renderToastHtml()}
    `;
  }

  let reqSeq = 1000;
  const reqMap = new Map();
  if (window.chrome?.webview) {
    window.chrome.webview.addEventListener("message", (ev) => {
      let msg;
      try {
        msg = typeof ev.data === "string" ? JSON.parse(ev.data) : ev.data;
      } catch {
        return;
      }
      if (!msg || typeof msg !== "object") return;
      if (msg.type === "response" && reqMap.has(msg.id)) {
        const entry = reqMap.get(msg.id);
        reqMap.delete(msg.id);
        clearTimeout(entry.timer);
        entry.resolve(msg.error ? null : msg.result);
      } else if (msg.type === "event") {
        if (msg.event === "fullscreen.changed" && msg.payload) {
          state.isFullscreen = Boolean(msg.payload.isFullscreen);
          syncFilmstripLayer();
        } else if (msg.event === "desktop.visibilityChanged" && msg.payload) {
          state.isDesktopOccluded = msg.payload.visible === false;
          if (typeof msg.payload.sessionInteractive === "boolean")
            state.sessionInteractive = msg.payload.sessionInteractive;
          syncFilmstripLayer();
          if (!state.isDesktopOccluded) updateLiveClockAndLove();
        } else if (msg.event === "desktop.fileDragEnded") {
          const bd = document.getElementById("folder-backdrop");
          if (bd) delete bd.dataset.dragging;
        } else if (msg.event === "desktop.previewsReady" && msg.payload && typeof msg.payload === "object") {
          for (const [id, entries] of Object.entries(msg.payload)) {
            if (!invalidatedBootPreviewIds.has(id) && Array.isArray(entries) &&
                (state.config?.desktop?.folders || []).some(f => f.id === id)) state.folderPreviews[id] = entries;
          }
          if (!state.openFolderId && !state.eventModalOpen) render();
        } else if (msg.event === "config.changed" && msg.payload) {
          const oldFolders = lastServerFolders;
          state.config = msg.payload;
          const folders = state.config?.desktop?.folders || [];
          lastServerFolders = folders;
          const changed = desktopChangedPreviewIds(oldFolders, folders);
          const active = new Set(folders.map(f => f.id));
          for (const f of oldFolders) if (!active.has(f.id) || changed.has(f.id)) invalidatedBootPreviewIds.add(f.id);
          for (const id of Object.keys(state.folderPreviews)) {
            if (!active.has(id) || changed.has(id)) delete state.folderPreviews[id];
          }
          if (changed.size) {
            refreshAllPreviews(changed).then(() => {
              if (!state.openFolderId && !state.eventModalOpen) render();
            });
          } else if (!state.openFolderId && !state.eventModalOpen) {
            render();
          }
        }
      }
    });
  }

  function sendHost(cmd, payload = {}) {
    if (!window.chrome?.webview) return Promise.resolve(null);
    const id = reqSeq++;
    return new Promise((resolve) => {
      const timer = setTimeout(() => {
        if (reqMap.has(id)) {
          reqMap.delete(id);
          resolve(null);
        }
      }, 8000);
      reqMap.set(id, { resolve, timer });
      try { window.chrome.webview.postMessage({ id, cmd, payload }); }
      catch { reqMap.delete(id); clearTimeout(timer); resolve(null); }
    });
  }

  async function refreshAllPreviews(onlyIds = null) {
    const folders = state.config?.desktop?.folders || [];
    const requests = folders.filter(f => !onlyIds || onlyIds.has(f.id)).map(f => {
      // A late startup preview must not replace a newer source or a post-create refresh.
      invalidatedBootPreviewIds.add(f.id);
      const token = Symbol();
      previewVersions.set(f.id, token);
      return { f, current: () => previewVersions.get(f.id) === token &&
        (state.config?.desktop?.folders || []).some(c => desktopPreviewKey(c) === desktopPreviewKey(f)) };
    });
    for (const { f, current } of requests) {
      if (!current()) continue;
      if (f.kind === "directory" && f.path) {
        const list = await sendHost("desktop.listFolder", { path: f.path, limit: 48 });
        if (current() && Array.isArray(list)) state.folderPreviews[f.id] = list;
      } else if (f.kind === "smart-folders" || f.kind === "smart-word" || f.kind === "smart-pdf") {
        const subKind = f.kind.replace("smart-", "");
        const list = await sendHost("desktop.listSmartCollection", { kind: subKind, limit: 80 });
        if (current() && Array.isArray(list)) state.folderPreviews[f.id] = list;
      } else if (f.kind === "all-apps") {
        const apps = await sendHost("desktop.discoverApps", {});
        if (current() && Array.isArray(apps)) {
          state.installedApps = apps;
          state.folderPreviews[f.id] = apps.map((a) => ({
            name: a.name,
            fullPath: a.targetPath,
            isDirectory: false,
            iconDataUri: a.iconDataUri || "",
          }));
        }
      }
    }
  }

  async function openDirectoryPath(pathStr) {
    const current = navigation.begin();
    state.currentSubPath = pathStr;
    const list = await sendHost("desktop.listFolder", { path: pathStr, limit: 200 });
    if (!current()) return;
    state.openEntries = Array.isArray(list) ? list : [];
    render();
  }

  async function loadFolderRootEntries(folder) {
    const current = navigation.begin();
    state.openEntries = [];
    state.currentSubPath = folder.kind === "directory" ? folder.path : null;
    if (folder.kind === "directory" && folder.path) {
      const list = await sendHost("desktop.listFolder", { path: folder.path, limit: 200 });
      if (!current()) return false;
      state.openEntries = Array.isArray(list) ? list : [];
    } else if (folder.kind === "smart-folders" || folder.kind === "smart-word" || folder.kind === "smart-pdf") {
      const subKind = folder.kind.replace("smart-", "");
      const list = await sendHost("desktop.listSmartCollection", { kind: subKind, limit: 200 });
      if (!current()) return false;
      state.openEntries = Array.isArray(list) ? list : [];
      state.folderPreviews[folder.id] = state.openEntries;
    } else if (folder.kind === "all-apps") {
      // Render instantly from cached previews when already available; refresh asynchronously in background!
      const cached = state.folderPreviews[folder.id];
      if (Array.isArray(cached) && cached.length > 0) {
        state.openEntries = cached;
        sendHost("desktop.discoverApps", {}).then((apps) => {
          if (!current() || !Array.isArray(apps)) return;
          state.installedApps = apps;
          const mapped = apps.map((a) => ({
            name: a.name,
            fullPath: a.targetPath,
            isDirectory: false,
            iconDataUri: a.iconDataUri || "",
          }));
          state.folderPreviews[folder.id] = mapped;
          if (state.openFolderId === folder.id && !state.appPickerOpen) {
            state.openEntries = mapped;
            const gridEl = document.getElementById("modal-items-grid");
            if (gridEl) gridEl.innerHTML = buildFolderEntriesHtml(folder, getLocale());
          }
        });
      } else {
        const apps = await sendHost("desktop.discoverApps", {});
        if (!current()) return false;
        state.installedApps = Array.isArray(apps) ? apps : [];
        state.openEntries = state.installedApps.map((a) => ({
          name: a.name,
          fullPath: a.targetPath,
          isDirectory: false,
          iconDataUri: a.iconDataUri || "",
        }));
        state.folderPreviews[folder.id] = state.openEntries;
      }
    }
    return current();
  }

  function saveDesktopSection(patch) {
    if (!state.config || typeof state.config !== "object") return;
    state.config = {
      ...state.config,
      desktop: { ...(state.config.desktop || {}), ...patch },
    };

    sendHost("config.save", { config: state.config });
  }

  function persistWidgetRect(widgetId, rect) {
    const nextLayout = { ...(state.config?.desktop?.layout || {}), [widgetId]: rect };
    saveDesktopSection({ layout: nextLayout });
  }

  let activeInteraction = null;
  let fileDragCand = null;

  rootEl.addEventListener("load", (ev) => {
    const img = ev.target;
    if (img && img.classList && img.classList.contains("chrono-photo-img")) {
      applyChronoImageAspect(img);
    }
  }, true);

  rootEl.addEventListener("dragstart", (ev) => {
    if (ev.target.closest(".folder-entry-btn")) {
      ev.preventDefault();
    }
  });

  rootEl.addEventListener("pointerdown", (ev) => {
    if (state.ctxMenu && !ev.target.closest(".desk-ctx-menu")) {
      state.ctxMenu = null;
      render();
    }
    if (state.fileCtxMenu && !ev.target.closest(".desk-file-ctx-menu")) {
      state.fileCtxMenu = null;
      render();
    }

    // Native Windows OLE file drag-and-drop initiation inside folder modals
    if (ev.button === 0 && state.openFolderId && !state.appPickerOpen) {
      const entryBtn = ev.target.closest('.folder-entry-btn[data-draggable-file="true"]');
      if (entryBtn && entryBtn.dataset.path) {
        fileDragCand = {
          pointerId: ev.pointerId,
          startX: ev.clientX,
          startY: ev.clientY,
          path: entryBtn.dataset.path,
          name: entryBtn.dataset.name || "",
        };
        return;
      }
    }

    if (ev.button !== 0 || state.openFolderId || state.eventModalOpen || state.createModal || state.config?.desktop?.locked || isChronoTemplate(state.config?.desktop?.template)) return;
    if (ev.target.closest(".cal-btn, .cal-cell, .cal-event-del, .fav-app-tile, .desk-ctx-menu")) return;

    const widgetEl = ev.target.closest(".desktop-widget");
    if (!widgetEl) return;

    const kind = widgetEl.dataset.widgetKind || "folder";
    const widgetId = widgetEl.dataset.widgetId || "";
    const isResize = Boolean(ev.target.closest("[data-resize='true']"));
    // Read untransformed CSS layout coordinates (getBoundingClientRect is foreshortened under CSS 3D rotateY!)
    const startRect = {
      x: Math.round(parseFloat(widgetEl.style.left) || 0),
      y: Math.round(parseFloat(widgetEl.style.top) || 0),
      w: Math.round(parseFloat(widgetEl.style.width) || 200),
      h: Math.round(parseFloat(widgetEl.style.height) || 200),
    };

    activeInteraction = {
      el: widgetEl,
      kind,
      widgetId,
      mode: isResize ? "resize" : "drag",
      pointerId: ev.pointerId,
      startX: ev.clientX,
      startY: ev.clientY,
      startRect,
      currentRect: startRect,
      moved: isResize,
    };

    try {
      widgetEl.setPointerCapture(ev.pointerId);
    } catch {
      // Ignore.
    }
    if (isResize) {
      ev.preventDefault();
      widgetEl.dataset.interacting = "resize";
    }
  });

  rootEl.addEventListener("pointermove", (ev) => {
    if (fileDragCand && ev.pointerId === fileDragCand.pointerId) {
      if ((ev.buttons & 1) === 0) {
        fileDragCand = null;
        return;
      }
      const dist = Math.hypot(ev.clientX - fileDragCand.startX, ev.clientY - fileDragCand.startY);
      if (dist >= 6) {
        const cand = fileDragCand;
        fileDragCand = null;
        suppressNextClickUntil = Date.now() + 550;
        const bd = document.getElementById("folder-backdrop");
        if (bd) bd.dataset.dragging = "true";
        sendHost("desktop.startFileDrag", { path: cand.path });
      }
      return;
    }

    if (!activeInteraction || ev.pointerId !== activeInteraction.pointerId) return;
    const dx = ev.clientX - activeInteraction.startX;
    const dy = ev.clientY - activeInteraction.startY;
    if (!activeInteraction.moved && Math.hypot(dx, dy) < 6) return;

    activeInteraction.moved = true;
    activeInteraction.el.dataset.interacting = activeInteraction.mode;

    const { w, h } = getViewport();
    const nextRect =
      activeInteraction.mode === "resize"
        ? applyResizeDelta(activeInteraction.startRect, dx, dy, activeInteraction.kind, w, h)
        : applyDragDelta(activeInteraction.startRect, dx, dy, activeInteraction.kind, w, h);

    activeInteraction.currentRect = nextRect;
    const st = activeInteraction.el.style;
    st.left = `${nextRect.x}px`;
    st.top = `${nextRect.y}px`;
    st.width = `${nextRect.w}px`;
    st.height = `${nextRect.h}px`;
    st.setProperty("--w", `${nextRect.w}px`);
    st.setProperty("--h", `${nextRect.h}px`);
  });

  function finishInteraction(ev) {
    if (fileDragCand && ev.pointerId === fileDragCand.pointerId) {
      fileDragCand = null;
    }
    if (!activeInteraction || ev.pointerId !== activeInteraction.pointerId) return;
    const done = activeInteraction;
    activeInteraction = null;
    delete done.el.dataset.interacting;
    try {
      done.el.releasePointerCapture(ev.pointerId);
    } catch {
      // Ignore.
    }
    if (done.moved) {
      suppressNextClickUntil = Date.now() + 260;
      persistWidgetRect(done.widgetId, done.currentRect);
    }
  }

  rootEl.addEventListener("pointerup", finishInteraction);
  rootEl.addEventListener("pointercancel", finishInteraction);

  rootEl.addEventListener("contextmenu", (ev) => {
    if (state.openFolderId && !state.appPickerOpen && !state.createModal) {
      const entryBtn = ev.target.closest('.folder-entry-btn[data-draggable-file="true"]');
      if (entryBtn && entryBtn.dataset.path) {
        ev.preventDefault();
        state.fileCtxMenu = {
          x: Math.round(ev.clientX),
          y: Math.round(ev.clientY),
          path: entryBtn.dataset.path,
          name: entryBtn.dataset.name || "",
          isDir: entryBtn.dataset.isdir === "true",
        };
        render();
      }
      return;
    }
    if (state.openFolderId || state.eventModalOpen || state.createModal) return;
    ev.preventDefault();
    state.ctxMenu = { x: Math.round(ev.clientX), y: Math.round(ev.clientY) };
    render();
  });

  function openCreateDialog(kind, targetDir = null) {
    const locale = getLocale();
    const meta = getCreateMeta(kind, locale);
    state.ctxMenu = null;
    state.createModal = { kind, targetDir, draftName: meta.defaultName };
    syncModalFocus();
    render();
    const inp = document.getElementById("create-item-input");
    if (inp) {
      inp.focus();
      inp.select();
    }
  }

  async function submitCreateDialog(openAfter) {
    if (!state.createModal) return;
    const { kind, targetDir } = state.createModal;
    const rawName = (document.getElementById("create-item-input")?.value || state.createModal.draftName || "").trim();
    state.createModal = null;
    syncModalFocus();
    render();

    const res = await sendHost("desktop.createItem", {
      targetDir: targetDir || "",
      kind,
      name: rawName,
      openAfter: Boolean(openAfter),
    });
    const locale = getLocale();
    if (res && res.success) {
      const normalDir = path => String(path || "").replaceAll("\\", "/").replace(/\/+$/, "").toLowerCase();
      const full = normalDir(res.fullPath);
      const parent = normalDir(targetDir) || full.slice(0, Math.max(0, full.lastIndexOf("/")));
      const affected = (state.config?.desktop?.folders || []).filter(f =>
        (f.kind === "directory" && (!parent || normalDir(f.path) === parent)) ||
        (f.kind === "smart-folders" && kind === "folder") ||
        (f.kind === "smart-word" && kind === "docx") ||
        (f.kind === "smart-pdf" && kind === "pdf"));
      await refreshAllPreviews(new Set(affected.map(f => f.id)));
      if (state.openFolderId) {
        const folder = (state.config?.desktop?.folders || []).find((f) => f.id === state.openFolderId);
        if (state.currentSubPath) await openDirectoryPath(state.currentSubPath);
        else if (folder) await loadFolderRootEntries(folder);
      }
      showToast(t(locale, "desktopCreatedToast", { name: res.name || rawName }));
    } else {
      showToast(t(locale, "desktopCreateFailedToast"));
    }
  }

  rootEl.addEventListener("click", async (ev) => {
    if (Date.now() < suppressNextClickUntil) return;
    const stopEl = ev.target.closest("[data-stop]");
    const actEl = ev.target.closest("[data-act]");
    if (!actEl) {
      if (state.fileCtxMenu) {
        state.fileCtxMenu = null;
        render();
        return;
      }
      if (state.ctxMenu) {
        state.ctxMenu = null;
        render();
      }
      return;
    }
    const act = actEl.dataset.act;
    if ((act === "close-modals" || act === "close-create-modal") && stopEl && actEl !== ev.target) return;

    if (act === "file-ctx-copy" && state.fileCtxMenu) {
      ev.stopPropagation();
      const target = state.fileCtxMenu;
      state.fileCtxMenu = null;
      const ok = await sendHost("desktop.copyFileToClipboard", { path: target.path });
      if (ok) showToast(t(getLocale(), "desktopFileCopiedToast"));
      else render();
      return;
    } else if (act === "file-ctx-open" && state.fileCtxMenu) {
      ev.stopPropagation();
      const target = state.fileCtxMenu;
      state.fileCtxMenu = null;
      if (target.isDir) await openDirectoryPath(target.path);
      else {
        sendHost("desktop.openPath", { path: target.path });
        render();
      }
      return;
    } else if (act === "file-ctx-reveal" && state.fileCtxMenu) {
      ev.stopPropagation();
      const target = state.fileCtxMenu;
      state.fileCtxMenu = null;
      sendHost("desktop.revealInExplorer", { path: target.path });
      render();
      return;
    }

    if (act === "ctx-new-item") {
      ev.stopPropagation();
      openCreateDialog(actEl.dataset.kind || "folder", null);
      return;
    } else if (act === "folder-new-item") {
      ev.stopPropagation();
      const folder = (state.config?.desktop?.folders || []).find((f) => f.id === state.openFolderId);
      const dir = state.currentSubPath || (folder?.kind === "directory" ? folder.path : null);
      openCreateDialog(actEl.dataset.kind || "folder", dir);
      return;
    } else if (act === "confirm-create") {
      ev.stopPropagation();
      await submitCreateDialog(actEl.dataset.open === "true");
      return;
    } else if (act === "close-create-modal") {
      state.createModal = null;
      syncModalFocus();
      render();
      return;
    } else if (act === "ctx-toggle-lock") {
      ev.stopPropagation();
      const nextLocked = !state.config?.desktop?.locked;
      state.ctxMenu = null;
      saveDesktopSection({ locked: nextLocked });
      showToast(t(getLocale(), nextLocked ? "desktopLockedToast" : "desktopUnlockedToast"));
      return;
    } else if (act === "ctx-reset-layout") {
      ev.stopPropagation();
      state.ctxMenu = null;
      const cleanedFolders = (state.config?.desktop?.folders || []).map((f) => {
        if (!f || typeof f !== "object") return f;
        const { rect: _drop, ...rest } = f;
        return rest;
      });
      saveDesktopSection({ layout: {}, folders: cleanedFolders });
      showToast(t(getLocale(), "desktopResetToast"));
      return;
    } else if (act === "ctx-film-add") {
      ev.stopPropagation();
      state.ctxMenu = null;
      render();
      await sendHost("filmstrip.pickPhotos", {});
      return;
    } else if (act === "ctx-film-pause") {
      ev.stopPropagation();
      state.ctxMenu = null;
      const curFs = state.config?.desktop?.filmstrip || {};
      saveDesktopSection({ filmstrip: { ...curFs, paused: !curFs.paused } });
      render();
      return;
    } else if (act === "chrono-toggle-fit") {
      ev.stopPropagation();
      const curFs = state.config?.desktop?.filmstrip || {};
      const nextFit = curFs.fitMode === "portrait" ? "natural" : "portrait";
      saveDesktopSection({ filmstrip: { ...curFs, fitMode: nextFit } });
      showToast(t(getLocale(), nextFit === "portrait" ? "chronoFilmFitPortraitToast" : "chronoFilmFitNaturalToast"));
      return;
    } else if (act === "chrono-set-speed") {
      ev.stopPropagation();
      const sp = Math.max(0.4, Math.min(2.2, Number(actEl.dataset.speed) || 1.0));
      const curFs = state.config?.desktop?.filmstrip || {};
      saveDesktopSection({ filmstrip: { ...curFs, speed: sp, paused: false } });
      render();
      return;
    } else if (act === "chrono-flip-dir") {
      ev.stopPropagation();
      const curFs = state.config?.desktop?.filmstrip || {};
      saveDesktopSection({ filmstrip: { ...curFs, reverse: !curFs.reverse, paused: false } });
      render();
      return;
    } else if (act === "ctx-open-settings") {
      ev.stopPropagation();
      state.ctxMenu = null;
      render();
      sendHost("host.openSettings", { section: "modules" });
      return;
    }

    if (act === "cal-prev") {
      state.calMonth -= 1;
      if (state.calMonth < 0) { state.calMonth = 11; state.calYear -= 1; }
      render();
    } else if (act === "cal-next") {
      state.calMonth += 1;
      if (state.calMonth > 11) { state.calMonth = 0; state.calYear += 1; }
      render();
    } else if (act === "cal-today") {
      const now = new Date();
      state.calYear = now.getFullYear();
      state.calMonth = now.getMonth();
      render();
    } else if (act === "open-event-modal" || act === "pick-cal-date") {
      state.eventDraftDate =
        act === "pick-cal-date" && actEl.dataset.date
          ? actEl.dataset.date
          : formatIsoDate(new Date().getFullYear(), new Date().getMonth(), new Date().getDate());
      state.eventDraftTitle = "";
      state.eventModalOpen = true;
      navigation.cancel();
      state.openFolderId = null;
      syncModalFocus();
      render();
      document.getElementById("event-title-input")?.focus();
    } else if (act === "pick-event-tag") {
      state.eventDraftIcon = actEl.dataset.icon || "⭐";
      state.eventDraftColor = actEl.dataset.color || "#FB7185";
      render();
    } else if (act === "save-event") {
      const title = (document.getElementById("event-title-input")?.value || state.eventDraftTitle).trim();
      const date = document.getElementById("event-date-input")?.value || state.eventDraftDate;
      const repeatYearly = Boolean(document.getElementById("event-repeat-input")?.checked);
      if (!title || !/^\d{4}-\d{2}-\d{2}$/.test(date)) return;
      const nextDays = [
        ...(state.config?.desktop?.importantDays || []),
        {
          id: `ev-${Date.now()}`,
          title: title.slice(0, 40),
          date,
          icon: state.eventDraftIcon,
          color: state.eventDraftColor,
          repeatYearly,
        },
      ];
      state.eventModalOpen = false;
      syncModalFocus();
      saveDesktopSection({ importantDays: nextDays });
      render();
    } else if (act === "delete-event") {
      ev.stopPropagation();
      const id = actEl.dataset.evId;
      const nextDays = (state.config?.desktop?.importantDays || []).filter((e) => e.id !== id);
      saveDesktopSection({ importantDays: nextDays });
      render();
    } else if (act === "launch-fav-app") {
      ev.stopPropagation();
      const targetPath = actEl.dataset.path;
      if (targetPath) sendHost("desktop.openPath", { path: targetPath });
    } else if (act === "open-folder") {
      ev.stopPropagation();
      const f = (state.config?.desktop?.folders || []).find((x) => x.id === actEl.dataset.id);
      if (!f) return;
      state.openFolderId = f.id;
      state.searchQuery = "";
      state.appPickerOpen = false;
      syncModalFocus();
      if (await loadFolderRootEntries(f)) render();
    } else if (act === "enter-subdir") {
      state.searchQuery = "";
      await openDirectoryPath(actEl.dataset.path);
    } else if (act === "dir-up") {
      const folder = (state.config?.desktop?.folders || []).find((x) => x.id === state.openFolderId);
      if (!folder) return;
      state.searchQuery = "";
      if (folder.kind !== "directory") {
        if (await loadFolderRootEntries(folder)) render();
        return;
      }
      if (!state.currentSubPath) return;
      const parent = state.currentSubPath.replace(/[\\/][^\\/]+[\\/]?$/, "");
      const target = parent && parent.length >= folder.path.length ? parent : folder.path;
      await openDirectoryPath(target);
    } else if (act === "open-entry") {
      const targetPath = actEl.dataset.path;
      const folder = (state.config?.desktop?.folders || []).find((f) => f.id === state.openFolderId);
      if (folder && (folder.kind === "all-apps" || folder.kind === "fav-apps" || folder.kind === "apps")) {
        navigation.cancel();
        state.openFolderId = null;
        state.appPickerOpen = false;
        syncModalFocus();
        render();
      }
      if (targetPath) sendHost("desktop.openPath", { path: targetPath });
    } else if (act === "open-in-explorer") {
      const folder = (state.config?.desktop?.folders || []).find((x) => x.id === state.openFolderId);
      const target = state.currentSubPath || folder?.path;
      if (target) sendHost("desktop.openPath", { path: target });
    } else if (act === "open-app-picker") {
      state.appPickerOpen = true;
      state.searchQuery = "";
      const list = await sendHost("desktop.discoverApps", {});
      state.installedApps = Array.isArray(list) ? list : [];
      render();
    } else if (act === "close-app-picker") {
      state.appPickerOpen = false;
      state.searchQuery = "";
      render();
    } else if (act === "pick-installed-app") {
      const targetPath = actEl.dataset.path;
      const name = actEl.dataset.name;
      const picked = state.installedApps.find((a) => a.targetPath === targetPath);
      const folders = (state.config?.desktop?.folders || []).map((f) => {
        if (f.id !== state.openFolderId) return f;
        const apps = Array.isArray(f.apps) ? [...f.apps] : [];
        if (!apps.some((a) => a.targetPath.toLowerCase() === targetPath.toLowerCase())) {
          apps.push({ name, targetPath, iconDataUri: picked?.iconDataUri || "" });
        }
        return { ...f, apps };
      });
      saveDesktopSection({ folders });
      state.appPickerOpen = false;
      state.searchQuery = "";
      render();
    } else if (act === "remove-app-from-group") {
      ev.stopPropagation();
      const targetPath = actEl.dataset.path;
      const folders = (state.config?.desktop?.folders || []).map((f) => {
        if (f.id !== state.openFolderId) return f;
        return { ...f, apps: (f.apps || []).filter((a) => a.targetPath !== targetPath) };
      });
      saveDesktopSection({ folders });
      render();
    } else if (act === "close-modals") {
      navigation.cancel();
      state.openFolderId = null;
      state.eventModalOpen = false;
      state.appPickerOpen = false;
      state.fileCtxMenu = null;
      state.searchQuery = "";
      syncModalFocus();
      render();
    }
  });

  rootEl.addEventListener("input", (ev) => {
    if (ev.target?.id === "create-item-input" && state.createModal) {
      state.createModal.draftName = ev.target.value || "";
      return;
    }
    if (ev.target?.id === "event-title-input") {
      state.eventDraftTitle = ev.target.value || "";
      return;
    }
    if (ev.target?.id === "event-date-input") {
      state.eventDraftDate = ev.target.value || state.eventDraftDate;
      return;
    }
    if (ev.target?.id === "event-repeat-input") {
      state.eventDraftRepeat = Boolean(ev.target.checked);
      return;
    }
    if (ev.target?.id === "folder-search-input") {
      state.searchQuery = ev.target.value || "";
      const gridEl = document.getElementById("modal-items-grid");
      if (!gridEl) return;
      const locale = getLocale();
      if (state.appPickerOpen) {
        gridEl.innerHTML = buildAppPickerItemsHtml(locale);
      } else {
        const folder = (state.config?.desktop?.folders || []).find((f) => f.id === state.openFolderId);
        if (folder) gridEl.innerHTML = buildFolderEntriesHtml(folder, locale);
      }
    }
  });

  window.addEventListener("keydown", (ev) => {
    if (ev.key === "Enter" && state.createModal) {
      ev.preventDefault();
      submitCreateDialog(false);
      return;
    }
    if (ev.key === "Escape") {
      if (state.createModal) {
        state.createModal = null;
        syncModalFocus();
        render();
        return;
      }
      if (state.fileCtxMenu) {
        state.fileCtxMenu = null;
        render();
        return;
      }
      if (state.ctxMenu) {
        state.ctxMenu = null;
        render();
        return;
      }
      if (state.openFolderId || state.eventModalOpen) {
        navigation.cancel();
        state.openFolderId = null;
        state.eventModalOpen = false;
        state.appPickerOpen = false;
        syncModalFocus();
        render();
      }
    }
  });

  window.addEventListener("resize", () => {
    for (const tr of tracks) tr.halfWidth = 0;
    if (!state.openFolderId && !state.eventModalOpen) render();
  });

  function updateLiveClockAndLove() {
    const hhEl = document.getElementById("clock-hh-val");
    const mmEl = document.getElementById("clock-mm-val");
    const dEl = document.getElementById("clock-date-val");
    if (hhEl && mmEl && dEl) {
      const { hh, mm, dateStr } = formatClock();
      if (hhEl.textContent !== hh) hhEl.textContent = hh;
      if (mmEl.textContent !== mm) mmEl.textContent = mm;
      if (dEl.textContent !== dateStr) dEl.textContent = dateStr;
    }
    const secBar = document.getElementById("chrono-sec-bar");
    if (secBar) {
      secBar.style.width = `${((new Date().getSeconds() / 59) * 100).toFixed(2)}%`;
    }
    const lt = state.config?.desktop?.loveTimer;
    if (lt?.enabled && lt.startIso) {
      const daysEl = document.getElementById("love-days-val");
      const hmsEl = document.getElementById("love-hms-val");
      if (daysEl && hmsEl) {
        const elapsed = computeLoveElapsed(lt.startIso, new Date(), getLocale());
        if (elapsed.valid) {
          daysEl.textContent = String(elapsed.days);
          hmsEl.textContent = lt.mode === "minimal" ? elapsed.sinceText : elapsed.hmsText;
        }
      }
    }
  }

  setInterval(() => {
    if (state.isDesktopOccluded) return;
    updateLiveClockAndLove();
  }, 1000);

  const init = await sendHost("desktop.init", {});
  if (init) {
    state.osLocale = init.osLocale || state.osLocale;
    state.config = init.config;
    lastServerFolders = state.config?.desktop?.folders || [];
    if (init.filmstripBaseUrl) state.filmstripBaseUrl = init.filmstripBaseUrl;
    if (init.fullscreen) state.isFullscreen = Boolean(init.fullscreen.isFullscreen);
    if (typeof init.desktopOccluded === "boolean") state.isDesktopOccluded = init.desktopOccluded;
    if (typeof init.sessionInteractive === "boolean") state.sessionInteractive = init.sessionInteractive;

    if (init.folderPreviews) state.folderPreviews = init.folderPreviews;
  }
  render();
}

if (typeof window !== "undefined" && typeof document !== "undefined") {
  bootDesktopCanvas();
}
