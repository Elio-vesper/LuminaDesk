import assert from "node:assert/strict";
import test from "node:test";
import { readFileSync } from "node:fs";
import {
  CLOCK_STYLE_PRESETS,
  DESKTOP_TEMPLATE_PRESETS,
  FILMSTRIP_ATMO_PRESETS,
  FILMSTRIP_STYLE_PRESETS,
  buildChronoFilmstripHtml,
  buildFilmstripLayerHtml,
  computeLoveElapsed,
  isBrightAtmosphere,
  isChronoTemplate,
  normalizeDesktopTemplate,
  resolveClockFontStack,
  resolveUiFontStack,
  resolveFilmstripPaused,
  createFilmstripMotionClock,
  filmstripOffset,
} from "../src/desktop-filmstrip.mjs";
import { DEFAULT_CONFIG, normalizeConfig } from "../src/state-machine.mjs";

test("computeLoveElapsed calculates exact days, hours, minutes, and seconds", () => {
  const now = new Date(2025, 6, 15, 22, 45, 30);
  const res = computeLoveElapsed("2025-06-15T10:30:00", now, "zh-CN");
  assert.equal(res.valid, true);
  assert.equal(res.days, 30);
  assert.equal(res.hours, 12);
  assert.equal(res.minutes, 15);
  assert.equal(res.seconds, 30);
  assert.equal(res.hmsText, "12时 15分 30秒");
  assert.equal(res.sinceText, "Since 2025.06.15 10:30:00");
});

test("computeLoveElapsed safely handles empty or invalid start dates", () => {
  assert.equal(computeLoveElapsed("", new Date()).valid, false);
  assert.equal(computeLoveElapsed("not-a-date", new Date()).valid, false);
});

test("resolveUiFontStack and resolveClockFontStack keep UI font and Clock font strictly independent", () => {
  const uiStack = resolveUiFontStack("狸叶黑体");
  assert.match(uiStack, /"LuminaLiYe"/);
  assert.match(uiStack, /"狸叶黑体"/);

  const defaultLiquid = resolveClockFontStack("liquid-glass", "");
  assert.match(defaultLiquid, /Bahnschrift Light/);
  assert.doesNotMatch(defaultLiquid, /狸叶黑体/);

  const customClock = resolveClockFontStack("editorial-serif", "Garamond");
  assert.ok(customClock.startsWith('"Garamond"'));
  assert.match(customClock, /Bodoni MT/);
});

test("buildFilmstripLayerHtml builds diagonal style C and returns empty when disabled or no photos", () => {
  assert.equal(buildFilmstripLayerHtml({ enabled: false, style: "C", photos: [{ fileName: "a.jpg" }] }), "");
  assert.equal(buildFilmstripLayerHtml({ enabled: true, style: "C", photos: [] }), "");

  const html = buildFilmstripLayerHtml(
    {
      enabled: true,
      style: "C",
      speed: 1.0,
      photos: [{ fileName: "p1.jpg" }, { fileName: "p2.jpg" }],
    },
    "https://filmstrip.lumina.local/",
  );
  assert.match(html, /film-bg-C/);
  assert.match(html, /film-band-diag-top/);
  assert.match(html, /film-band-diag-bot/);
  assert.match(html, /https:\/\/filmstrip\.lumina\.local\/p1\.jpg/);
  assert.match(html, /luminaFilmScrollLeft/);
  assert.match(html, /luminaFilmScrollRight/);
  assert.match(html, /width:392px;/);
  assert.match(html, /height:276px;/);

  const bigger = buildFilmstripLayerHtml(
    {
      enabled: true,
      style: "C",
      speed: 1.0,
      scale: 1.25,
      photos: [{ fileName: "p1.jpg" }],
    },
    "https://filmstrip.lumina.local/",
  );
  assert.match(bigger, /width:490px;/);
  assert.match(bigger, /height:345px;/);
});

test("normalizeConfig preserves defaults and sanitizes filmstrip, clock, UI font, and loveTimer fields", () => {
  assert.equal(DEFAULT_CONFIG.desktop.clockStyle, "liquid-glass");
  assert.equal(DEFAULT_CONFIG.desktop.filmstrip.style, "C");
  assert.equal(DEFAULT_CONFIG.desktop.filmstrip.enabled, false);
  assert.equal(DEFAULT_CONFIG.desktop.loveTimer.enabled, false);

  const cfg = normalizeConfig({
    appearance: { uiFont: "狸叶黑体" },
    desktop: {
      clockStyle: "editorial-serif",
      clockFont: "Bodoni MT",
      loveTimer: { enabled: true, startIso: "2025-06-15T10:30:00", label: "与你相伴的第", mode: "full" },
      filmstrip: {
        enabled: true,
        style: "C",
        speed: 9.5,
        paused: false,
        pauseOnFullscreen: true,
        watchFolder: "D:\\Photos",
        photos: [{ id: "1", fileName: "frame_1.jpg", sourceName: "a.jpg", addedAt: 100 }],
      },
    },
  });
  assert.equal(cfg.appearance.uiFont, "狸叶黑体");
  assert.equal(cfg.desktop.clockStyle, "editorial-serif");
  assert.equal(cfg.desktop.clockFont, "Bodoni MT");
  assert.equal(cfg.desktop.loveTimer.enabled, true);
  assert.equal(cfg.desktop.filmstrip.style, "C");
  assert.equal(cfg.desktop.filmstrip.speed, 2.2);
  assert.equal(cfg.desktop.filmstrip.photos.length, 1);
  assert.ok(Object.keys(CLOCK_STYLE_PRESETS).includes("liquid-glass"));
  assert.ok(Object.keys(FILMSTRIP_STYLE_PRESETS).includes("C"));
  assert.ok(Object.keys(FILMSTRIP_ATMO_PRESETS).includes("aurora"));
});

test("buildFilmstripLayerHtml renders Aurora Prism and other atmospheres cleanly and sanitizes config", () => {
  const auroraHtml = buildFilmstripLayerHtml(
    {
      enabled: true,
      style: "C",
      atmosphere: "aurora",
      photos: [{ fileName: "p1.jpg" }],
    },
    "https://filmstrip.lumina.local/",
  );
  assert.match(auroraHtml, /film-atmo-aurora/);
  assert.match(auroraHtml, /atmo-aurora-w1/);
  assert.match(auroraHtml, /atmo-aurora-w2/);
  assert.match(auroraHtml, /atmo-prism-ray/);
  assert.doesNotMatch(auroraHtml, /film-bg-C/);

  const starlightHtml = buildFilmstripLayerHtml({
    enabled: true,
    style: "C",
    atmosphere: "starlight",
    photos: [{ fileName: "p1.jpg" }],
  });
  assert.match(starlightHtml, /film-atmo-starlight/);

  const cfgOk = normalizeConfig({ desktop: { filmstrip: { atmosphere: "aurora" } } });
  assert.equal(cfgOk.desktop.filmstrip.atmosphere, "aurora");
  const cfgBad = normalizeConfig({ desktop: { filmstrip: { atmosphere: "unknown" } } });
  assert.equal(cfgBad.desktop.filmstrip.atmosphere, "default");

  // Bright daylight atmospheres + bespoke daylight clock styles
  assert.equal(isBrightAtmosphere("sky-azure"), true);
  assert.equal(isBrightAtmosphere("mint-prism"), true);
  assert.equal(isBrightAtmosphere("aurora"), false);

  const skyHtml = buildFilmstripLayerHtml(
    { enabled: true, style: "C", atmosphere: "sky-azure", photos: [{ fileName: "p1.jpg" }] },
    "https://filmstrip.lumina.local/",
  );
  assert.match(skyHtml, /film-atmo-sky-azure/);
  assert.match(skyHtml, /film-strip-sky-azure/);
  assert.match(skyHtml, /film-band-bright-sky-azure/);

  const skyCfg = normalizeConfig({
    desktop: { clockStyle: "sky-crystal", filmstrip: { atmosphere: "sky-azure" } },
  });
  assert.equal(skyCfg.desktop.clockStyle, "sky-crystal");
  assert.equal(skyCfg.desktop.filmstrip.atmosphere, "sky-azure");
  assert.match(resolveClockFontStack("sky-crystal", ""), /Century Gothic/);
});

test("continuous high-refresh filmstrip ignores ordinary window occlusion but respects deliberate pauses", () => {
  const cfg = { enabled: true, photos: [{ fileName: "p.jpg" }], paused: false, pauseOnFullscreen: true };
  assert.equal(resolveFilmstripPaused(cfg, { desktopOccluded: true }), false);
  assert.equal(resolveFilmstripPaused(cfg, { sessionInteractive: false }), true);
  assert.equal(resolveFilmstripPaused(cfg, { fullscreen: true }), true);
  assert.equal(resolveFilmstripPaused({ ...cfg, pauseOnFullscreen: false }, { fullscreen: true }), false);
  assert.equal(resolveFilmstripPaused({ ...cfg, paused: true }), true);
  assert.equal(resolveFilmstripPaused({ ...cfg, enabled: false }), true);
  assert.equal(resolveFilmstripPaused({ ...cfg, photos: [] }), true);
});

test("filmstrip tracks scroll via continuous compositor transform, not a 30fps JS loop", () => {
  const css = readFileSync(new URL("../src/desktop.css", import.meta.url), "utf8");
  const main = readFileSync(new URL("../src/desktop-main.mjs", import.meta.url), "utf8");
  assert.match(css, /animation: var\(--film-anim\) var\(--film-dur\) linear infinite/);
  assert.match(css, /@keyframes luminaFilmScrollLeft[\s\S]*?translate3d\(-50%, 0, 0\)/);
  assert.match(css, /data-paused="true"[\s\S]*?animation-play-state: paused/);
  assert.doesNotMatch(main, /startFilmTicker|filmRafId|dt >= 33/);
});

test("monotonic filmstrip clock advances during a renderer gap and pauses only when requested", () => {
  const clock = createFilmstripMotionClock();
  clock.setRunning(100, true);
  assert.equal(clock.elapsed(10100), 10000);
  clock.setRunning(10100, false);
  assert.equal(clock.elapsed(15100), 10000);
  clock.setRunning(15100, true);
  assert.equal(clock.elapsed(16100), 11000);
  assert.equal(filmstripOffset(1000, 10, 5000, "left"), -500);
  assert.equal(filmstripOffset(1000, 10, 15000, "left"), -500);
  assert.equal(filmstripOffset(1000, 10, 2500, "right"), -750);
});

test("high-refresh driver retains a wall-clock fallback independent from focus", () => {
  const main = readFileSync(new URL("../src/desktop-main.mjs", import.meta.url), "utf8");
  assert.match(main, /motionRaf = requestAnimationFrame\(onFrame\)/);
  assert.match(main, /setTimeout\(onTimer, rafStalled \? 8 : 32\)/);
  assert.match(main, /motionClock\.elapsed\(now\)/);
  assert.match(main, /filmstrip\.motionSample/);
});

test("desktop template schema defaults to classic and sanitizes Chrono-Atelier Obsidian and Silver finishes", () => {
  assert.equal(DEFAULT_CONFIG.desktop.template, "classic");
  assert.equal(DEFAULT_CONFIG.desktop.filmstrip.fitMode, "natural");
  assert.equal(DEFAULT_CONFIG.desktop.filmstrip.reverse, false);
  assert.deepEqual(Object.keys(DESKTOP_TEMPLATE_PRESETS), ["classic", "chrono-obsidian", "chrono-silver"]);

  assert.equal(normalizeDesktopTemplate(undefined), "classic");
  assert.equal(normalizeDesktopTemplate("bogus-theme"), "classic");
  assert.equal(normalizeDesktopTemplate("chrono-obsidian"), "chrono-obsidian");
  assert.equal(normalizeDesktopTemplate("chrono-silver"), "chrono-silver");
  assert.equal(isChronoTemplate("classic"), false);
  assert.equal(isChronoTemplate("chrono-obsidian"), true);
  assert.equal(isChronoTemplate("chrono-silver"), true);

  const legacy = normalizeConfig({ desktop: { showClock: true } });
  assert.equal(legacy.desktop.template, "classic");
  assert.equal(legacy.desktop.filmstrip.fitMode, "natural");
  assert.equal(legacy.desktop.filmstrip.reverse, false);

  const obs = normalizeConfig({
    desktop: {
      template: "chrono-obsidian",
      filmstrip: { fitMode: "portrait", reverse: true },
    },
  });
  assert.equal(obs.desktop.template, "chrono-obsidian");
  assert.equal(obs.desktop.filmstrip.fitMode, "portrait");
  assert.equal(obs.desktop.filmstrip.reverse, true);

  const bad = normalizeConfig({
    desktop: {
      template: "invalid",
      filmstrip: { fitMode: "stretch", reverse: 0 },
    },
  });
  assert.equal(bad.desktop.template, "classic");
  assert.equal(bad.desktop.filmstrip.fitMode, "natural");
  assert.equal(bad.desktop.filmstrip.reverse, false);
});

test("buildChronoFilmstripHtml renders sample reel when empty and auto-aspect real photos with controls", () => {
  const sampleHtml = buildChronoFilmstripHtml({ photos: [] }, "https://filmstrip.lumina.local/", "zh-CN", false);
  assert.match(sampleHtml, /chrono-sample-pill/);
  assert.match(sampleHtml, /chrono-film-track/);
  assert.match(sampleHtml, /data-act="chrono-toggle-fit"/);
  assert.match(sampleHtml, /data-act="chrono-set-speed"/);
  assert.match(sampleHtml, /data-act="chrono-flip-dir"/);
  assert.match(sampleHtml, /data-act="ctx-film-pause"/);
  assert.match(sampleHtml, /data-act="ctx-film-add"/);
  assert.match(sampleHtml, /data-film-dir="left"/);

  const realHtml = buildChronoFilmstripHtml(
    {
      fitMode: "portrait",
      reverse: true,
      speed: 2,
      photos: [{ fileName: "selfie_01.jpg" }],
    },
    "https://filmstrip.lumina.local/",
    "en-US",
    false,
  );
  assert.doesNotMatch(realHtml, /chrono-sample-pill/);
  assert.match(realHtml, /https:\/\/filmstrip\.lumina\.local\/selfie_01\.jpg/);
  assert.match(realHtml, /class="chrono-photo-img"/);
  assert.match(realHtml, /data-fit-mode="portrait"/);
  assert.match(realHtml, /data-film-dir="right"/);
});
