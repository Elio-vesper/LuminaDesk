import {
  CLOCK_STYLE_PRESETS,
  CURATED_CLOCK_FONTS,
  DESKTOP_TEMPLATE_PRESETS,
  FILMSTRIP_ATMO_PRESETS,
  FILMSTRIP_STYLE_PRESETS,
  applyGlobalUiFont,
  isChronoTemplate,
  normalizeDesktopTemplate,
} from "./desktop-filmstrip.mjs";
import { resolveLocale, t } from "./i18n.mjs";
import { BUILTIN_NOTIF_PRESETS, pickAccentColor } from "./message-parser.mjs";
import { buildRunningAppsView, normalizeExeKey } from "./running-apps.mjs";
import { DEFAULT_CONFIG, normalizeConfig } from "./state-machine.mjs";
import {
  CURATED_SWATCHES,
  MATERIAL_PRESETS,
  hexToRgb,
  hslToHex,
  rgbToHsl,
  sanitizeHex,
} from "./theme-engine.mjs";

const SAFE_ICON_RE = /^data:image\/(?:png|jpeg|webp|x-icon);base64,[A-Za-z0-9+/=]+$/;

function esc(v) {
  return String(v ?? "")
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&#39;");
}

function renderMiniIcon(name, iconDataUri, fallbackEmoji = "") {
  const uri = String(iconDataUri || "").trim();
  if (SAFE_ICON_RE.test(uri)) {
    return `<img src="${esc(uri)}" alt="" draggable="false" />`;
  }
  if (fallbackEmoji) return fallbackEmoji;
  return esc(String(name || "?").trim().slice(0, 1).toUpperCase() || "?");
}

export async function bootSettingsApp() {
  const rootEl = document.getElementById("settings-root");
  if (!rootEl) return;

  const state = {
    osLocale: navigator.language || "zh-CN",
    config: normalizeConfig(DEFAULT_CONFIG),
    section: "island", // island | modules | filmstrip | dock | notif | running
    startupEnabled: false,
    startupBusy: false,
    startupError: "",
    discoveredNotifApps: [],
    installedApps: [],
    installedFonts: [],
    filmstripBaseUrl: "https://filmstrip.lumina.local/",
    runningView: { curated: [], otherRunning: [], allRunning: [] },
    latestWindows: [],
    latestTray: [],
    notifSearch: "",
    dockSearch: "",
    newFolderTitle: "",
    layoutResetFeedback: false,
  };

  let seq = 5000;
  const pending = new Map();
  let saveTimer = null;

  function callHost(cmd, payload = {}) {
    if (!window.chrome?.webview) return Promise.resolve(null);
    const id = seq++;
    return new Promise((resolve) => {
      pending.set(id, resolve);
      window.chrome.webview.postMessage({ id, cmd, payload });
      setTimeout(() => {
        if (pending.has(id)) {
          pending.delete(id);
          resolve(null);
        }
      }, cmd === "startup.set" ? 45000 : 10000);
    });
  }

  function scheduleSave(nextCfg) {
    state.config = normalizeConfig(nextCfg);
    if (saveTimer) clearTimeout(saveTimer);
    saveTimer = setTimeout(() => {
      saveTimer = null;
      callHost("config.save", { config: state.config });
    }, 60);
  }

  function getLocale() {
    return resolveLocale(state.config.ui.language, state.osLocale);
  }

  function recomputeRunning() {
    state.runningView = buildRunningAppsView(
      state.latestWindows,
      state.latestTray,
      state.config.runningApps,
      getLocale(),
    );
  }

  if (window.chrome?.webview) {
    window.chrome.webview.addEventListener("message", (ev) => {
      let msg;
      try {
        msg = typeof ev.data === "string" ? JSON.parse(ev.data) : ev.data;
      } catch {
        return;
      }
      if (!msg || typeof msg !== "object") return;
      if (msg.type === "response" && pending.has(msg.id)) {
        const fn = pending.get(msg.id);
        pending.delete(msg.id);
        fn(msg.error ? null : msg.result);
      } else if (msg.type === "event") {
        if (msg.event === "settings.navigate" && msg.payload?.section) {
          const sec = msg.payload.section;
          state.section = ["island", "modules", "filmstrip", "dock", "notif", "running"].includes(sec)
            ? sec
            : "island";
          refreshDynamicLists(state.section);
          renderFull();
        } else if (msg.event === "config.changed" && msg.payload) {
          state.config = normalizeConfig(msg.payload);
          recomputeRunning();
          patchActivePaneOrRender();
        } else if (msg.event === "runningApps.changed" && msg.payload) {
          state.latestWindows = Array.isArray(msg.payload.windows) ? msg.payload.windows : [];
          state.latestTray = Array.isArray(msg.payload.trayProcesses) ? msg.payload.trayProcesses : [];
          recomputeRunning();
          if (state.section === "running") patchRunningList();
        }
      }
    });
  }

  async function refreshDynamicLists(sec) {
    if (sec === "notif") {
      const apps = await callHost("notifications.discover", {});
      if (Array.isArray(apps)) {
        state.discoveredNotifApps = apps;
        if (state.section === "notif") patchNotifCandidates();
      }
    } else if (sec === "running") {
      const snap = await callHost("apps.refresh", {});
      if (snap) {
        state.latestWindows = Array.isArray(snap.windows) ? snap.windows : [];
        state.latestTray = Array.isArray(snap.trayProcesses) ? snap.trayProcesses : [];
        recomputeRunning();
        if (state.section === "running") patchRunningList();
      }
    } else if (sec === "dock") {
      const apps = await callHost("desktop.discoverApps", {});
      if (Array.isArray(apps)) {
        state.installedApps = apps;
        if (state.section === "dock") patchDockCandidates();
      }
    }
  }

  function renderIslandSection(locale) {
    const app = state.config.appearance;
    const hsl = rgbToHsl(hexToRgb(app.tintHex));
    const langPref = state.config.ui.language;

    return `
      <h1 class="set-page-title">${esc(t(locale, "secAppearance"))}</h1>
      <div>
        <div class="set-sec-title">${esc(t(locale, "materialHeading"))}</div>
        <div class="set-mat-grid">
          ${Object.values(MATERIAL_PRESETS)
            .map(
              (m) => `
                <button type="button" class="set-mat-btn" data-act="set-material" data-val="${m.id}" aria-pressed="${app.material === m.id ? "true" : "false"}">
                  <span class="set-mat-name">${esc(t(locale, m.nameKey))}</span>
                  <span class="set-mat-hint">${esc(t(locale, m.hintKey))}</span>
                </button>
              `,
            )
            .join("")}
        </div>
      </div>

      <div class="set-card set-card-pad">
        <div class="set-swatch-head">
          <span class="set-sec-title" style="margin:0">${esc(t(locale, "customColorHeading"))}</span>
          <input type="text" class="set-input set-hex-input" data-input="tint-hex" value="${esc(app.tintHex)}" maxlength="7" />
        </div>
        <div class="set-swatches">
          ${CURATED_SWATCHES.map(
            (sw) => `
              <button type="button" class="set-swatch" data-act="set-swatch" data-val="${sw.hex}" aria-label="${esc(t(locale, sw.labelKey))}" aria-pressed="${app.tintHex.toUpperCase() === sw.hex ? "true" : "false"}" style="background:${sw.hex}"></button>
            `,
          ).join("")}
        </div>
        <div class="set-sliders-2col">
          <label class="set-slider-block">
            <span class="set-slider-head"><span>${esc(t(locale, "hueLabel"))}</span><span class="set-slider-val" data-readout="hue">${hsl.h}°</span></span>
            <input type="range" class="set-range" data-slider="hue" min="0" max="360" value="${hsl.h}" />
          </label>
          <label class="set-slider-block">
            <span class="set-slider-head"><span>${esc(t(locale, "satLabel"))}</span><span class="set-slider-val" data-readout="sat">${hsl.s}%</span></span>
            <input type="range" class="set-range" data-slider="sat" min="0" max="100" value="${hsl.s}" />
          </label>
          <label class="set-slider-block">
            <span class="set-slider-head"><span>${esc(t(locale, "lightLabel"))}</span><span class="set-slider-val" data-readout="light">${hsl.l}%</span></span>
            <input type="range" class="set-range" data-slider="light" min="0" max="100" value="${hsl.l}" />
          </label>
          <label class="set-slider-block">
            <span class="set-slider-head"><span>${esc(t(locale, "opacityLabel"))}</span><span class="set-slider-val" data-readout="opacity">${app.opacity}%</span></span>
            <input type="range" class="set-range" data-slider="opacity" min="35" max="100" value="${app.opacity}" />
          </label>
        </div>
      </div>

      <div class="set-card set-card-pad">
        <div class="set-sliders-2col">
          <label class="set-slider-block">
            <span class="set-slider-head"><span>${esc(t(locale, "scaleLabel"))}</span><span class="set-slider-val" data-readout="scale">${Math.round(app.scale * 100)}%</span></span>
            <input type="range" class="set-range" data-slider="scale" min="85" max="140" step="1" value="${Math.round(app.scale * 100)}" />
          </label>
          <label class="set-slider-block">
            <span class="set-slider-head"><span>${esc(t(locale, "idleLengthLabel"))}</span><span class="set-slider-val" data-readout="idleLength">${Math.round(app.idleLength * 100)}%</span></span>
            <input type="range" class="set-range" data-slider="idleLength" min="80" max="180" step="1" value="${Math.round(app.idleLength * 100)}" />
          </label>
        </div>
      </div>

      <div class="set-card">
        <div class="set-row">
          <span class="set-row-label">${esc(t(locale, "languageLabel"))}</span>
          <div class="set-btn-row">
            ${[
              ["auto", "langAuto"],
              ["zh-CN", "langZh"],
              ["en-US", "langEn"],
            ]
              .map(
                ([val, k]) => `
                  <button type="button" class="set-btn" data-act="set-lang" data-val="${val}" aria-pressed="${langPref === val ? "true" : "false"}">${esc(t(locale, k))}</button>
                `,
              )
              .join("")}
          </div>
        </div>
        <div class="set-row">
          <span class="set-row-label">${esc(t(locale, "startupLabel"))}</span>
          <button type="button" class="set-switch" role="switch" data-act="toggle-startup" ${state.startupBusy ? "disabled" : ""} aria-busy="${state.startupBusy}" aria-checked="${state.startupEnabled ? "true" : "false"}"><span class="set-switch-thumb"></span></button>
        </div>
        ${state.startupError ? `<p role="alert">${esc(state.startupError)}</p>` : ""}
        <div class="set-row">
          <span class="set-row-label">${esc(t(locale, "resetAppearance"))}</span>
          <button type="button" class="set-btn" data-act="reset-appearance">${esc(t(locale, "resetAppearance"))}</button>
        </div>
      </div>
    `;
  }

  function renderModulesSection(locale) {
    const mods = state.config.modules;
    const desk = state.config.desktop;
    const desktopTemplate = normalizeDesktopTemplate(desk.template);
    const chronoActive = isChronoTemplate(desktopTemplate);
    const desktopMat = state.config.appearance.desktopMaterial || "transparent";
    const desktopMats = [
      { id: "transparent", nameKey: "matTransparent", hintKey: "matTransparentHint" },
      ...Object.values(MATERIAL_PRESETS),
    ];
    const folders = desk.folders || [];
    const uiFont = state.config.appearance.uiFont || "";
    const clockStyle = desk.clockStyle || "liquid-glass";
    const clockFont = desk.clockFont || "";
    const lt = desk.loveTimer || { enabled: false, startIso: "", label: "与你相伴的第", mode: "full" };

    const uiFontOptions = Array.from(
      new Set(["狸叶黑体", "MiSans", "Noto Sans SC", "Microsoft YaHei UI", ...state.installedFonts.filter((f) => /狸|黑|宋|楷|MiSans|Noto|YaHei|Segoe/i.test(f))]),
    );
    const clockFontOptions = Array.from(
      new Set([...CURATED_CLOCK_FONTS, ...state.installedFonts.filter((f) => /Bodoni|Bahnschrift|Artifakt|Sitka|Garamond|Georgia|Century|Perpetua|Baskerville|Cascadia|Segoe UI Variable/i.test(f))]),
    );

    const switches = [
      ["desktopCanvas", "modDesktopCanvas", Boolean(mods.desktopCanvas), "toggle-module"],
      ["showClock", "modShowClock", Boolean(desk.showClock), "toggle-desk-widget"],
      ["showCalendar", "modShowCalendar", Boolean(desk.showCalendar), "toggle-desk-widget"],
      ["hideNativeDesktopIcons", "modHideNativeIcons", Boolean(mods.hideNativeDesktopIcons), "toggle-module"],
      ["hideNativeTaskbar", "modHideNativeTaskbar", Boolean(mods.hideNativeTaskbar), "toggle-module"],
    ];

    return `
      <h1 class="set-page-title">${esc(t(locale, "secModules"))}</h1>
      <p class="set-hint">${esc(t(locale, chronoActive ? "desktopChronoHint" : "desktopDragHint"))}</p>

      <div>
        <div class="set-sec-title">${esc(t(locale, "desktopTemplateHeading"))}</div>
        <div class="set-mat-grid">
          ${Object.values(DESKTOP_TEMPLATE_PRESETS)
            .map(
              (tpl) => `
                <button type="button" class="set-mat-btn" data-act="set-desktop-template" data-val="${tpl.id}" aria-pressed="${desktopTemplate === tpl.id ? "true" : "false"}">
                  <span class="set-mat-name">${esc(t(locale, tpl.nameKey))}</span>
                  <span class="set-mat-hint">${esc(t(locale, tpl.hintKey))}</span>
                </button>
              `,
            )
            .join("")}
        </div>
      </div>

      ${chronoActive ? "" : `
      <div>
        <div class="set-sec-title">${esc(t(locale, "desktopMaterialHeading"))}</div>
        <div class="set-mat-grid">
          ${desktopMats
            .map(
              (m) => `
                <button type="button" class="set-mat-btn" data-act="set-desktop-mat" data-val="${m.id}" aria-pressed="${desktopMat === m.id ? "true" : "false"}">
                  <span class="set-mat-name">${esc(t(locale, m.nameKey))}</span>
                  <span class="set-mat-hint">${esc(t(locale, m.hintKey))}</span>
                </button>
              `,
            )
            .join("")}
        </div>
      </div>

      ${desktopMat === "transparent" ? `
        <div class="set-card">
          <div class="set-row">
            <span class="set-row-label">${esc(t(locale, "transparentInkHeading"))}</span>
            <div class="set-btn-row">
              <button type="button" class="set-btn" data-act="set-ink" data-val="light" aria-pressed="${desk.transparentInk !== "dark" ? "true" : "false"}">${esc(t(locale, "inkLight"))}</button>
              <button type="button" class="set-btn" data-act="set-ink" data-val="dark" aria-pressed="${desk.transparentInk === "dark" ? "true" : "false"}">${esc(t(locale, "inkDark"))}</button>
            </div>
          </div>
        </div>
      ` : ""}`}

      <div class="set-card">
        <div class="set-row">
          <span class="set-row-label">${esc(t(locale, "uiFontHeading"))}</span>
          <select class="set-select" data-select="ui-font">
            <option value="" ${!uiFont ? "selected" : ""}>${esc(t(locale, "uiFontSystemDefault"))}</option>
            ${uiFontOptions.map((fn) => `<option value="${esc(fn)}" ${uiFont === fn ? "selected" : ""}>${esc(fn)}</option>`).join("")}
          </select>
        </div>
        <div class="set-row">
          <span class="set-row-label">${esc(t(locale, "clockFontHeading"))}</span>
          <select class="set-select" data-select="clock-font">
            <option value="" ${!clockFont ? "selected" : ""}>${esc(t(locale, "clockFontPresetAuto"))}</option>
            ${clockFontOptions.map((fn) => `<option value="${esc(fn)}" ${clockFont === fn ? "selected" : ""}>${esc(fn)}</option>`).join("")}
          </select>
        </div>
      </div>

      ${chronoActive ? "" : `
      <div>
        <div class="set-sec-title">${esc(t(locale, "clockStyleHeading"))}</div>
        <div class="set-mat-grid">
          ${Object.values(CLOCK_STYLE_PRESETS)
            .map(
              (c) => `
                <button type="button" class="set-mat-btn" data-act="set-clock-style" data-val="${c.id}" aria-pressed="${clockStyle === c.id ? "true" : "false"}">
                  <span class="set-mat-name">${esc(t(locale, c.nameKey))}</span>
                  <span class="set-mat-hint">${esc(t(locale, c.hintKey))}</span>
                </button>
              `,
            )
            .join("")}
        </div>
      </div>`}

      <div class="set-card">
        <div class="set-row">
          <span class="set-row-label">${esc(t(locale, "loveTimerEnable"))}</span>
          <button type="button" class="set-switch" role="switch" data-act="toggle-love-timer" aria-checked="${lt.enabled ? "true" : "false"}"><span class="set-switch-thumb"></span></button>
        </div>
        <div class="set-row">
          <span class="set-row-label">${esc(t(locale, "loveTimerStart"))}</span>
          <input type="datetime-local" step="1" class="set-input" style="max-width:228px" data-input="love-start" value="${esc(lt.startIso || "")}" />
        </div>
        <div class="set-row">
          <span class="set-row-label">${esc(t(locale, "loveTimerLabel"))}</span>
          <input type="text" class="set-input" style="max-width:228px" data-input="love-label" value="${esc(lt.label || "")}" maxlength="28" />
        </div>
        <div class="set-row">
          <span class="set-row-label">${esc(t(locale, "loveTimerMode"))}</span>
          <div class="set-btn-row">
            <button type="button" class="set-btn" data-act="set-love-mode" data-val="full" aria-pressed="${lt.mode !== "minimal" ? "true" : "false"}">${esc(t(locale, "loveTimerFull"))}</button>
            <button type="button" class="set-btn" data-act="set-love-mode" data-val="minimal" aria-pressed="${lt.mode === "minimal" ? "true" : "false"}">${esc(t(locale, "loveTimerMinimal"))}</button>
          </div>
        </div>
      </div>

      ${chronoActive ? "" : `
      <div class="set-card">
        <div class="set-row">
          <div class="set-row-text">
            <span class="set-row-label">${esc(t(locale, "desktopLockLayout"))}</span>
            <span class="set-row-sub">${esc(t(locale, "desktopLockLayoutSub"))}</span>
          </div>
          <button type="button" class="set-switch" role="switch" data-act="toggle-desk-widget" data-key="locked" aria-checked="${desk.locked ? "true" : "false"}"><span class="set-switch-thumb"></span></button>
        </div>
        <div class="set-row">
          <div class="set-row-text">
            <span class="set-row-label">${esc(t(locale, "desktopResetLayout"))}</span>
            <span class="set-row-sub">${esc(t(locale, "desktopResetLayoutSub"))}</span>
          </div>
          <button type="button" class="set-btn set-btn-primary" data-act="reset-layout">${esc(t(locale, state.layoutResetFeedback ? "desktopResetDone" : "desktopResetBtn"))}</button>
        </div>
      </div>`}

      <div class="set-card">
        ${switches
          .map(
            ([key, labelKey, checked, act]) => `
              <div class="set-row">
                <span class="set-row-label">${esc(t(locale, labelKey))}</span>
                <button type="button" class="set-switch" role="switch" data-act="${act}" data-key="${key}" aria-checked="${checked ? "true" : "false"}"><span class="set-switch-thumb"></span></button>
              </div>
            `,
          )
          .join("")}
      </div>

      <div class="set-card set-card-pad">
        <div class="set-sec-title" style="margin:0">${esc(t(locale, "desktopFoldersHeading"))}</div>
        <div class="set-inline-form">
          <input type="text" class="set-input" data-input="new-folder-title" value="${esc(state.newFolderTitle)}" placeholder="${esc(t(locale, "desktopFolderNamePlaceholder"))}" />
          <button type="button" class="set-btn set-btn-primary" style="white-space:nowrap" data-act="add-dir-folder">+ ${esc(t(locale, "desktopBindRealFolder"))}</button>
          <button type="button" class="set-btn" style="white-space:nowrap" data-act="add-app-group">+ ${esc(t(locale, "desktopCreateAppGroup"))}</button>
        </div>
        <div class="set-card" style="background:rgba(0,0,0,0.18)">
          ${folders.length === 0
            ? `<div class="set-empty">${esc(t(locale, "desktopEmptyFolder"))}</div>`
            : folders
                .map(
                  (f) => `
                    <div class="set-row">
                      <div class="set-row-left">
                        <span class="set-icon-box">${f.kind === "directory" ? "📁" : "🧩"}</span>
                        <div class="set-row-text">
                          <span class="set-row-label">${esc(f.title)}</span>
                          <span class="set-row-sub">${esc(f.kind === "directory" ? f.path || "" : t(locale, "desktopKindApps"))}</span>
                        </div>
                      </div>
                      <button type="button" class="set-btn set-btn-danger" data-act="delete-desk-folder" data-id="${esc(f.id)}">${esc(t(locale, "desktopDeleteFolder"))}</button>
                    </div>
                  `,
                )
                .join("")}
        </div>
      </div>
    `;
  }

  function buildDockCandidatesHtml(locale) {
    const q = state.dockSearch.trim().toLowerCase();
    const pinnedSet = new Set(
      (state.config.dock.pinnedApps || []).map((a) => normalizeExeKey(a.targetPath)),
    );
    const list = state.installedApps.filter((a) => !q || a.name.toLowerCase().includes(q));
    if (list.length === 0) {
      return `<div class="set-empty">${esc(t(locale, "notifNoMatch"))}</div>`;
    }
    return list
      .slice(0, 60)
      .map((app) => {
        const isPinned = pinnedSet.has(normalizeExeKey(app.targetPath));
        return `
          <div class="set-row">
            <div class="set-row-left">
              <span class="set-icon-box">${renderMiniIcon(app.name, app.iconDataUri)}</span>
              <div class="set-row-text">
                <span class="set-row-label">${esc(app.name)}</span>
                <span class="set-row-sub">${esc(app.targetPath)}</span>
              </div>
            </div>
            <button type="button" class="set-btn ${isPinned ? "" : "set-btn-primary"}" data-act="${isPinned ? "dock-remove-path" : "dock-add-installed"}" data-name="${esc(app.name)}" data-path="${esc(app.targetPath)}">
              ${esc(isPinned ? t(locale, "dockPinnedBadge") : t(locale, "dockPinBtn"))}
            </button>
          </div>
        `;
      })
      .join("");
  }

  function renderFilmstripSection(locale) {
    const fs = state.config.desktop.filmstrip || {
      enabled: false,
      style: "C",
      speed: 1.0,
      paused: false,
      pauseOnFullscreen: true,
      watchFolder: "",
      photos: [],
    };
    const photos = Array.isArray(fs.photos) ? fs.photos : [];
    const speedPct = Math.round((Number(fs.speed) || 1.0) * 100);
    const scalePct = Math.round((Number(fs.scale) || 1.0) * 100);

    return `
      <h1 class="set-page-title">${esc(t(locale, "secFilmstrip"))}</h1>

      <div class="set-card">
        <div class="set-row">
          <div class="set-row-text">
            <span class="set-row-label">${esc(t(locale, "filmEnableLabel"))}</span>
            <span class="set-row-sub">${esc(t(locale, "filmEnableSub"))}</span>
          </div>
          <button type="button" class="set-switch" role="switch" data-act="toggle-film-flag" data-key="enabled" aria-checked="${fs.enabled ? "true" : "false"}"><span class="set-switch-thumb"></span></button>
        </div>
        <div class="set-row">
          <span class="set-row-label">${esc(t(locale, "filmPausedLabel"))}</span>
          <button type="button" class="set-switch" role="switch" data-act="toggle-film-flag" data-key="paused" aria-checked="${fs.paused ? "true" : "false"}"><span class="set-switch-thumb"></span></button>
        </div>
        <div class="set-row">
          <span class="set-row-label">${esc(t(locale, "filmPauseFsLabel"))}</span>
          <button type="button" class="set-switch" role="switch" data-act="toggle-film-flag" data-key="pauseOnFullscreen" aria-checked="${fs.pauseOnFullscreen !== false ? "true" : "false"}"><span class="set-switch-thumb"></span></button>
        </div>
      </div>

      <div>
        <div class="set-sec-title">${esc(t(locale, "filmStyleHeading"))}</div>
        <div class="set-mat-grid">
          ${Object.values(FILMSTRIP_STYLE_PRESETS)
            .map(
              (s) => `
                <button type="button" class="set-mat-btn" data-act="set-film-style" data-val="${s.id}" aria-pressed="${(fs.style || "C") === s.id ? "true" : "false"}">
                  <span class="set-mat-name">${esc(t(locale, s.nameKey))}</span>
                  <span class="set-mat-hint">${esc(t(locale, s.hintKey))}</span>
                </button>
              `,
            )
            .join("")}
        </div>
      </div>

      <div>
        <div class="set-sec-title">${esc(t(locale, "filmAtmoHeading"))}</div>
        <div class="set-mat-grid">
          ${Object.values(FILMSTRIP_ATMO_PRESETS)
            .map(
              (a) => `
                <button type="button" class="set-mat-btn" data-act="set-film-atmo" data-val="${a.id}" aria-pressed="${(fs.atmosphere || "default") === a.id ? "true" : "false"}">
                  <span class="set-mat-name">${esc(t(locale, a.nameKey))}</span>
                  <span class="set-mat-hint">${esc(t(locale, a.hintKey))}</span>
                </button>
              `,
            )
            .join("")}
        </div>
      </div>

      <div class="set-card set-card-pad">
        <div class="set-sliders-2col">
          <label class="set-slider-block">
            <span class="set-slider-head">
              <span>${esc(t(locale, "filmScaleLabel"))}</span>
              <span class="set-slider-val" data-readout="filmScale">${scalePct}%</span>
            </span>
            <input type="range" class="set-range" data-slider="filmScale" min="75" max="145" step="5" value="${scalePct}" />
          </label>
          <label class="set-slider-block">
            <span class="set-slider-head">
              <span>${esc(t(locale, "filmSpeedLabel"))}</span>
              <span class="set-slider-val" data-readout="filmSpeed">${(speedPct / 100).toFixed(1)}×</span>
            </span>
            <input type="range" class="set-range" data-slider="filmSpeed" min="40" max="220" step="10" value="${speedPct}" />
          </label>
        </div>
      </div>

      <div class="set-card set-card-pad">
        <div class="set-swatch-head">
          <span class="set-sec-title" style="margin:0">${esc(t(locale, "filmPhotosHeading", { count: photos.length }))}</span>
          <div class="set-btn-row">
            <button type="button" class="set-btn set-btn-primary" data-act="film-pick-photos">${esc(t(locale, "filmAddPhotosBtn"))}</button>
            <button type="button" class="set-btn" data-act="film-pick-folder">${esc(t(locale, "filmBindFolderBtn"))}</button>
          </div>
        </div>
        ${fs.watchFolder ? `
          <div class="set-row" style="padding:10px 12px;border-radius:10px;background:rgba(255,255,255,0.04)">
            <div class="set-row-text">
              <span class="set-row-label" style="font-size:12.5px">📁 ${esc(fs.watchFolder)}</span>
              <span class="set-row-sub">${esc(t(locale, "filmWatchFolderSub"))}</span>
            </div>
            <div class="set-btn-row">
              <button type="button" class="set-btn" data-act="film-sync-folder">${esc(t(locale, "filmSyncFolderBtn"))}</button>
              <button type="button" class="set-btn set-btn-danger" data-act="film-clear-folder">${esc(t(locale, "filmClearFolderBtn"))}</button>
            </div>
          </div>
        ` : ""}
        ${photos.length === 0
          ? `<div class="set-empty">${esc(t(locale, "filmEmptyHint"))}</div>`
          : `<div class="set-film-grid">
              ${photos
                .map((p, idx) => {
                  const src = `${state.filmstripBaseUrl}${encodeURIComponent(p.fileName)}`;
                  return `
                    <div class="set-film-thumb" title="${esc(p.sourceName || p.fileName)}">
                      <img src="${esc(src)}" alt="" loading="lazy" />
                      <div class="set-film-thumb-ops">
                        <div style="display:flex;gap:3px">
                          <button type="button" class="set-film-mini-btn" data-act="film-move-photo" data-idx="${idx}" data-dir="-1" ${idx === 0 ? "disabled" : ""}>‹</button>
                          <button type="button" class="set-film-mini-btn" data-act="film-move-photo" data-idx="${idx}" data-dir="1" ${idx === photos.length - 1 ? "disabled" : ""}>›</button>
                        </div>
                        <button type="button" class="set-film-mini-btn del" data-act="film-remove-photo" data-file="${esc(p.fileName)}">×</button>
                      </div>
                    </div>
                  `;
                })
                .join("")}
            </div>`}
      </div>
    `;
  }

  function renderDockSection(locale) {
    const mods = state.config.modules;
    const pinned = state.config.dock.pinnedApps || [];

    return `
      <h1 class="set-page-title">${esc(t(locale, "secDock"))}</h1>
      <div class="set-card">
        <div class="set-row">
          <span class="set-row-label">${esc(t(locale, "modDock"))}</span>
          <button type="button" class="set-switch" role="switch" data-act="toggle-module" data-key="dock" aria-checked="${mods.dock ? "true" : "false"}"><span class="set-switch-thumb"></span></button>
        </div>
        <div class="set-row">
          <span class="set-row-label">${esc(t(locale, "modAutoHideDock"))}</span>
          <button type="button" class="set-switch" role="switch" data-act="toggle-module" data-key="autoHideDock" aria-checked="${mods.autoHideDock ? "true" : "false"}"><span class="set-switch-thumb"></span></button>
        </div>
        <div class="set-row">
          <span class="set-row-label">${esc(t(locale, "modShowDockStart"))}</span>
          <button type="button" class="set-switch" role="switch" data-act="toggle-module" data-key="showDockStart" aria-checked="${mods.showDockStart !== false ? "true" : "false"}"><span class="set-switch-thumb"></span></button>
        </div>
      </div>

      <div>
        <div class="set-sec-title">${esc(t(locale, "dockPinnedHeading"))}</div>
        <div class="set-card">
          ${pinned.length === 0
            ? `<div class="set-empty">${esc(t(locale, "dockEmptyPinned"))}</div>`
            : pinned
                .map(
                  (app, idx) => `
                    <div class="set-row">
                      <div class="set-row-left">
                        <span class="set-icon-box">${renderMiniIcon(app.name, app.iconDataUri)}</span>
                        <div class="set-row-text">
                          <span class="set-row-label">${esc(app.name)}</span>
                          <span class="set-row-sub">${esc(app.targetPath)}</span>
                        </div>
                      </div>
                      <div class="set-btn-row">
                        <button type="button" class="set-btn" data-act="dock-move" data-idx="${idx}" data-dir="-1" ${idx === 0 ? "disabled" : ""}>↑</button>
                        <button type="button" class="set-btn" data-act="dock-move" data-idx="${idx}" data-dir="1" ${idx === pinned.length - 1 ? "disabled" : ""}>↓</button>
                        <button type="button" class="set-btn set-btn-danger" data-act="dock-remove" data-idx="${idx}">${esc(t(locale, "dockRemoveBtn"))}</button>
                      </div>
                    </div>
                  `,
                )
                .join("")}
        </div>
      </div>

      <div class="set-card set-card-pad">
        <div class="set-swatch-head">
          <span class="set-sec-title" style="margin:0">${esc(t(locale, "dockAddHeading"))}</span>
          <button type="button" class="set-btn set-btn-primary" data-act="dock-browse-exe">+ ${esc(t(locale, "dockBrowseExe"))}</button>
        </div>
        <input type="search" class="set-input" data-input="dock-search" value="${esc(state.dockSearch)}" placeholder="${esc(t(locale, "notifSearchPlaceholder"))}" />
        <div id="set-dock-candidates" class="set-card set-scroll-list" style="background:rgba(0,0,0,0.18)">
          ${buildDockCandidatesHtml(locale)}
        </div>
      </div>
    `;
  }

  function buildNotifCandidatesHtml(locale) {
    const q = state.notifSearch.trim().toLowerCase();
    const primaries = state.config.notifications.primaryApps || [];
    const primaryIds = new Set(primaries.map((p) => p.id));
    const primaryUmids = new Set(primaries.map((p) => (p.umidPattern || "").toLowerCase()));

    const items = [];
    for (const p of BUILTIN_NOTIF_PRESETS) {
      const label = t(locale, p.labelKey);
      if (q && !label.toLowerCase().includes(q) && !p.id.includes(q)) continue;
      items.push({ id: p.id, label, umid: p.id, color: p.color, isPrimary: primaryIds.has(p.id), matchType: "preset" });
    }
    for (const app of state.discoveredNotifApps) {
      const label = app.displayName || app.appUmid;
      const umid = app.appUmid || "";
      if (!umid) continue;
      if (q && !label.toLowerCase().includes(q) && !umid.toLowerCase().includes(q)) continue;
      const customId = `custom:${umid.toLowerCase()}`;
      const added = primaryIds.has(customId) || primaryUmids.has(umid.toLowerCase());
      items.push({ id: customId, label, umid, color: pickAccentColor(umid), isPrimary: added, matchType: "umid" });
    }

    if (items.length === 0) return `<div class="set-empty">${esc(t(locale, "notifNoMatch"))}</div>`;

    return items
      .slice(0, 60)
      .map(
        (it) => `
          <div class="set-row">
            <div class="set-row-left">
              <span class="set-icon-box" style="color:${esc(it.color)}">${esc(it.label.slice(0, 1).toUpperCase())}</span>
              <div class="set-row-text">
                <span class="set-row-label">${esc(it.label)}</span>
                <span class="set-row-sub">${esc(it.umid)}</span>
              </div>
            </div>
            <button type="button" class="set-btn ${it.isPrimary ? "" : "set-btn-primary"}" data-act="${it.isPrimary ? "notif-remove" : "notif-add"}" data-id="${esc(it.id)}" data-umid="${esc(it.umid)}" data-label="${esc(it.label)}" data-color="${esc(it.color)}">
              ${esc(it.isPrimary ? t(locale, "notifAdded") : t(locale, "notifAdd"))}
            </button>
          </div>
        `,
      )
      .join("");
  }

  function renderNotifSection(locale) {
    const n = state.config.notifications;
    return `
      <h1 class="set-page-title">${esc(t(locale, "secNotifApps"))}</h1>
      <div class="set-card">
        <div class="set-row">
          <span class="set-row-label">${esc(t(locale, "dndLabel"))}</span>
          <button type="button" class="set-switch" role="switch" data-act="toggle-notif-flag" data-key="dnd" aria-checked="${n.dnd ? "true" : "false"}"><span class="set-switch-thumb"></span></button>
        </div>
        <div class="set-row">
          <span class="set-row-label">${esc(t(locale, "fullscreenPopoutLabel"))}</span>
          <button type="button" class="set-switch" role="switch" data-act="toggle-notif-flag" data-key="fullscreenPopout" aria-checked="${n.fullscreenPopout ? "true" : "false"}"><span class="set-switch-thumb"></span></button>
        </div>
        <div class="set-row">
          <div class="set-row-text">
            <span class="set-row-label">${esc(t(locale, "otherNotifsLabel"))}</span>
            <span class="set-row-sub">${esc(t(locale, "otherNotifsSub"))}</span>
          </div>
          <button type="button" class="set-switch" role="switch" data-act="toggle-notif-flag" data-key="allowOtherApps" aria-checked="${n.allowOtherApps ? "true" : "false"}"><span class="set-switch-thumb"></span></button>
        </div>
      </div>

      <div class="set-card set-card-pad">
        <div class="set-sec-title" style="margin:0">${esc(t(locale, "notifAppsDesc"))}</div>
        <input type="search" class="set-input" data-input="notif-search" value="${esc(state.notifSearch)}" placeholder="${esc(t(locale, "notifSearchPlaceholder"))}" />
        <div id="set-notif-candidates" class="set-card set-scroll-list" style="background:rgba(0,0,0,0.18)">
          ${buildNotifCandidatesHtml(locale)}
        </div>
      </div>
    `;
  }

  function buildRunningListHtml(locale) {
    const all = state.runningView.allRunning || [];
    if (all.length === 0) return `<div class="set-empty">${esc(t(locale, "noActiveRunningList"))}</div>`;
    return all
      .map(
        (item, idx) => `
          <div class="set-row">
            <div class="set-row-left">
              <span class="set-icon-box" style="color:${esc(item.dotColor)}">${esc(item.label.slice(0, 1).toUpperCase())}</span>
              <div class="set-row-text">
                <span class="set-row-label">${esc(item.label)}</span>
                <span class="set-row-sub">${esc(item.exeKey)} · ${esc(item.statusText)}</span>
              </div>
            </div>
            <button type="button" class="set-btn ${item.isFeatured ? "set-btn-primary" : ""}" data-act="toggle-pin-running" data-idx="${idx}">
              ${esc(item.isFeatured ? t(locale, "pinnedBadge") : t(locale, "pinAction"))}
            </button>
          </div>
        `,
      )
      .join("");
  }

  function renderRunningSection(locale) {
    const cats = state.config.runningApps.categories;
    return `
      <h1 class="set-page-title">${esc(t(locale, "secRunningApps"))}</h1>
      <div class="set-card set-card-pad">
        <div class="set-sec-title" style="margin:0">${esc(t(locale, "categoryHeading"))}</div>
        <div class="set-btn-row">
          ${[
            ["chat", "catChat"],
            ["media", "catMedia"],
            ["game", "catGame"],
          ]
            .map(
              ([cat, k]) => `
                <button type="button" class="set-btn" data-act="toggle-run-cat" data-val="${cat}" aria-pressed="${cats[cat] ? "true" : "false"}">${esc(t(locale, k))}</button>
              `,
            )
            .join("")}
        </div>
      </div>
      <div class="set-card set-card-pad">
        <div class="set-sec-title" style="margin:0">${esc(t(locale, "runningAppsDesc"))}</div>
        <div id="set-running-list" class="set-card set-scroll-list" style="background:rgba(0,0,0,0.18)">
          ${buildRunningListHtml(locale)}
        </div>
      </div>
    `;
  }

  function patchDockCandidates() {
    const el = document.getElementById("set-dock-candidates");
    if (el) el.innerHTML = buildDockCandidatesHtml(getLocale());
  }

  function patchNotifCandidates() {
    const el = document.getElementById("set-notif-candidates");
    if (el) el.innerHTML = buildNotifCandidatesHtml(getLocale());
  }

  function patchRunningList() {
    const el = document.getElementById("set-running-list");
    if (el) el.innerHTML = buildRunningListHtml(getLocale());
  }

  function patchActivePaneOrRender() {
    const active = document.activeElement;
    if (active && (active.tagName === "INPUT" || active.tagName === "TEXTAREA")) {
      if (state.section === "island") {
        const app = state.config.appearance;
        const hsl = rgbToHsl(hexToRgb(app.tintHex));
        const setR = (k, v) => { const e = rootEl.querySelector(`[data-readout="${k}"]`); if (e) e.textContent = v; };
        setR("hue", `${hsl.h}°`);
        setR("sat", `${hsl.s}%`);
        setR("light", `${hsl.l}%`);
        setR("opacity", `${app.opacity}%`);
        setR("scale", `${Math.round(app.scale * 100)}%`);
        setR("idleLength", `${Math.round(app.idleLength * 100)}%`);
        return;
      }
      return;
    }
    renderFull();
  }

  function renderFull() {
    applyGlobalUiFont(state.config?.appearance?.uiFont || "");
    const locale = getLocale();
    const navItems = [
      ["island", "✦", "secAppearance"],
      ["modules", "⊞", "secModules"],
      ["filmstrip", "🎞", "secFilmstrip"],
      ["dock", "▬", "secDock"],
      ["notif", "🔔", "secNotifApps"],
      ["running", "⚡", "secRunningApps"],
    ];

    const paneHtml =
      state.section === "modules"
        ? renderModulesSection(locale)
        : state.section === "filmstrip"
          ? renderFilmstripSection(locale)
          : state.section === "dock"
            ? renderDockSection(locale)
            : state.section === "notif"
              ? renderNotifSection(locale)
              : state.section === "running"
                ? renderRunningSection(locale)
                : renderIslandSection(locale);

    rootEl.innerHTML = `
      <aside class="set-sidebar">
        <div class="set-brand">
          <div class="set-brand-title">✦ LuminaDesk</div>
          <div class="set-brand-sub">${esc(t(locale, "settingsAppSub"))}</div>
        </div>
        <nav class="set-nav" role="tablist">
          ${navItems
            .map(
              ([id, icon, key]) => `
                <button type="button" class="set-nav-btn" role="tab" data-act="nav" data-val="${id}" aria-selected="${state.section === id ? "true" : "false"}">
                  <span class="set-nav-icon">${icon}</span>
                  <span>${esc(t(locale, key))}</span>
                </button>
              `,
            )
            .join("")}
        </nav>
      </aside>
      <main class="set-main">${paneHtml}</main>
    `;
  }

  function updateAppearance(patch) {
    let nextApp = { ...state.config.appearance, ...patch };
    if (patch.material && patch.material !== state.config.appearance.material) {
      const p = MATERIAL_PRESETS[patch.material];
      if (p) {
        nextApp = { ...nextApp, material: p.id, tintHex: p.defaultHex, opacity: p.defaultOpacity };
      }
    }
    scheduleSave({ ...state.config, appearance: nextApp });
  }

  rootEl.addEventListener("click", async (ev) => {
    const btn = ev.target.closest("[data-act]");
    if (!btn) return;
    const act = btn.dataset.act;

    if (act === "nav") {
      state.section = btn.dataset.val;
      refreshDynamicLists(state.section);
      renderFull();
    } else if (act === "set-material") {
      updateAppearance({ material: btn.dataset.val });
      renderFull();
    } else if (act === "set-swatch") {
      updateAppearance({ tintHex: btn.dataset.val });
      renderFull();
    } else if (act === "set-lang") {
      scheduleSave({ ...state.config, ui: { ...state.config.ui, language: btn.dataset.val } });
      recomputeRunning();
      renderFull();
    } else if (act === "toggle-startup") {
      if (state.startupBusy) return;
      const next = !state.startupEnabled;
      state.startupBusy = true;
      state.startupError = "";
      renderFull();
      try {
        const ack = await callHost("startup.set", { enabled: next });
        if (typeof ack?.enabled === "boolean") state.startupEnabled = ack.enabled;
        if (ack?.ok !== true || ack?.enabled !== next)
          state.startupError = ack?.error || (getLocale().startsWith("zh") ? "未能确认开机启动设置，请重新打开设置查看。" : "Startup change was not confirmed. Reopen Settings to check.");
      } finally {
        state.startupBusy = false;
        renderFull();
      }
    } else if (act === "reset-appearance") {
      scheduleSave({ ...state.config, appearance: { ...DEFAULT_CONFIG.appearance } });
      renderFull();
    } else if (act === "set-desktop-template") {
      scheduleSave({
        ...state.config,
        desktop: { ...state.config.desktop, template: normalizeDesktopTemplate(btn.dataset.val) },
      });
      renderFull();
    } else if (act === "set-desktop-mat") {
      updateAppearance({ desktopMaterial: btn.dataset.val });
      renderFull();
    } else if (act === "set-ink") {
      scheduleSave({ ...state.config, desktop: { ...state.config.desktop, transparentInk: btn.dataset.val } });
      renderFull();
    } else if (act === "set-clock-style") {
      scheduleSave({ ...state.config, desktop: { ...state.config.desktop, clockStyle: btn.dataset.val } });
      renderFull();
    } else if (act === "toggle-love-timer") {
      const lt = state.config.desktop.loveTimer || {};
      scheduleSave({
        ...state.config,
        desktop: { ...state.config.desktop, loveTimer: { ...lt, enabled: !lt.enabled } },
      });
      renderFull();
    } else if (act === "set-love-mode") {
      const lt = state.config.desktop.loveTimer || {};
      scheduleSave({
        ...state.config,
        desktop: { ...state.config.desktop, loveTimer: { ...lt, mode: btn.dataset.val } },
      });
      renderFull();
    } else if (act === "toggle-film-flag") {
      const k = btn.dataset.key;
      const fs = state.config.desktop.filmstrip || {};
      scheduleSave({
        ...state.config,
        desktop: { ...state.config.desktop, filmstrip: { ...fs, [k]: !fs[k] } },
      });
      renderFull();
    } else if (act === "set-film-style") {
      const fs = state.config.desktop.filmstrip || {};
      scheduleSave({
        ...state.config,
        desktop: { ...state.config.desktop, filmstrip: { ...fs, style: btn.dataset.val } },
      });
      renderFull();
    } else if (act === "set-film-atmo") {
      const fs = state.config.desktop.filmstrip || {};
      scheduleSave({
        ...state.config,
        desktop: { ...state.config.desktop, filmstrip: { ...fs, atmosphere: btn.dataset.val } },
      });
      renderFull();
    } else if (act === "film-pick-photos") {
      await callHost("filmstrip.pickPhotos", {});
    } else if (act === "film-pick-folder") {
      await callHost("filmstrip.pickFolder", {});
    } else if (act === "film-sync-folder") {
      await callHost("filmstrip.syncFolder", {});
    } else if (act === "film-clear-folder") {
      const fs = state.config.desktop.filmstrip || {};
      scheduleSave({
        ...state.config,
        desktop: { ...state.config.desktop, filmstrip: { ...fs, watchFolder: "" } },
      });
      renderFull();
    } else if (act === "film-remove-photo") {
      await callHost("filmstrip.removePhoto", { fileName: btn.dataset.file });
    } else if (act === "film-move-photo") {
      const idx = Number(btn.dataset.idx);
      const dir = Number(btn.dataset.dir);
      const fs = state.config.desktop.filmstrip || {};
      const list = [...(fs.photos || [])];
      const target = idx + dir;
      if (target >= 0 && target < list.length) {
        [list[idx], list[target]] = [list[target], list[idx]];
        scheduleSave({
          ...state.config,
          desktop: { ...state.config.desktop, filmstrip: { ...fs, photos: list } },
        });
        renderFull();
      }
    } else if (act === "toggle-module") {
      const k = btn.dataset.key;
      scheduleSave({ ...state.config, modules: { ...state.config.modules, [k]: !state.config.modules[k] } });
      renderFull();
    } else if (act === "toggle-desk-widget") {
      const k = btn.dataset.key;
      scheduleSave({ ...state.config, desktop: { ...state.config.desktop, [k]: !state.config.desktop[k] } });
      renderFull();
    } else if (act === "reset-layout") {
      const cleanedFolders = (state.config.desktop.folders || []).map((f) => {
        if (!f || typeof f !== "object") return f;
        const { rect: _drop, ...rest } = f;
        return rest;
      });
      scheduleSave({
        ...state.config,
        desktop: { ...state.config.desktop, layout: {}, folders: cleanedFolders },
      });
      state.layoutResetFeedback = true;
      renderFull();
      setTimeout(() => {
        state.layoutResetFeedback = false;
        if (state.section === "modules") renderFull();
      }, 1800);
    } else if (act === "add-dir-folder") {
      const picked = await callHost("desktop.pickFolder", {});
      if (!picked) return;
      const title = state.newFolderTitle.trim() || picked.split(/[\\/]/).filter(Boolean).pop() || "Folder";
      const nextFolders = [
        ...(state.config.desktop.folders || []),
        { id: `dir-${Date.now()}`, title, kind: "directory", path: picked },
      ];
      state.newFolderTitle = "";
      scheduleSave({ ...state.config, desktop: { ...state.config.desktop, folders: nextFolders } });
      renderFull();
    } else if (act === "add-app-group") {
      const title = state.newFolderTitle.trim() || t(getLocale(), "desktopKindApps");
      const nextFolders = [
        ...(state.config.desktop.folders || []),
        { id: `apps-${Date.now()}`, title, kind: "apps", apps: [] },
      ];
      state.newFolderTitle = "";
      scheduleSave({ ...state.config, desktop: { ...state.config.desktop, folders: nextFolders } });
      renderFull();
    } else if (act === "delete-desk-folder") {
      const id = btn.dataset.id;
      const nextFolders = (state.config.desktop.folders || []).filter((f) => f.id !== id);
      scheduleSave({ ...state.config, desktop: { ...state.config.desktop, folders: nextFolders } });
      renderFull();
    } else if (act === "dock-move") {
      const idx = Number(btn.dataset.idx);
      const dir = Number(btn.dataset.dir);
      const list = [...(state.config.dock.pinnedApps || [])];
      const target = idx + dir;
      if (target >= 0 && target < list.length) {
        [list[idx], list[target]] = [list[target], list[idx]];
        scheduleSave({ ...state.config, dock: { ...state.config.dock, pinnedApps: list } });
        renderFull();
      }
    } else if (act === "dock-remove") {
      const idx = Number(btn.dataset.idx);
      const list = (state.config.dock.pinnedApps || []).filter((_, i) => i !== idx);
      scheduleSave({ ...state.config, dock: { ...state.config.dock, pinnedApps: list } });
      renderFull();
    } else if (act === "dock-remove-path") {
      const key = normalizeExeKey(btn.dataset.path);
      const list = (state.config.dock.pinnedApps || []).filter((a) => normalizeExeKey(a.targetPath) !== key);
      scheduleSave({ ...state.config, dock: { ...state.config.dock, pinnedApps: list } });
      renderFull();
    } else if (act === "dock-add-installed") {
      const pathStr = btn.dataset.path;
      const name = btn.dataset.name;
      const found = state.installedApps.find((a) => a.targetPath === pathStr);
      const key = normalizeExeKey(pathStr);
      const cur = [...(state.config.dock.pinnedApps || [])];
      if (!cur.some((a) => normalizeExeKey(a.targetPath) === key)) {
        cur.push({ name, targetPath: pathStr, iconDataUri: found?.iconDataUri || "" });
        scheduleSave({ ...state.config, dock: { ...state.config.dock, pinnedApps: cur } });
        renderFull();
      }
    } else if (act === "dock-browse-exe") {
      const picked = await callHost("dock.pickExe", {});
      if (!picked || !picked.targetPath) return;
      const key = normalizeExeKey(picked.targetPath);
      const cur = [...(state.config.dock.pinnedApps || [])];
      if (!cur.some((a) => normalizeExeKey(a.targetPath) === key)) {
        cur.push({
          name: picked.name || "App",
          targetPath: picked.targetPath,
          iconDataUri: picked.iconDataUri || "",
        });
        scheduleSave({ ...state.config, dock: { ...state.config.dock, pinnedApps: cur } });
        renderFull();
      }
    } else if (act === "toggle-notif-flag") {
      const k = btn.dataset.key;
      scheduleSave({
        ...state.config,
        notifications: { ...state.config.notifications, [k]: !state.config.notifications[k] },
      });
      renderFull();
    } else if (act === "notif-add") {
      const id = btn.dataset.id;
      const cur = [...(state.config.notifications.primaryApps || [])];
      if (!cur.some((a) => a.id === id)) {
        const builtin = BUILTIN_NOTIF_PRESETS.find((p) => p.id === id);
        if (builtin) {
          cur.push({ ...builtin, enabled: true });
        } else {
          cur.push({
            id,
            label: btn.dataset.label || btn.dataset.umid,
            matchType: "umid",
            umidPattern: btn.dataset.umid,
            color: sanitizeHex(btn.dataset.color, pickAccentColor(btn.dataset.umid)),
            enabled: true,
          });
        }
        scheduleSave({ ...state.config, notifications: { ...state.config.notifications, primaryApps: cur } });
        renderFull();
      }
    } else if (act === "notif-remove") {
      const id = btn.dataset.id;
      const cur = (state.config.notifications.primaryApps || []).filter((a) => a.id !== id);
      scheduleSave({ ...state.config, notifications: { ...state.config.notifications, primaryApps: cur } });
      renderFull();
    } else if (act === "toggle-run-cat") {
      const c = btn.dataset.val;
      const cats = { ...state.config.runningApps.categories, [c]: !state.config.runningApps.categories[c] };
      scheduleSave({ ...state.config, runningApps: { ...state.config.runningApps, categories: cats } });
      recomputeRunning();
      renderFull();
    } else if (act === "toggle-pin-running") {
      const item = state.runningView.allRunning[Number(btn.dataset.idx)];
      if (!item) return;
      const exeKey = normalizeExeKey(item.exeKey);
      const ruleKey = String(item.ruleKey || exeKey).toLowerCase();
      let pinnedExes = [...state.config.runningApps.pinnedExes];
      let excludedKeys = [...state.config.runningApps.excludedKeys];
      if (item.isFeatured) {
        pinnedExes = pinnedExes.filter((k) => k !== exeKey);
        if (!item.isPinnedExplicit && !excludedKeys.includes(ruleKey)) excludedKeys.push(ruleKey);
      } else {
        excludedKeys = excludedKeys.filter((k) => k !== ruleKey && k !== exeKey);
        if (!pinnedExes.includes(exeKey)) pinnedExes.push(exeKey);
      }
      scheduleSave({
        ...state.config,
        runningApps: { ...state.config.runningApps, pinnedExes, excludedKeys },
      });
      recomputeRunning();
      renderFull();
    }
  });

  rootEl.addEventListener("input", (ev) => {
    const el = ev.target;
    if (!el || !el.dataset) return;
    if (el.dataset.slider) {
      const k = el.dataset.slider;
      const val = Number(el.value);
      if (k === "opacity") updateAppearance({ opacity: val });
      else if (k === "scale") updateAppearance({ scale: Math.round(val) / 100 });
      else if (k === "idleLength") updateAppearance({ idleLength: Math.round(val) / 100 });
      else if (k === "filmSpeed") {
        const speed = Math.round(val) / 100;
        const fs = state.config.desktop.filmstrip || {};
        scheduleSave({ ...state.config, desktop: { ...state.config.desktop, filmstrip: { ...fs, speed } } });
        const sr = rootEl.querySelector('[data-readout="filmSpeed"]');
        if (sr) sr.textContent = `${speed.toFixed(1)}×`;
        return;
      }
      else if (k === "filmScale") {
        const scale = Math.round(val) / 100;
        const fs = state.config.desktop.filmstrip || {};
        scheduleSave({ ...state.config, desktop: { ...state.config.desktop, filmstrip: { ...fs, scale } } });
        const sr = rootEl.querySelector('[data-readout="filmScale"]');
        if (sr) sr.textContent = `${Math.round(scale * 100)}%`;
        return;
      }
      else if (k === "hue" || k === "sat" || k === "light") {
        const cur = rgbToHsl(hexToRgb(state.config.appearance.tintHex));
        updateAppearance({
          tintHex: hslToHex({
            h: k === "hue" ? val : cur.h,
            s: k === "sat" ? val : cur.s,
            l: k === "light" ? val : cur.l,
          }),
        });
      }
      const app = state.config.appearance;
      const hsl = rgbToHsl(hexToRgb(app.tintHex));
      const setR = (rk, rv) => { const e = rootEl.querySelector(`[data-readout="${rk}"]`); if (e) e.textContent = rv; };
      setR("hue", `${hsl.h}°`);
      setR("sat", `${hsl.s}%`);
      setR("light", `${hsl.l}%`);
      setR("opacity", `${app.opacity}%`);
      setR("scale", `${Math.round(app.scale * 100)}%`);
      setR("idleLength", `${Math.round(app.idleLength * 100)}%`);
      const hexEl = rootEl.querySelector('[data-input="tint-hex"]');
      if (hexEl && document.activeElement !== hexEl) hexEl.value = app.tintHex;
    } else if (el.dataset.input === "tint-hex") {
      const cleaned = el.value.trim();
      if (/^#?[0-9a-fA-F]{6}$/.test(cleaned)) {
        updateAppearance({ tintHex: sanitizeHex(cleaned) });
      }
    } else if (el.dataset.input === "notif-search") {
      state.notifSearch = el.value || "";
      patchNotifCandidates();
    } else if (el.dataset.input === "dock-search") {
      state.dockSearch = el.value || "";
      patchDockCandidates();
    } else if (el.dataset.input === "new-folder-title") {
      state.newFolderTitle = el.value || "";
    } else if (el.dataset.input === "love-start") {
      const lt = state.config.desktop.loveTimer || {};
      scheduleSave({
        ...state.config,
        desktop: { ...state.config.desktop, loveTimer: { ...lt, startIso: el.value || "" } },
      });
    } else if (el.dataset.input === "love-label") {
      const lt = state.config.desktop.loveTimer || {};
      scheduleSave({
        ...state.config,
        desktop: { ...state.config.desktop, loveTimer: { ...lt, label: el.value || "" } },
      });
    }
  });

  rootEl.addEventListener("change", (ev) => {
    const el = ev.target;
    if (!el || !el.dataset) return;
    if (el.dataset.select === "ui-font") {
      updateAppearance({ uiFont: el.value || "" });
      applyGlobalUiFont(el.value || "");
    } else if (el.dataset.select === "clock-font") {
      scheduleSave({
        ...state.config,
        desktop: { ...state.config.desktop, clockFont: el.value || "" },
      });
    }
  });

  renderFull();

  const init = await callHost("settings.init", {});
  if (init) {
    state.osLocale = init.osLocale || state.osLocale;
    if (init.config) state.config = normalizeConfig(init.config);
    state.startupEnabled = Boolean(init.startupEnabled);
    if (Array.isArray(init.installedFonts)) state.installedFonts = init.installedFonts;
    if (init.filmstripBaseUrl) state.filmstripBaseUrl = init.filmstripBaseUrl;
    if (Array.isArray(init.discoveredNotificationApps)) state.discoveredNotifApps = init.discoveredNotificationApps;
    if (init.runningApps) {
      state.latestWindows = Array.isArray(init.runningApps.windows) ? init.runningApps.windows : [];
      state.latestTray = Array.isArray(init.runningApps.trayProcesses) ? init.runningApps.trayProcesses : [];
      recomputeRunning();
    }
  }
  renderFull();
  // Warm up installed apps list in background so Bottom Dock picker opens instantly
  callHost("desktop.discoverApps", {}).then((apps) => {
    if (Array.isArray(apps)) {
      state.installedApps = apps;
      if (state.section === "dock") patchDockCandidates();
    }
  });
}

if (typeof window !== "undefined" && typeof document !== "undefined") {
  bootSettingsApp();
}
