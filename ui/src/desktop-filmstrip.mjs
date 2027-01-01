// Pure shared helpers for Dynamic Filmstrip Backdrop, Independent Clock Typography,
// Global UI Font Application, Desktop Template Registry, and Live Relationship Counter.

import { t } from "./i18n.mjs";

export const DESKTOP_TEMPLATE_IDS = Object.freeze([
  "classic",
  "chrono-obsidian",
  "chrono-silver",
]);

export const DESKTOP_TEMPLATE_PRESETS = Object.freeze({
  classic: Object.freeze({
    id: "classic",
    nameKey: "tplClassicName",
    hintKey: "tplClassicHint",
  }),
  "chrono-obsidian": Object.freeze({
    id: "chrono-obsidian",
    nameKey: "tplChronoObsidianName",
    hintKey: "tplChronoObsidianHint",
  }),
  "chrono-silver": Object.freeze({
    id: "chrono-silver",
    nameKey: "tplChronoSilverName",
    hintKey: "tplChronoSilverHint",
  }),
});

export function normalizeDesktopTemplate(value) {
  const clean = String(value || "").trim();
  return DESKTOP_TEMPLATE_IDS.includes(clean) ? clean : "classic";
}

export function isChronoTemplate(value) {
  const tpl = normalizeDesktopTemplate(value);
  return tpl === "chrono-obsidian" || tpl === "chrono-silver";
}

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

const CHRONO_SAMPLE_FRAMES = Object.freeze([
  {
    code: "10A",
    stock: "PORTRA 400",
    aspect: 0.89,
    svg: `<svg viewBox="0 0 360 225" preserveAspectRatio="xMidYMid slice" xmlns="http://www.w3.org/2000/svg"><defs><linearGradient id="cafr1" x1="0" y1="0" x2="0.8" y2="1"><stop offset="0%" stop-color="#2D6EB5"/><stop offset="48%" stop-color="#8BC4EE"/><stop offset="100%" stop-color="#F5DFD6"/></linearGradient><radialGradient id="cafr1s" cx="76%" cy="24%" r="46%"><stop offset="0%" stop-color="#FFFDF5" stop-opacity="0.96"/><stop offset="100%" stop-color="#FFFDF5" stop-opacity="0"/></radialGradient></defs><rect width="360" height="225" fill="url(#cafr1)"/><rect width="360" height="225" fill="url(#cafr1s)"/><ellipse cx="82" cy="160" rx="122" ry="44" fill="#FFFFFF" opacity="0.72"/><ellipse cx="248" cy="170" rx="146" ry="50" fill="#FFFFFF" opacity="0.84"/><path d="M0 186 Q110 158 216 176 T360 166 L360 225 L0 225 Z" fill="#1E3A5F" opacity="0.28"/><circle cx="272" cy="54" r="18" fill="#FFFFFF" opacity="0.78"/></svg>`,
  },
  {
    code: "11A",
    stock: "PORTRA 400",
    aspect: 1.2,
    svg: `<svg viewBox="0 0 360 225" preserveAspectRatio="xMidYMid slice" xmlns="http://www.w3.org/2000/svg"><defs><linearGradient id="cafr2" x1="0" y1="0" x2="0.2" y2="1"><stop offset="0%" stop-color="#1E2949"/><stop offset="38%" stop-color="#8E4469"/><stop offset="68%" stop-color="#E47E5E"/><stop offset="100%" stop-color="#F7C788"/></linearGradient><radialGradient id="cafr2s" cx="54%" cy="62%" r="36%"><stop offset="0%" stop-color="#FFF4D6" stop-opacity="0.96"/><stop offset="100%" stop-color="#FDBA74" stop-opacity="0"/></radialGradient></defs><rect width="360" height="225" fill="url(#cafr2)"/><rect width="360" height="225" fill="url(#cafr2s)"/><circle cx="194" cy="138" r="26" fill="#FFF7DF" opacity="0.94"/><rect y="148" width="360" height="77" fill="#141827" opacity="0.72"/><ellipse cx="194" cy="160" rx="68" ry="4.5" fill="#FDE68A" opacity="0.78"/><ellipse cx="194" cy="174" rx="44" ry="3" fill="#FDBA74" opacity="0.56"/></svg>`,
  },
  {
    code: "12A",
    stock: "CINESTILL 800T",
    aspect: 0.89,
    svg: `<svg viewBox="0 0 360 225" preserveAspectRatio="xMidYMid slice" xmlns="http://www.w3.org/2000/svg"><defs><linearGradient id="cafr3" x1="0" y1="0" x2="1" y2="1"><stop offset="0%" stop-color="#0A1228"/><stop offset="52%" stop-color="#1D356A"/><stop offset="100%" stop-color="#603D7D"/></linearGradient></defs><rect width="360" height="225" fill="url(#cafr3)"/><circle cx="54" cy="38" r="1.5" fill="#FFF"/><circle cx="122" cy="26" r="1.2" fill="#FFF"/><circle cx="204" cy="46" r="1.8" fill="#FFF"/><circle cx="296" cy="34" r="1.6" fill="#FFF"/><circle cx="232" cy="136" r="40" fill="#F59E0B" opacity="0.32"/><circle cx="114" cy="152" r="32" fill="#38BDF8" opacity="0.28"/><path d="M0 168 L48 148 L88 164 L138 134 L188 160 L242 142 L298 158 L360 146 L360 225 L0 225 Z" fill="#070B14" opacity="0.82"/></svg>`,
  },
  {
    code: "13A",
    stock: "FUJI PRO 400H",
    aspect: 1.2,
    svg: `<svg viewBox="0 0 360 225" preserveAspectRatio="xMidYMid slice" xmlns="http://www.w3.org/2000/svg"><defs><linearGradient id="cafr4" x1="0" y1="0" x2="1" y2="1"><stop offset="0%" stop-color="#D9729D"/><stop offset="50%" stop-color="#F6CDD6"/><stop offset="100%" stop-color="#76A4DF"/></linearGradient></defs><rect width="360" height="225" fill="url(#cafr4)"/><circle cx="116" cy="86" r="38" fill="#FFF5F7" opacity="0.58"/><circle cx="256" cy="64" r="22" fill="#FFF5F7" opacity="0.4"/><path d="M0 162 Q92 126 196 156 T360 138 L360 225 L0 225 Z" fill="#3F2E56" opacity="0.45"/><path d="M0 186 Q126 158 248 182 T360 172 L360 225 L0 225 Z" fill="#231936" opacity="0.65"/></svg>`,
  },
  {
    code: "14A",
    stock: "KODAK GOLD",
    aspect: 0.89,
    svg: `<svg viewBox="0 0 360 225" preserveAspectRatio="xMidYMid slice" xmlns="http://www.w3.org/2000/svg"><defs><linearGradient id="cafr5" x1="0" y1="0" x2="0.6" y2="1"><stop offset="0%" stop-color="#5B3B2B"/><stop offset="48%" stop-color="#B87A4B"/><stop offset="100%" stop-color="#EED1A5"/></linearGradient></defs><rect width="360" height="225" fill="url(#cafr5)"/><path d="M40 0 L165 0 L260 225 L115 225 Z" fill="#FFF8E7" opacity="0.18"/><circle cx="132" cy="88" r="46" fill="#FEF3C7" opacity="0.44"/><circle cx="242" cy="116" r="34" fill="#FDE68A" opacity="0.34"/><path d="M0 176 Q140 152 270 174 T360 162 L360 225 L0 225 Z" fill="#2A1B14" opacity="0.62"/></svg>`,
  },
  {
    code: "15A",
    stock: "CELADON 200",
    aspect: 1.2,
    svg: `<svg viewBox="0 0 360 225" preserveAspectRatio="xMidYMid slice" xmlns="http://www.w3.org/2000/svg"><defs><linearGradient id="cafr6" x1="0" y1="0" x2="0" y2="1"><stop offset="0%" stop-color="#E7E1D6"/><stop offset="56%" stop-color="#C2D2CC"/><stop offset="100%" stop-color="#6F908C"/></linearGradient></defs><rect width="360" height="225" fill="url(#cafr6)"/><circle cx="268" cy="62" r="21" fill="#D14949" opacity="0.82"/><path d="M0 148 Q78 96 164 128 T316 110 L360 124 L360 225 L0 225 Z" fill="#4C6E6B" opacity="0.58"/><path d="M0 178 Q106 134 218 164 T360 148 L360 225 L0 225 Z" fill="#253A3C" opacity="0.78"/></svg>`,
  },
]);

const CHRONO_STOCK_LABELS = Object.freeze([
  "PORTRA 400",
  "FUJI 200",
  "CINESTILL 800T",
  "PRO 400H",
  "KODAK GOLD",
  "35MM FILM",
]);

export function buildChronoFilmstripHeaderHtml(filmstripCfg, locale = "zh-CN", effectivePaused = false) {
  const fs = filmstripCfg || {};
  const photos = Array.isArray(fs.photos) ? fs.photos : [];
  const fitMode = fs.fitMode === "portrait" ? "portrait" : "natural";
  const speed = Math.max(0.4, Math.min(2.2, Number(fs.speed) || 1.0));
  const paused = Boolean(effectivePaused || fs.paused);
  const speedLabel = `${Number(speed.toFixed(1))}×`;
  const speedChoices = [0.5, 1, 2];

  return `
    <div class="chrono-gate-bar">
      <div class="chrono-gate-left">
        <span class="chrono-badge-35">35MM</span>
        <span class="chrono-gate-title">${fsEsc(t(locale, "chronoFilmTitle"))}</span>
        <span class="chrono-gate-sep" aria-hidden="true">|</span>
        <span class="chrono-gate-status" data-paused="${paused ? "true" : "false"}">
          <span class="chrono-status-dot" aria-hidden="true"></span>
          <span>${fsEsc(paused ? t(locale, "chronoFilmPaused") : `${t(locale, "chronoFilmGliding")} ${speedLabel}`)}</span>
        </span>
        ${photos.length === 0 ? `<span class="chrono-sample-pill">${fsEsc(t(locale, "chronoFilmSampleTag"))}</span>` : ""}
      </div>
      <div class="chrono-gate-controls">
        <button
          type="button"
          class="chrono-ctrl-btn chrono-ctrl-fit"
          data-act="chrono-toggle-fit"
          title="${fsEsc(t(locale, "chronoFilmFitTip"))}"
        >${fsEsc(t(locale, fitMode === "portrait" ? "chronoFilmFitPortrait" : "chronoFilmFitNatural"))}</button>
        <span class="chrono-ctrl-div" aria-hidden="true"></span>
        ${speedChoices
          .map((sp) => {
            const active = Math.abs(speed - sp) < 0.16;
            return `<button type="button" class="chrono-ctrl-btn" data-act="chrono-set-speed" data-speed="${sp}" aria-pressed="${active ? "true" : "false"}">${sp}×</button>`;
          })
          .join("")}
        <button
          type="button"
          class="chrono-ctrl-btn chrono-ctrl-dir"
          data-act="chrono-flip-dir"
          title="${fsEsc(t(locale, "chronoFilmDirTip"))}"
        >⇄</button>
        <button
          type="button"
          class="chrono-ctrl-btn chrono-ctrl-play"
          data-act="ctx-film-pause"
          data-paused="${paused ? "true" : "false"}"
        >${fsEsc(t(locale, paused ? "chronoFilmResumeBtn" : "chronoFilmPauseBtn"))}</button>
        <button
          type="button"
          class="chrono-ctrl-btn chrono-ctrl-add"
          data-act="ctx-film-add"
        >${fsEsc(t(locale, "chronoFilmAddBtn"))}</button>
      </div>
    </div>
  `;
}

export function buildChronoFilmstripHtml(
  filmstripCfg,
  baseUrl = "https://filmstrip.lumina.local/",
  locale = "zh-CN",
  effectivePaused = false,
) {
  const fs = filmstripCfg || {};
  const photos = Array.isArray(fs.photos) ? fs.photos : [];
  const fitMode = fs.fitMode === "portrait" ? "portrait" : "natural";
  const reverse = Boolean(fs.reverse);
  const dir = reverse ? "right" : "left";
  const animName = reverse ? "luminaFilmScrollRight" : "luminaFilmScrollLeft";
  const dur = 44;

  const urls = photos
    .map((p) => {
      if (typeof p === "string") return p;
      if (p?.url) return String(p.url);
      if (p?.fileName) return `${baseUrl}${encodeURIComponent(String(p.fileName))}`;
      return "";
    })
    .filter(Boolean);

  let halfCells = "";
  if (urls.length > 0) {
    const minFrames = Math.max(urls.length, 8);
    const items = [];
    for (let i = 0; i < minFrames; i++) {
      const src = urls[i % urls.length];
      const code = `${10 + (i % 36)}A`;
      const stock = CHRONO_STOCK_LABELS[i % CHRONO_STOCK_LABELS.length];
      const defaultAspect = fitMode === "portrait" ? "0.857" : "0.82";
      items.push(`
        <div class="chrono-film-cell">
          <div class="chrono-edge-top"><span>▸ ${code}</span><span class="chrono-edge-stock">${stock}</span></div>
          <div class="chrono-photo-box" data-fit-mode="${fitMode}" style="--chrono-aspect:${defaultAspect};">
            <img class="chrono-photo-img" src="${fsEsc(src)}" alt="" decoding="async" draggable="false" />
          </div>
          <div class="chrono-edge-bot"><span>35MM</span><span>${code}</span></div>
        </div>
      `);
    }
    halfCells = items.join("");
  } else {
    const items = [];
    for (let i = 0; i < 8; i++) {
      const sample = CHRONO_SAMPLE_FRAMES[i % CHRONO_SAMPLE_FRAMES.length];
      const aspect = fitMode === "portrait" ? 0.857 : sample.aspect;
      items.push(`
        <div class="chrono-film-cell">
          <div class="chrono-edge-top"><span>▸ ${sample.code}</span><span class="chrono-edge-stock">${sample.stock}</span></div>
          <div class="chrono-photo-box" data-fit-mode="${fitMode}" style="--chrono-aspect:${aspect};">
            ${sample.svg}
          </div>
          <div class="chrono-edge-bot"><span>35MM</span><span>${sample.code}</span></div>
        </div>
      `);
    }
    halfCells = items.join("");
  }

  const halfMarkup = `
    <div class="chrono-film-half">
      <div class="chrono-sprocket chrono-sprocket-top" aria-hidden="true"></div>
      ${halfCells}
      <div class="chrono-sprocket chrono-sprocket-bot" aria-hidden="true"></div>
    </div>
  `;

  return `
    ${buildChronoFilmstripHeaderHtml(fs, locale, effectivePaused)}
    <div
      class="chrono-film-viewport"
      data-act="ctx-film-pause"
      title="${fsEsc(t(locale, "chronoFilmClickTip"))}"
    >
      <div
        class="film-track chrono-film-track"
        data-film-anim="${animName}"
        data-film-dir="${dir}"
        data-film-dur="${dur}"
        style="--film-anim:${animName};--film-dur:${dur}s;"
      >${halfMarkup}${halfMarkup}</div>
    </div>
  `;
}
