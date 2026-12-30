// Pure shared helpers for Dynamic Filmstrip Backdrop, Independent Clock Typography,
// Global UI Font Application, and Live Relationship Counter.

export const CLOCK_STYLE_PRESETS = Object.freeze({
  "sky-crystal": Object.freeze({
    id: "sky-crystal",
    nameKey: "clockStyleSkyCrystal",
    hintKey: "clockStyleSkyCrystalHint",
    defaultFont: "Century Gothic",
    fallbackStack: '"Century Gothic", "Segoe UI Variable Display", "MiSans", sans-serif',
  }),
  "mint-prism": Object.freeze({
    id: "mint-prism",
    nameKey: "clockStyleMintPrism",
    hintKey: "clockStyleMintPrismHint",
    defaultFont: "Artifakt Element Light",
    fallbackStack: '"Artifakt Element Light", "Artifakt Element Thin", "Segoe UI Light", sans-serif',
  }),
  "sakura-editorial": Object.freeze({
    id: "sakura-editorial",
    nameKey: "clockStyleSakuraEditorial",
    hintKey: "clockStyleSakuraEditorialHint",
    defaultFont: "Bodoni MT",
    fallbackStack: '"Bodoni MT", "Didot", "Georgia", serif',
  }),
  "sunlit-hero": Object.freeze({
    id: "sunlit-hero",
    nameKey: "clockStyleSunlitHero",
    hintKey: "clockStyleSunlitHeroHint",
    defaultFont: "Segoe UI Variable Display Semibold",
    fallbackStack: '"Segoe UI Variable Display Semibold", "MiSans", "Segoe UI", sans-serif',
  }),
  "liquid-glass": Object.freeze({
    id: "liquid-glass",
    nameKey: "clockStyleLiquid",
    hintKey: "clockStyleLiquidHint",
    defaultFont: "Bahnschrift Light",
    fallbackStack: '"Bahnschrift Light", "Segoe UI Variable Display Light", "Segoe UI Light", sans-serif',
  }),
  "editorial-serif": Object.freeze({
    id: "editorial-serif",
    nameKey: "clockStyleEditorial",
    hintKey: "clockStyleEditorialHint",
    defaultFont: "Bodoni MT",
    fallbackStack: '"Bodoni MT", "Didot", "Georgia", serif',
  }),
  "architect-thin": Object.freeze({
    id: "architect-thin",
    nameKey: "clockStyleArchitect",
    hintKey: "clockStyleArchitectHint",
    defaultFont: "Artifakt Element Thin",
    fallbackStack: '"Artifakt Element Thin", "Artifakt Element Light", "Segoe UI Light", sans-serif',
  }),
  "cinema-serif": Object.freeze({
    id: "cinema-serif",
    nameKey: "clockStyleCinema",
    hintKey: "clockStyleCinemaHint",
    defaultFont: "Sitka Display",
    fallbackStack: '"Sitka Display", "Garamond", "Georgia", serif',
  }),
});

export const FILMSTRIP_STYLE_PRESETS = Object.freeze({
  C: Object.freeze({ id: "C", nameKey: "filmStyleC", hintKey: "filmStyleCHint" }),
  A: Object.freeze({ id: "A", nameKey: "filmStyleA", hintKey: "filmStyleAHint" }),
  B: Object.freeze({ id: "B", nameKey: "filmStyleB", hintKey: "filmStyleBHint" }),
  D: Object.freeze({ id: "D", nameKey: "filmStyleD", hintKey: "filmStyleDHint" }),
});

export const BRIGHT_ATMOSPHERE_IDS = Object.freeze([
  "sky-azure",
  "mint-prism",
  "sakura-peach",
  "matcha-sunbeam",
]);

export const ALL_ATMOSPHERE_IDS = Object.freeze([
  "sky-azure",
  "mint-prism",
  "sakura-peach",
  "matcha-sunbeam",
  "aurora",
  "starlight",
  "darkroom",
  "ambient",
  "default",
]);

export const FILMSTRIP_ATMO_PRESETS = Object.freeze({
  "sky-azure": Object.freeze({ id: "sky-azure", nameKey: "filmAtmoSkyAzure", hintKey: "filmAtmoSkyAzureHint" }),
  "mint-prism": Object.freeze({ id: "mint-prism", nameKey: "filmAtmoMintPrism", hintKey: "filmAtmoMintPrismHint" }),
  "sakura-peach": Object.freeze({ id: "sakura-peach", nameKey: "filmAtmoSakuraPeach", hintKey: "filmAtmoSakuraPeachHint" }),
  "matcha-sunbeam": Object.freeze({ id: "matcha-sunbeam", nameKey: "filmAtmoMatchaSunbeam", hintKey: "filmAtmoMatchaSunbeamHint" }),
  aurora: Object.freeze({ id: "aurora", nameKey: "filmAtmoAurora", hintKey: "filmAtmoAuroraHint" }),
  starlight: Object.freeze({ id: "starlight", nameKey: "filmAtmoStarlight", hintKey: "filmAtmoStarlightHint" }),
  darkroom: Object.freeze({ id: "darkroom", nameKey: "filmAtmoDarkroom", hintKey: "filmAtmoDarkroomHint" }),
  ambient: Object.freeze({ id: "ambient", nameKey: "filmAtmoAmbient", hintKey: "filmAtmoAmbientHint" }),
  default: Object.freeze({ id: "default", nameKey: "filmAtmoDefault", hintKey: "filmAtmoDefaultHint" }),
});

export function isBrightAtmosphere(atmosphere) {
  return BRIGHT_ATMOSPHERE_IDS.includes(String(atmosphere || ""));
}

export const CURATED_CLOCK_FONTS = Object.freeze([
  "Bahnschrift Light",
  "Bodoni MT",
  "Artifakt Element Thin",
  "Sitka Display",
  "Garamond",
  "Century Gothic",
  "Segoe UI Variable Display Light",
  "Georgia",
  "Cascadia Mono Light",
]);

function fsEsc(v) {
  return String(v ?? "")
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&#39;");
}

function fsQuoteFont(name) {
  const clean = String(name || "").replace(/["';\\<>]/g, "").trim();
  return clean ? `"${clean}"` : "";
}

export function resolveUiFontStack(uiFont) {
  const custom = fsQuoteFont(uiFont);
  if (custom) {
    if (String(uiFont).trim() === "狸叶黑体") {
      return '"LuminaLiYe", "狸叶黑体", "LeeeafHei", "Microsoft YaHei UI", sans-serif';
    }
    return `${custom}, "Microsoft YaHei UI", "Segoe UI Variable Display", sans-serif`;
  }
  return '"Segoe UI Variable Display", "Segoe UI Variable Text", "Microsoft YaHei UI", sans-serif';
}

export function resolveClockFontStack(clockStyle = "liquid-glass", customClockFont = "") {
  const preset = CLOCK_STYLE_PRESETS[clockStyle] || CLOCK_STYLE_PRESETS["liquid-glass"];
  const custom = fsQuoteFont(customClockFont);
  if (custom) {
    return `${custom}, ${preset.fallbackStack}`;
  }
  return preset.fallbackStack;
}

export function applyGlobalUiFont(uiFont) {
  if (typeof document === "undefined" || !document.documentElement) return;
  const stack = resolveUiFontStack(uiFont);
  document.documentElement.style.setProperty("--lumina-ui-font", stack);
}

export function parseLocalDateTimeMs(isoStr) {
  const raw = String(isoStr || "").trim();
  if (!raw) return null;
  const m = raw.match(
    /^(\d{4})-(\d{1,2})-(\d{1,2})(?:[T\s](\d{1,2}):(\d{1,2})(?::(\d{1,2}))?)?$/,
  );
  if (m) {
    const dt = new Date(
      Number(m[1]),
      Number(m[2]) - 1,
      Number(m[3]),
      Number(m[4] || 0),
      Number(m[5] || 0),
      Number(m[6] || 0),
    );
    const ms = dt.getTime();
    return Number.isFinite(ms) ? ms : null;
  }
  const fallback = Date.parse(raw);
  return Number.isFinite(fallback) ? fallback : null;
}

export function computeLoveElapsed(startIso, nowDate = new Date(), locale = "zh-CN") {
  const startMs = parseLocalDateTimeMs(startIso);
  if (startMs === null) {
    return { valid: false, days: 0, hours: 0, minutes: 0, seconds: 0, hmsText: "", sinceText: "" };
  }
  const nowMs = nowDate instanceof Date ? nowDate.getTime() : Number(nowDate) || Date.now();
  const diffSec = Math.max(0, Math.floor((nowMs - startMs) / 1000));
  const days = Math.floor(diffSec / 86400);
  const hours = Math.floor((diffSec % 86400) / 3600);
  const minutes = Math.floor((diffSec % 3600) / 60);
  const seconds = diffSec % 60;
  const p2 = (n) => String(n).padStart(2, "0");

  const startDt = new Date(startMs);
  const sinceText = `Since ${startDt.getFullYear()}.${p2(startDt.getMonth() + 1)}.${p2(startDt.getDate())} ${p2(startDt.getHours())}:${p2(startDt.getMinutes())}:${p2(startDt.getSeconds())}`;
  const hmsText =
    locale === "zh-CN"
      ? `${p2(hours)}时 ${p2(minutes)}分 ${p2(seconds)}秒`
      : `${p2(hours)}h ${p2(minutes)}m ${p2(seconds)}s`;

  return { valid: true, days, hours, minutes, seconds, hmsText, sinceText };
}

function buildSprocketStripHtml() {
  return '<div class="film-sprockets" aria-hidden="true"></div>';
}

function buildFilmTrackMarkup(urls, opts) {
  // Ensure enough frames to cover wide 2560px monitors smoothly without gaps
  let pool = urls.slice();
  while (pool.length > 0 && pool.length < opts.minPool) {
    pool = pool.concat(urls);
  }
  const doubled = pool.concat(pool);
  const animName = opts.dir === "right" ? "luminaFilmScrollRight" : "luminaFilmScrollLeft";
  const dur = Math.max(12, Math.round((opts.baseDur / opts.speed) * 100) / 100);
  const cells = doubled
    .map((src, i) => {
      const codeNum = String((i % urls.length) + 1).padStart(2, "0");
      return `
        <div class="film-cell" style="width:${opts.cellW}px;">
          ${buildSprocketStripHtml()}
          <div class="film-code"><span>${fsEsc(opts.prefix)}</span><span>${codeNum}A</span></div>
          <div class="film-photo-box" style="height:${opts.cellH}px;">
            <img src="${fsEsc(src)}" alt="" decoding="async" draggable="false" />
          </div>
          <div class="film-code"><span>35MM</span><span>▸ ${codeNum}</span></div>
          ${buildSprocketStripHtml()}
        </div>`;
    })
    .join("");

  return `<div class="film-track ${opts.stripClass}" data-film-anim="${animName}" data-film-dir="${opts.dir}" data-film-dur="${dur}" style="--film-anim:${animName};--film-dur:${dur}s;">${cells}</div>`;
}

function buildFilmAtmosphereHtml(atmosphere, style, urls) {
  const atmo = ALL_ATMOSPHERE_IDS.includes(atmosphere) ? atmosphere : "default";

  // Style B is daylight cream paper; keep its native warm cream base unless overridden by a bright/custom atmosphere.
  if (atmo === "default" || (style === "B" && !isBrightAtmosphere(atmo))) {
    return `<div class="film-bg film-bg-${style}"></div>`;
  }

  if (isBrightAtmosphere(atmo)) {
    return `
      <div class="film-atmo film-atmo-${atmo}" data-atmo="${atmo}">
        <div class="atmo-bright-w1"></div>
        <div class="atmo-bright-w2"></div>
        <div class="atmo-bright-prism"></div>
      </div>
    `;
  }

  if (atmo === "aurora") {
    return `
      <div class="film-atmo film-atmo-aurora" data-atmo="aurora">
        <div class="atmo-aurora-w1" data-atmo-drift="1"></div>
        <div class="atmo-aurora-w2" data-atmo-drift="2"></div>
        <div class="atmo-prism-ray"></div>
      </div>
    `;
  }

  if (atmo === "starlight") {
    return `
      <div class="film-atmo film-atmo-starlight" data-atmo="starlight">
        <div class="atmo-star-beam"></div>
        <div class="atmo-star-field"></div>
      </div>
    `;
  }

  if (atmo === "darkroom") {
    return `
      <div class="film-atmo film-atmo-darkroom" data-atmo="darkroom">
        <div class="atmo-leak-left"></div>
        <div class="atmo-leak-right"></div>
        <div class="atmo-flare-halo"></div>
        <div class="atmo-anamorphic-flare"></div>
      </div>
    `;
  }

  // Ambient Photo Soft Glow (uses up to 4 real photos in static heavily-softened backdrop, zero 240Hz blur animation)
  const picks = urls.slice(0, 4);
  while (picks.length > 0 && picks.length < 4) picks.push(urls[picks.length % urls.length]);
  return `
    <div class="film-atmo film-atmo-ambient" data-atmo="ambient">
      <div class="atmo-ambient-grid">
        ${picks.map((src) => `<img src="${fsEsc(src)}" alt="" decoding="async" draggable="false" />`).join("")}
      </div>
      <div class="atmo-ambient-veil"></div>
    </div>
  `;
}

// Ordinary occlusion changes only what the OS presents, not the animation clock.
// A monotonic active-time clock advances even when the browser skips frames.
export function createFilmstripMotionClock() {
  let accumulated = 0, distance = 0, rate = 1;
  let startedAt = null;
  const delta = (now) => startedAt === null ? 0 : Math.max(0, now - startedAt);
  const settle = (now) => {
    const dt = delta(now);
    accumulated += dt;
    distance += dt * rate;
  };
  return {
    setRunning(now, running) {
      if (running && startedAt === null) startedAt = now;
      else if (!running && startedAt !== null) {
        settle(now);
        startedAt = null;
      }
    },
    setRate(now, speed) {
      const next = Math.max(0.3, Math.min(2.5, Number(speed) || 1));
      if (rate === next) return;
      settle(now);
      if (startedAt !== null) startedAt = now;
      rate = next;
    },
    elapsed(now) { return accumulated + delta(now); },
    distance(now) { return distance + delta(now) * rate; },
  };
}

export function filmstripOffset(halfWidth, durationSeconds, elapsedMs, direction, phase = 0) {
  const turns = elapsedMs / 1000 / Math.max(1, durationSeconds);
  const progress = ((phase + (direction === "right" ? -turns : turns)) % 1 + 1) % 1;
  return -halfWidth * progress;
}

export function resolveFilmstripPaused(filmstripCfg, { sessionInteractive = true, fullscreen = false } = {}) {
  const active = Boolean(filmstripCfg?.enabled && Array.isArray(filmstripCfg.photos) && filmstripCfg.photos.length > 0);
  return !active || Boolean(filmstripCfg?.paused) || !sessionInteractive ||
    (filmstripCfg?.pauseOnFullscreen !== false && fullscreen);
}

export function buildFilmstripLayerHtml(filmstripCfg, baseUrl = "https://filmstrip.lumina.local/") {
  if (!filmstripCfg || !filmstripCfg.enabled) return "";
  const photos = Array.isArray(filmstripCfg.photos) ? filmstripCfg.photos : [];
  const urls = photos
    .map((p) => {
      if (typeof p === "string") return p;
      if (p?.url) return String(p.url);
      if (p?.fileName) return `${baseUrl}${encodeURIComponent(String(p.fileName))}`;
      return "";
    })
    .filter(Boolean);

  if (urls.length === 0) return "";

  const style = ["A", "B", "C", "D"].includes(filmstripCfg.style) ? filmstripCfg.style : "C";
  const atmosphere = filmstripCfg.atmosphere || "default";
  const speed = Math.max(0.3, Math.min(2.5, Number(filmstripCfg.speed) || 1.0));
  const scale = Math.max(0.75, Math.min(1.45, Number(filmstripCfg.scale) || 1.0));
  const sc = (px) => Math.round(px * scale);
  const half = Math.max(1, Math.ceil(urls.length / 2));
  const topSet = urls.slice(0, half);
  const botSet = urls.length > 1 ? urls.slice(half) : urls;
  const brightAtmo = isBrightAtmosphere(atmosphere);
  const stripClass = brightAtmo
    ? `film-strip-daylight film-strip-${atmosphere}`
    : style === "B"
      ? "film-strip-cream"
      : "film-strip-dark";
  const bgHtml = buildFilmAtmosphereHtml(atmosphere, style, urls);

  if (style === "A" || style === "B") {
    return `
      ${bgHtml}
      <div class="film-band film-band-top">
        ${buildFilmTrackMarkup(topSet, {
          stripClass,
          cellW: sc(356),
          cellH: sc(244),
          baseDur: 78,
          speed,
          dir: "right",
          prefix: brightAtmo || style === "B" ? "FUJI 200" : "PORTRA 400",
          holes: 9,
          minPool: 6,
        })}
      </div>
      <div class="film-band film-band-bot">
        ${buildFilmTrackMarkup(botSet, {
          stripClass,
          cellW: sc(356),
          cellH: sc(244),
          baseDur: 84,
          speed,
          dir: "left",
          prefix: brightAtmo || style === "B" ? "MEMORY" : "KODAK 5219",
          holes: 9,
          minPool: 6,
        })}
      </div>
      ${brightAtmo ? "" : '<div class="film-grain"></div>'}
    `;
  }

  if (style === "C") {
    const diagExtra = brightAtmo ? ` film-band-bright film-band-bright-${atmosphere}` : "";
    return `
      ${bgHtml}
      <div class="film-band film-band-diag-top${diagExtra}">
        ${buildFilmTrackMarkup(topSet, {
          stripClass: brightAtmo ? stripClass : "film-strip-dark",
          cellW: sc(392),
          cellH: sc(276),
          baseDur: 82,
          speed,
          dir: "left",
          prefix: brightAtmo ? "FUJI 200" : "CINE 800T",
          holes: 10,
          minPool: 6,
        })}
      </div>
      <div class="film-band film-band-diag-bot${diagExtra}">
        ${buildFilmTrackMarkup(botSet, {
          stripClass: brightAtmo ? stripClass : "film-strip-dark",
          cellW: sc(392),
          cellH: sc(276),
          baseDur: 76,
          speed,
          dir: "right",
          prefix: "PORTRA 400",
          holes: 10,
          minPool: 6,
        })}
      </div>
      ${brightAtmo ? "" : '<div class="film-diag-glow"></div><div class="film-grain"></div>'}
    `;
  }

  // Style D: Widescreen Panorama Strip
  return `
    ${bgHtml}
    <div class="film-band film-band-wide">
      ${buildFilmTrackMarkup(urls, {
        stripClass: "film-strip-dark",
        cellW: sc(480),
        cellH: sc(650),
        baseDur: 138,
        speed,
        dir: "left",
        prefix: "PANAVISION 35",
        holes: 13,
        minPool: 8,
      })}
    </div>
    <div class="film-wide-scrim"></div>
    <div class="film-grain"></div>
  `;
}
