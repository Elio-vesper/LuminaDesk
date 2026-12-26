export const MATERIAL_PRESETS = Object.freeze({
  obsidian: Object.freeze({
    id: "obsidian",
    nameKey: "matObsidian",
    hintKey: "matObsidianHint",
    defaultHex: "#000000",
    defaultOpacity: 96,
    blurPx: 0,
    satPct: 100,
  }),
  smoked: Object.freeze({
    id: "smoked",
    nameKey: "matSmoked",
    hintKey: "matSmokedHint",
    defaultHex: "#101622",
    defaultOpacity: 74,
    blurPx: 22,
    satPct: 145,
  }),
  pearl: Object.freeze({
    id: "pearl",
    nameKey: "matPearl",
    hintKey: "matPearlHint",
    defaultHex: "#F4F7FC",
    defaultOpacity: 80,
    blurPx: 24,
    satPct: 160,
  }),
  crystal: Object.freeze({
    id: "crystal",
    nameKey: "matCrystal",
    hintKey: "matCrystalHint",
    defaultHex: "#1A2233",
    defaultOpacity: 44,
    blurPx: 28,
    satPct: 185,
  }),
});

export const CURATED_SWATCHES = Object.freeze([
  Object.freeze({ hex: "#000000", labelKey: "swatchObsidian" }),
  Object.freeze({ hex: "#111827", labelKey: "swatchSlate" }),
  Object.freeze({ hex: "#1E1B4B", labelKey: "swatchIndigo" }),
  Object.freeze({ hex: "#3B1732", labelKey: "swatchPlum" }),
  Object.freeze({ hex: "#F4F7FC", labelKey: "swatchPearl" }),
  Object.freeze({ hex: "#FDF2F8", labelKey: "swatchSakura" }),
  Object.freeze({ hex: "#ECFEFF", labelKey: "swatchGlacier" }),
]);

export function sanitizeHex(hex, fallback = "#000000") {
  const raw = String(hex ?? "").trim().replace(/^#/, "");
  if (/^[0-9a-fA-F]{3}$/.test(raw)) {
    return (
      "#" +
      raw
        .split("")
        .map((c) => c + c)
        .join("")
        .toUpperCase()
    );
  }
  if (/^[0-9a-fA-F]{6}$/.test(raw)) {
    return "#" + raw.toUpperCase();
  }
  return fallback;
}

export function hexToRgb(hex) {
  const safe = sanitizeHex(hex, "#000000").slice(1);
  const num = Number.parseInt(safe, 16);
  return {
    r: (num >> 16) & 255,
    g: (num >> 8) & 255,
    b: num & 255,
  };
}

export function rgbToHsl({ r, g, b }) {
  const rn = Math.max(0, Math.min(255, r)) / 255;
  const gn = Math.max(0, Math.min(255, g)) / 255;
  const bn = Math.max(0, Math.min(255, b)) / 255;
  const max = Math.max(rn, gn, bn);
  const min = Math.min(rn, gn, bn);
  const delta = max - min;
  const l = (max + min) / 2;

  let h = 0;
  let s = 0;
  if (delta !== 0) {
    s = delta / (1 - Math.abs(2 * l - 1));
    if (max === rn) {
      h = ((gn - bn) / delta) % 6;
    } else if (max === gn) {
      h = (bn - rn) / delta + 2;
    } else {
      h = (rn - gn) / delta + 4;
    }
    h = Math.round(h * 60);
    if (h < 0) h += 360;
  }

  return {
    h: Math.round(h),
    s: Math.round(s * 100),
    l: Math.round(l * 100),
  };
}

export function hslToHex({ h, s, l }) {
  const hn = ((Number(h) || 0) % 360 + 360) % 360;
  const sn = Math.max(0, Math.min(100, Number(s) || 0)) / 100;
  const ln = Math.max(0, Math.min(100, Number(l) || 0)) / 100;

  const c = (1 - Math.abs(2 * ln - 1)) * sn;
  const x = c * (1 - Math.abs(((hn / 60) % 2) - 1));
  const m = ln - c / 2;

  let rp = 0;
  let gp = 0;
  let bp = 0;
  if (hn < 60) [rp, gp, bp] = [c, x, 0];
  else if (hn < 120) [rp, gp, bp] = [x, c, 0];
  else if (hn < 180) [rp, gp, bp] = [0, c, x];
  else if (hn < 240) [rp, gp, bp] = [0, x, c];
  else if (hn < 300) [rp, gp, bp] = [x, 0, c];
  else [rp, gp, bp] = [c, 0, x];

  const toHex = (v) =>
    Math.round((v + m) * 255)
      .toString(16)
      .padStart(2, "0")
      .toUpperCase();
  return `#${toHex(rp)}${toHex(gp)}${toHex(bp)}`;
}

export function relativeLuminance({ r, g, b }) {
  const toLin = (c) => {
    const v = Math.max(0, Math.min(255, c)) / 255;
    return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4);
  };
  return 0.2126 * toLin(r) + 0.7152 * toLin(g) + 0.0722 * toLin(b);
}

export function computeMaterialTokens(appearance = {}, transparencyEnabled = true) {
  const preset = MATERIAL_PRESETS[appearance?.material] || MATERIAL_PRESETS.obsidian;
  const tintHex = sanitizeHex(appearance?.tintHex, preset.defaultHex);
  const rawOpacity = Number(appearance?.opacity);
  const opacity = Number.isFinite(rawOpacity)
    ? Math.max(35, Math.min(100, Math.round(rawOpacity)))
    : preset.defaultOpacity;

  const rgb = hexToRgb(tintHex);
  const alpha = opacity / 100;
  const lum = relativeLuminance(rgb);
  const isLightSurface = lum > 0.44 && opacity >= 55;
  const useNativeAcrylic = Boolean(transparencyEnabled) && preset.blurPx > 0 && opacity < 96;

  // Win32 ACCENT_POLICY.GradientColor uses packed 0xAABBGGRR
  const acrylicAlphaByte = Math.max(0x28, Math.min(0xeb, Math.round(alpha * 255)));
  const tintArgb =
    ((acrylicAlphaByte << 24) | (rgb.b << 16) | (rgb.g << 8) | rgb.r) >>> 0;

  // When native Acrylic paints the blurred backdrop behind the HWND, keep CSS shell tint light so it doesn't double-darken
  const cssAlpha = useNativeAcrylic ? Math.min(0.28, alpha * 0.32) : alpha;
  const bg = `rgba(${rgb.r}, ${rgb.g}, ${rgb.b}, ${cssAlpha.toFixed(3)})`;

  const cssVars = isLightSurface
    ? {
        "--island-bg": bg,
        "--island-rim": "rgba(15, 23, 42, 0.16)",
        "--island-catchlight": "rgba(255, 255, 255, 0.88)",
        "--island-shadow":
          "0 10px 26px rgba(15, 23, 42, 0.15), 0 2px 6px rgba(15, 23, 42, 0.09), inset 0 1px 0 rgba(255, 255, 255, 0.88)",
        "--island-idle-shadow":
          "0 2px 6px rgba(15, 23, 42, 0.14), inset 0 1px 0 rgba(255, 255, 255, 0.88)",
        "--island-surface": "rgba(15, 23, 42, 0.055)",
        "--island-surface-hover": "rgba(15, 23, 42, 0.095)",
        "--island-tab-active": "rgba(255, 255, 255, 0.90)",
        "--island-divider": "rgba(15, 23, 42, 0.10)",
        "--island-ink-primary": "#0F172A",
        "--island-ink-body": "#1E293B",
        "--island-ink-muted": "#475569",
        "--island-switch-off": "rgba(15, 23, 42, 0.22)",
        "--island-focus": "#0284C7",
        "--island-lens-bg": "radial-gradient(circle at 35% 35%, #475569 0%, #1E293B 65%, #0F172A 100%)",
      }
    : {
        "--island-bg": bg,
        "--island-rim":
          preset.id === "crystal" ? "rgba(255, 255, 255, 0.34)" : "rgba(232, 238, 245, 0.18)",
        "--island-catchlight": "rgba(255, 255, 255, 0.20)",
        "--island-shadow":
          "0 10px 26px rgba(0, 0, 0, 0.34), 0 2px 6px rgba(0, 0, 0, 0.24), inset 0 1px 0 rgba(255, 255, 255, 0.20)",
        "--island-idle-shadow":
          "0 2px 5px rgba(0, 0, 0, 0.24), inset 0 1px 0 rgba(255, 255, 255, 0.20)",
        "--island-surface":
          preset.id === "crystal" ? "rgba(255, 255, 255, 0.11)" : "rgba(255, 255, 255, 0.075)",
        "--island-surface-hover": "rgba(255, 255, 255, 0.14)",
        "--island-tab-active": "rgba(255, 255, 255, 0.17)",
        "--island-divider": "rgba(232, 238, 245, 0.10)",
        "--island-ink-primary": "#F8FAFC",
        "--island-ink-body": "#E2E8F0",
        "--island-ink-muted": "#A3B1C6",
        "--island-switch-off": "rgba(255, 255, 255, 0.22)",
        "--island-focus": "#38BDF8",
        "--island-lens-bg": "radial-gradient(circle at 35% 35%, #2D3748 0%, #0E131D 62%, #05070C 100%)",
      };

  return {
    presetId: preset.id,
    tintHex,
    opacity,
    isLightSurface,
    useNativeAcrylic,
    tintArgb,
    cssVars,
  };
}
