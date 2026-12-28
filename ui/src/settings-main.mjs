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
    section: "island", // island | modules | dock | notif | running
    startupEnabled: false,
    discoveredNotifApps: [],
    installedApps: [],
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
      }, 10000);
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
          state.section = ["island", "modules", "dock", "notif", "running"].includes(sec)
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
          <button type="button" class="set-switch" role="switch" data-act="toggle-startup" aria-checked="${state.startupEnabled ? "true" : "false"}"><span class="set-switch-thumb"></span></button>
        </div>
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
    const desktopMat = state.config.appearance.desktopMaterial || "transparent";
    const desktopMats = [
      { id: "transparent", nameKey: "matTransparent", hintKey: "matTransparentHint" },
      ...Object.values(MATERIAL_PRESETS),
    ];
    const folders = desk.folders || [];

    const switches = [
      ["desktopCanvas", "modDesktopCanvas", Boolean(mods.desktopCanvas), "toggle-module"],
      ["showClock", "modShowClock", Boolean(desk.showClock), "toggle-desk-widget"],
      ["showCalendar", "modShowCalendar", Boolean(desk.showCalendar), "toggle-desk-widget"],
      ["hideNativeDesktopIcons", "modHideNativeIcons", Boolean(mods.hideNativeDesktopIcons), "toggle-module"],
      ["hideNativeTaskbar", "modHideNativeTaskbar", Boolean(mods.hideNativeTaskbar), "toggle-module"],
    ];

    return `
      <h1 class="set-page-title">${esc(t(locale, "secModules"))}</h1>
      <p class="set-hint">${esc(t(locale, "desktopDragHint"))}</p>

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
      ` : ""}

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
      </div>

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
    const locale = getLocale();
    const navItems = [
      ["island", "✦", "secAppearance"],
      ["modules", "⊞", "secModules"],
      ["dock", "▬", "secDock"],
      ["notif", "🔔", "secNotifApps"],
      ["running", "⚡", "secRunningApps"],
    ];

    const paneHtml =
      state.section === "modules"
        ? renderModulesSection(locale)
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
      const next = !state.startupEnabled;
      await callHost("startup.set", { enabled: next });
      state.startupEnabled = next;
      renderFull();
    } else if (act === "reset-appearance") {
      scheduleSave({ ...state.config, appearance: { ...DEFAULT_CONFIG.appearance } });
      renderFull();
    } else if (act === "set-desktop-mat") {
      updateAppearance({ desktopMaterial: btn.dataset.val });
      renderFull();
    } else if (act === "set-ink") {
      scheduleSave({ ...state.config, desktop: { ...state.config.desktop, transparentInk: btn.dataset.val } });
      renderFull();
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
    }
  });

  renderFull();

  const init = await callHost("settings.init", {});
  if (init) {
    state.osLocale = init.osLocale || state.osLocale;
    if (init.config) state.config = normalizeConfig(init.config);
    state.startupEnabled = Boolean(init.startupEnabled);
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
