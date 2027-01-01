import {
  ALL_ATMOSPHERE_IDS,
  CLOCK_STYLE_PRESETS,
  normalizeDesktopTemplate,
} from "./desktop-filmstrip.mjs";
import { resolveLocale } from "./i18n.mjs";
import { BUILTIN_NOTIF_PRESETS, pickAccentColor } from "./message-parser.mjs";
import {
  MATERIAL_PRESETS,
  computeMaterialTokens,
  sanitizeHex,
} from "./theme-engine.mjs";

const RECENT_LIMIT = 5;

function clonePrimaryApps(apps) {
  return apps.map((a) => ({
    id: String(a.id),
    label: a.label ? String(a.label) : undefined,
    labelKey: a.labelKey ? String(a.labelKey) : undefined,
    subKey: a.subKey ? String(a.subKey) : undefined,
    connectedSubKey: a.connectedSubKey ? String(a.connectedSubKey) : undefined,
    matchType: a.matchType === "umid" ? "umid" : "preset",
    umidPattern: a.umidPattern ? String(a.umidPattern) : undefined,
    color: sanitizeHex(a.color, pickAccentColor(a.id)),
    enabled: Boolean(a.enabled),
  }));
}

export const DEFAULT_CONFIG = Object.freeze({
  version: 2,
  appearance: Object.freeze({
    material: "obsidian",
    tintHex: "#000000",
    opacity: 96,
    scale: 1.0,
    idleLength: 1.45,
    desktopMaterial: "transparent",
    uiFont: "",
  }),
  modules: Object.freeze({
    desktopCanvas: true,
    dock: true,
    autoHideDock: true,
    showDockStart: true,
    hideNativeDesktopIcons: true,
    hideNativeTaskbar: false,
  }),
    desktop: Object.freeze({
      template: "classic",
      showClock: true,
      showCalendar: true,
      locked: false,
      transparentInk: "light",
      clockStyle: "liquid-glass",
      clockFont: "",
      loveTimer: Object.freeze({
        enabled: false,
        startIso: "",
        label: "与你相伴的第",
        mode: "full",
      }),
      filmstrip: Object.freeze({
        enabled: false,
        style: "C",
        atmosphere: "default",
        speed: 1.0,
        scale: 1.0,
        paused: false,
        pauseOnFullscreen: true,
        fitMode: "natural",
        reverse: false,
        watchFolder: "",
        photos: Object.freeze([]),
      }),
      layout: Object.freeze({}),
      importantDays: Object.freeze([]),
      folders: Object.freeze([]),
    }),
  dock: Object.freeze({
    pinnedApps: Object.freeze([]),
  }),
  notifications: Object.freeze({
    primaryApps: Object.freeze(clonePrimaryApps(BUILTIN_NOTIF_PRESETS)),
    allowOtherApps: false,
    fullscreenPopout: true,
    dnd: false,
    alertDurationMs: 5000,
  }),
  runningApps: Object.freeze({
    pinnedExes: Object.freeze([]),
    excludedKeys: Object.freeze([]),
    categories: Object.freeze({ chat: true, media: true, game: true }),
  }),
  ui: Object.freeze({
    activeTab: "apps",
    language: "auto",
  }),
});

function clampNum(val, min, max, fallback, decimals = 2) {
  const n = Number(val);
  if (!Number.isFinite(n)) return fallback;
  const clamped = Math.max(min, Math.min(max, n));
  if (decimals === 0) return Math.round(clamped);
  const f = 10 ** decimals;
  return Math.round(clamped * f) / f;
}

function uniqueLowerStrings(list) {
  if (!Array.isArray(list)) return [];
  const seen = new Set();
  const out = [];
  for (const item of list) {
    const clean = String(item || "").trim().toLowerCase();
    if (!clean || seen.has(clean)) continue;
    seen.add(clean);
    out.push(clean);
  }
  return out;
}

function normalizePrimaryApps(rawApps) {
  if (!Array.isArray(rawApps)) {
    return clonePrimaryApps(BUILTIN_NOTIF_PRESETS);
  }
  const presetMap = new Map(BUILTIN_NOTIF_PRESETS.map((p) => [p.id, p]));
  const seen = new Set();
  const out = [];
  for (const item of rawApps) {
    if (!item || typeof item !== "object" || !item.id) continue;
    const id = String(item.id).trim();
    if (!id || seen.has(id)) continue;
    seen.add(id);

    const builtin = presetMap.get(id);
    if (builtin) {
      out.push({
        ...builtin,
        color: sanitizeHex(item.color, builtin.color),
        enabled: typeof item.enabled === "boolean" ? item.enabled : builtin.enabled,
      });
    } else if (item.matchType === "umid" && item.umidPattern) {
      const pattern = String(item.umidPattern).trim();
      const label = String(item.label || pattern).trim().slice(0, 40);
      out.push({
        id,
        label,
        matchType: "umid",
        umidPattern: pattern,
        color: sanitizeHex(item.color, pickAccentColor(pattern)),
        enabled: typeof item.enabled === "boolean" ? item.enabled : true,
      });
    }
  }
  return out;
}

export function normalizeConfig(raw) {
  const src = raw && typeof raw === "object" ? raw : {};
  const rawApp = src.appearance && typeof src.appearance === "object" ? src.appearance : {};
  const material = Object.prototype.hasOwnProperty.call(MATERIAL_PRESETS, rawApp.material)
    ? rawApp.material
    : DEFAULT_CONFIG.appearance.material;
  const preset = MATERIAL_PRESETS[material];

  const rawNotif =
    src.notifications && typeof src.notifications === "object" ? src.notifications : {};
  const rawRun = src.runningApps && typeof src.runningApps === "object" ? src.runningApps : {};
  const rawCats = rawRun.categories && typeof rawRun.categories === "object" ? rawRun.categories : {};
  const rawUi = src.ui && typeof src.ui === "object" ? src.ui : {};
  const rawMods = src.modules && typeof src.modules === "object" ? src.modules : {};
  const rawDesk = src.desktop && typeof src.desktop === "object" ? src.desktop : {};
  const rawDock = src.dock && typeof src.dock === "object" ? src.dock : {};
  const desktopMaterial =
    rawApp.desktopMaterial === "transparent" ||
    Object.prototype.hasOwnProperty.call(MATERIAL_PRESETS, rawApp.desktopMaterial)
      ? rawApp.desktopMaterial
      : "transparent";

  const duration = Number(rawNotif.alertDurationMs);
  const alertDurationMs =
    Number.isFinite(duration) && duration >= 1000 && duration <= 30000
      ? Math.round(duration)
      : DEFAULT_CONFIG.notifications.alertDurationMs;

  const language =
    rawUi.language === "zh-CN" || rawUi.language === "en-US" || rawUi.language === "auto"
      ? rawUi.language
      : "auto";

  return {
    version: 2,
    appearance: {
      material,
      tintHex: sanitizeHex(rawApp.tintHex, preset.defaultHex),
      opacity: clampNum(rawApp.opacity, 35, 100, preset.defaultOpacity, 0),
      scale: clampNum(rawApp.scale, 0.85, 1.4, DEFAULT_CONFIG.appearance.scale, 2),
      idleLength: clampNum(rawApp.idleLength, 0.8, 1.8, DEFAULT_CONFIG.appearance.idleLength, 2),
      desktopMaterial,
      uiFont: typeof rawApp.uiFont === "string" ? rawApp.uiFont.trim().slice(0, 80) : "",
    },
    modules: {
      desktopCanvas: typeof rawMods.desktopCanvas === "boolean" ? rawMods.desktopCanvas : true,
      dock: typeof rawMods.dock === "boolean" ? rawMods.dock : true,
      autoHideDock: typeof rawMods.autoHideDock === "boolean" ? rawMods.autoHideDock : true,
      showDockStart: typeof rawMods.showDockStart === "boolean" ? rawMods.showDockStart : true,
      hideNativeDesktopIcons:
        typeof rawMods.hideNativeDesktopIcons === "boolean" ? rawMods.hideNativeDesktopIcons : true,
      hideNativeTaskbar:
        typeof rawMods.hideNativeTaskbar === "boolean" ? rawMods.hideNativeTaskbar : false,
    },
    desktop: {
      template: normalizeDesktopTemplate(rawDesk.template),
      showClock: typeof rawDesk.showClock === "boolean" ? rawDesk.showClock : true,
      showCalendar: typeof rawDesk.showCalendar === "boolean" ? rawDesk.showCalendar : true,
      locked: typeof rawDesk.locked === "boolean" ? rawDesk.locked : false,
      transparentInk: rawDesk.transparentInk === "dark" ? "dark" : "light",
      clockStyle: Object.prototype.hasOwnProperty.call(CLOCK_STYLE_PRESETS, rawDesk.clockStyle)
        ? rawDesk.clockStyle
        : "liquid-glass",
      clockFont: typeof rawDesk.clockFont === "string" ? rawDesk.clockFont.trim().slice(0, 80) : "",
      loveTimer: {
        enabled: Boolean(rawDesk.loveTimer?.enabled),
        startIso: typeof rawDesk.loveTimer?.startIso === "string" ? rawDesk.loveTimer.startIso.trim().slice(0, 32) : "",
        label:
          typeof rawDesk.loveTimer?.label === "string" && rawDesk.loveTimer.label.trim()
            ? rawDesk.loveTimer.label.trim().slice(0, 28)
            : "与你相伴的第",
        mode: rawDesk.loveTimer?.mode === "minimal" ? "minimal" : "full",
      },
      filmstrip: {
        enabled: Boolean(rawDesk.filmstrip?.enabled),
        style: ["A", "B", "C", "D"].includes(rawDesk.filmstrip?.style) ? rawDesk.filmstrip.style : "C",
        atmosphere: ALL_ATMOSPHERE_IDS.includes(rawDesk.filmstrip?.atmosphere)
          ? rawDesk.filmstrip.atmosphere
          : "default",
        speed: clampNum(rawDesk.filmstrip?.speed, 0.4, 2.2, 1.0, 2),
        scale: clampNum(rawDesk.filmstrip?.scale, 0.75, 1.45, 1.0, 2),
        paused: Boolean(rawDesk.filmstrip?.paused),
        pauseOnFullscreen:
          typeof rawDesk.filmstrip?.pauseOnFullscreen === "boolean"
            ? rawDesk.filmstrip.pauseOnFullscreen
            : true,
        fitMode: rawDesk.filmstrip?.fitMode === "portrait" ? "portrait" : "natural",
        reverse: Boolean(rawDesk.filmstrip?.reverse),
        watchFolder:
          typeof rawDesk.filmstrip?.watchFolder === "string"
            ? rawDesk.filmstrip.watchFolder.trim()
            : "",
        photos: Array.isArray(rawDesk.filmstrip?.photos)
          ? rawDesk.filmstrip.photos
              .filter((p) => p && (p.fileName || p.url))
              .map((p) => ({
                id: String(p.id || p.fileName || p.url),
                fileName: p.fileName ? String(p.fileName) : "",
                sourceName: p.sourceName ? String(p.sourceName) : "",
                addedAt: Number(p.addedAt) || 0,
              }))
          : [],
      },
      layout: rawDesk.layout && typeof rawDesk.layout === "object" ? { ...rawDesk.layout } : {},
      importantDays: Array.isArray(rawDesk.importantDays)
        ? rawDesk.importantDays.filter((d) => d && d.id && d.date && d.title)
        : [],
      folders: Array.isArray(rawDesk.folders) ? rawDesk.folders.filter((f) => f && f.id) : [],
    },
    dock: {
      pinnedApps: Array.isArray(rawDock.pinnedApps)
        ? rawDock.pinnedApps.filter((a) => a && a.targetPath)
        : [],
    },
    notifications: {
      primaryApps: normalizePrimaryApps(rawNotif.primaryApps),
      allowOtherApps:
        typeof rawNotif.allowOtherApps === "boolean"
          ? rawNotif.allowOtherApps
          : DEFAULT_CONFIG.notifications.allowOtherApps,
      fullscreenPopout:
        typeof rawNotif.fullscreenPopout === "boolean"
          ? rawNotif.fullscreenPopout
          : DEFAULT_CONFIG.notifications.fullscreenPopout,
      dnd: typeof rawNotif.dnd === "boolean" ? rawNotif.dnd : DEFAULT_CONFIG.notifications.dnd,
      alertDurationMs,
    },
    runningApps: {
      pinnedExes: uniqueLowerStrings(rawRun.pinnedExes),
      excludedKeys: uniqueLowerStrings(rawRun.excludedKeys),
      categories: {
        chat: typeof rawCats.chat === "boolean" ? rawCats.chat : true,
        media: typeof rawCats.media === "boolean" ? rawCats.media : true,
        game: typeof rawCats.game === "boolean" ? rawCats.game : true,
      },
    },
    ui: {
      activeTab: rawUi.activeTab === "messages" ? "messages" : "apps",
      language,
    },
  };
}

export function calcWindowGeometry(
  mode,
  appearance = DEFAULT_CONFIG.appearance,
  monitor = null,
  dpr = 1,
  transparencyEnabled = true,
) {
  const dpi = typeof dpr === "number" && dpr > 0 ? dpr : 1;
  const mon = monitor && typeof monitor.width === "number"
    ? monitor
    : {
        left: 0,
        top: 0,
        width: Math.round(1920 * dpi),
        height: Math.round(1080 * dpi),
      };

  const tokens = computeMaterialTokens(appearance, transparencyEnabled);
  const scale = clampNum(appearance?.scale, 0.85, 1.4, 1.0, 2);
  const idleLength = clampNum(appearance?.idleLength, 0.8, 1.8, 1.0, 2);
  const centerX = mon.left + mon.width / 2;
  const monLogicalH = Math.max(400, Math.round(mon.height / dpi));

  if (mode === "fullscreen-hidden") {
    return {
      left: Math.round(centerX - 1),
      top: Math.round(mon.top),
      width: 2,
      height: 2,
      visible: false,
      ignoreCursor: true,
      interactiveFocus: false,
      backdropMode: "transparent",
      cornerRadiusPx: 0,
      tintArgb: 0,
      padX: 0,
      padTop: 0,
      padBottom: 0,
    };
  }

  const isFullscreenAlert = mode === "fullscreen-alert";
  // During fullscreen gaming/video, force pure transparent click-through alerts so DWM never
  // toggles acrylic regions over a game swapchain and stray mouse clicks never pull focus out of the game.
  const useAcrylic = isFullscreenAlert ? false : tokens.useNativeAcrylic;
  let visW;
  let visH;
  let logicalRadius;
  let padX;
  let padTop;
  let padBottom;
  let interactiveFocus = false;
  const ignoreCursor = isFullscreenAlert;

  if (mode === "drawer") {
    const drawerScale = clampNum(scale, 0.92, 1.25, 1.0, 2);
    visW = Math.round(344 * drawerScale);
    const maxDrawerH = Math.max(280, monLogicalH - 64);
    visH = Math.min(Math.round(580 * drawerScale), maxDrawerH);
    logicalRadius = Math.round(26 * drawerScale);
    padX = useAcrylic ? 0 : 18;
    padTop = useAcrylic ? 0 : 4;
    padBottom = useAcrylic ? 0 : 20;
    interactiveFocus = true;
  } else if (mode === "alert" || isFullscreenAlert) {
    visW = Math.round(360 * scale);
    visH = Math.round(132 * scale);
    logicalRadius = Math.round(24 * scale);
    padX = useAcrylic ? 0 : 18;
    padTop = useAcrylic ? 0 : 4;
    padBottom = useAcrylic ? 0 : 18;
    interactiveFocus = false;
  } else {
    visW = Math.round(206 * idleLength * scale);
    visH = Math.round(30 * scale);
    logicalRadius = Math.round(visH / 2);
    padX = useAcrylic ? 0 : 10;
    padTop = useAcrylic ? 0 : 4;
    padBottom = useAcrylic ? 0 : 8;
    interactiveFocus = false;
  }

  const totalLogicalW = visW + padX * 2;
  const totalLogicalH = Math.min(visH + padTop + padBottom, monLogicalH - 64);
  const physW = Math.round(totalLogicalW * dpi);
  const physH = Math.round(totalLogicalH * dpi);
  const left = Math.round(centerX - physW / 2);
  const top = Math.round(mon.top + 4 * dpi);

  return {
    left,
    top,
    width: physW,
    height: physH,
    visible: true,
    ignoreCursor,
    interactiveFocus,
    backdropMode: useAcrylic ? "acrylic" : "transparent",
    cornerRadiusPx: Math.round(logicalRadius * dpi),
    tintArgb: tokens.tintArgb,
    padX,
    padTop,
    padBottom,
  };
}

export function createIslandStore(options = {}) {
  const onChange = options.onChange;
  const onConfigSave = options.onConfigSave;
  const setTimer = options.setTimer ?? setTimeout;
  const clearTimer = options.clearTimer ?? clearTimeout;

  let osLocale = options.osLocale || "en-US";
  let config = normalizeConfig(options.initialConfig || DEFAULT_CONFIG);
  let mode = "idle";
  let isFullscreen = false;
  let isPresentation = false;
  let transparencyEnabled = options.transparencyEnabled !== false;
  let startupEnabled = Boolean(options.startupEnabled);
  let activeMessage = null;
  let recentMessages = [];
  let unreadCount = 0;
  let hasPhoneLinkWeChat = false;
  let settingsOpen = false;
  let settingsSection = "appearance";
  let extraAppsOpen = false;
  let runningApps = { curated: [], otherRunning: [], allRunning: [] };
  let lastRunningAppsSig = JSON.stringify(runningApps);
  let discoveredNotifApps = [];
  let activeMedia = null;
  let connectivity = { wifiOn: true, bluetoothOn: false, hasBluetoothRadio: false };
  let alertHovered = false;
  let alertFocused = false;
  let alertTimer = null;

  function isAlertPaused() {
    return alertHovered || alertFocused;
  }

  function cancelAlertTimer() {
    if (alertTimer !== null) {
      clearTimer(alertTimer);
      alertTimer = null;
    }
  }

  function persistConfig() {
    if (typeof onConfigSave === "function") {
      onConfigSave(normalizeConfig(config));
    }
  }

  function getSnapshot() {
    const locale = resolveLocale(config.ui.language, osLocale);
    const themeTokens = computeMaterialTokens(config.appearance, transparencyEnabled);
    return {
      mode,
      locale,
      osLocale,
      config: normalizeConfig(config),
      themeTokens,
      transparencyEnabled,
      startupEnabled,
      activeMessage,
      recentMessages: [...recentMessages],
      unreadCount,
      hasPhoneLinkWeChat,
      settingsOpen,
      settingsSection,
      extraAppsOpen,
      runningApps: {
        curated: [...runningApps.curated],
        otherRunning: [...runningApps.otherRunning],
        allRunning: [...runningApps.allRunning],
      },
      discoveredNotifApps: [...discoveredNotifApps],
      activeMedia,
      connectivity: { ...connectivity },
      isFullscreen,
      isPresentation,
      alertHovered,
      alertFocused,
    };
  }

  function emit() {
    if (typeof onChange === "function") {
      onChange(getSnapshot());
    }
  }

  function scheduleAlertDismiss() {
    cancelAlertTimer();
    if (isAlertPaused()) return;
    alertTimer = setTimer(() => {
      alertTimer = null;
      activeMessage = null;
      alertHovered = false;
      alertFocused = false;
      mode = isFullscreen ? "fullscreen-hidden" : "idle";
      emit();
    }, config.notifications.alertDurationMs);
  }

  function recordRecent(msg) {
    recentMessages = [
      msg,
      ...recentMessages.filter((item) => {
        if (item.id === msg.id) return false;
        if (msg.origin === "flash" && item.origin === "flash" && item.sourceId === msg.sourceId) {
          return false;
        }
        return true;
      }),
    ].slice(0, RECENT_LIMIT);
  }

  return {
    getSnapshot,

    hydrate(payload = {}) {
      if (payload.osLocale) osLocale = payload.osLocale;
      if (payload.config) config = normalizeConfig(payload.config);
      if (typeof payload.transparencyEnabled === "boolean") {
        transparencyEnabled = payload.transparencyEnabled;
      }
      if (typeof payload.startupEnabled === "boolean") {
        startupEnabled = payload.startupEnabled;
      }
      if (Array.isArray(payload.discoveredNotifApps)) {
        discoveredNotifApps = [...payload.discoveredNotifApps];
      }
      if (payload.connectivity && typeof payload.connectivity === "object") {
        connectivity = {
          wifiOn: Boolean(payload.connectivity.wifiOn),
          bluetoothOn: Boolean(payload.connectivity.bluetoothOn),
          hasBluetoothRadio: Boolean(payload.connectivity.hasBluetoothRadio),
        };
      }
      emit();
    },

    pushMessage(msg) {
      if (!msg || !msg.sourceId) return;

      if (msg.sourceId === "wechat" && msg.origin === "phonelink") {
        hasPhoneLinkWeChat = true;
      }

      recordRecent(msg);

      if (config.notifications.dnd || isPresentation || mode === "drawer") {
        unreadCount += 1;
        emit();
        return;
      }

      if (isFullscreen && !config.notifications.fullscreenPopout) {
        unreadCount += 1;
        emit();
        return;
      }

      const wasAlert = mode === "alert" || mode === "fullscreen-alert";
      activeMessage = msg;
      if (!wasAlert) {
        alertHovered = false;
        alertFocused = false;
      }
      mode = isFullscreen ? "fullscreen-alert" : "alert";
      scheduleAlertDismiss();
      emit();
    },

    dismissAlert() {
      cancelAlertTimer();
      activeMessage = null;
      alertHovered = false;
      alertFocused = false;
      mode = isFullscreen ? "fullscreen-hidden" : "idle";
      emit();
    },

    openDrawer(openSettingsDirectly = false) {
      cancelAlertTimer();
      activeMessage = null;
      alertHovered = false;
      alertFocused = false;
      unreadCount = 0;
      if (openSettingsDirectly) {
        settingsOpen = true;
        settingsSection = "appearance";
      }
      mode = "drawer";
      emit();
    },

    closeDrawer() {
      if (mode !== "drawer") return;
      extraAppsOpen = false;
      settingsOpen = false;
      mode = isFullscreen ? "fullscreen-hidden" : "idle";
      emit();
    },

    toggleDrawer() {
      if (mode === "drawer") {
        this.closeDrawer();
      } else {
        this.openDrawer(false);
      }
    },

    setActiveTab(tab) {
      const next = tab === "messages" ? "messages" : "apps";
      if (config.ui.activeTab === next) return;
      config = { ...config, ui: { ...config.ui, activeTab: next } };
      persistConfig();
      emit();
    },

    setSettingsOpen(open) {
      const next = Boolean(open);
      if (settingsOpen === next) return;
      settingsOpen = next;
      emit();
    },

    setSettingsSection(section) {
      const valid =
        section === "notif" || section === "running" || section === "modules"
          ? section
          : "appearance";
      if (settingsSection === valid) return;
      settingsSection = valid;
      emit();
    },

    toggleModule(moduleKey) {
      if (!(moduleKey in config.modules)) return;
      config = normalizeConfig({
        ...config,
        modules: { ...config.modules, [moduleKey]: !config.modules[moduleKey] },
      });
      persistConfig();
      emit();
    },

    toggleDesktopWidget(widgetKey) {
      if (widgetKey !== "showClock" && widgetKey !== "showCalendar") return;
      config = normalizeConfig({
        ...config,
        desktop: { ...config.desktop, [widgetKey]: !config.desktop[widgetKey] },
      });
      persistConfig();
      emit();
    },

    toggleExtraApps() {
      extraAppsOpen = !extraAppsOpen;
      if (mode === "drawer") emit();
    },

    updateAppearance(patch = {}) {
      let nextAppearance = { ...config.appearance, ...patch };
      if (patch.material && patch.material !== config.appearance.material) {
        const preset = MATERIAL_PRESETS[patch.material];
        if (preset) {
          nextAppearance = {
            ...nextAppearance,
            material: preset.id,
            tintHex: patch.tintHex ?? preset.defaultHex,
            opacity: patch.opacity ?? preset.defaultOpacity,
          };
        }
      }
      config = normalizeConfig({ ...config, appearance: nextAppearance });
      persistConfig();
      emit();
    },

    resetAppearance() {
      config = normalizeConfig({
        ...config,
        appearance: { ...DEFAULT_CONFIG.appearance },
      });
      persistConfig();
      emit();
    },

    setLanguage(lang) {
      const nextLang = lang === "zh-CN" || lang === "en-US" ? lang : "auto";
      if (config.ui.language === nextLang) return;
      config = { ...config, ui: { ...config.ui, language: nextLang } };
      persistConfig();
      emit();
    },

    setStartupEnabled(enabled) {
      startupEnabled = Boolean(enabled);
      emit();
    },

    setTransparencyEnabled(enabled) {
      const next = Boolean(enabled);
      if (next === transparencyEnabled) return;
      transparencyEnabled = next;
      emit();
    },

    setDiscoveredNotifApps(apps) {
      discoveredNotifApps = Array.isArray(apps) ? [...apps] : [];
      if (mode === "drawer" && settingsOpen && settingsSection === "notif") {
        emit();
      }
    },

    togglePrimaryNotifEnabled(id) {
      const nextApps = config.notifications.primaryApps.map((app) =>
        app.id === id ? { ...app, enabled: !app.enabled } : app,
      );
      config = {
        ...config,
        notifications: { ...config.notifications, primaryApps: nextApps },
      };
      persistConfig();
      emit();
    },

    addPrimaryNotifApp(entry) {
      if (!entry) return;
      const preset = BUILTIN_NOTIF_PRESETS.find((p) => p.id === entry.id);
      if (preset) {
        if (config.notifications.primaryApps.some((a) => a.id === preset.id)) return;
        config = {
          ...config,
          notifications: {
            ...config.notifications,
            primaryApps: [...config.notifications.primaryApps, { ...preset, enabled: true }],
          },
        };
        persistConfig();
        emit();
        return;
      }

      const umid = String(entry.appUmid || entry.umidPattern || "").trim();
      if (!umid) return;
      const id = `umid:${umid.toLowerCase()}`;
      if (config.notifications.primaryApps.some((a) => a.id === id)) return;
      const label = String(entry.displayName || entry.label || umid.split("!").pop() || umid).trim();
      config = {
        ...config,
        notifications: {
          ...config.notifications,
          primaryApps: [
            ...config.notifications.primaryApps,
            {
              id,
              label,
              matchType: "umid",
              umidPattern: umid,
              color: sanitizeHex(entry.color, pickAccentColor(umid)),
              enabled: true,
            },
          ],
        },
      };
      persistConfig();
      emit();
    },

    removePrimaryNotifApp(id) {
      const nextApps = config.notifications.primaryApps.filter((a) => a.id !== id);
      config = {
        ...config,
        notifications: { ...config.notifications, primaryApps: nextApps },
      };
      persistConfig();
      emit();
    },

    toggleAllowOtherApps() {
      config = {
        ...config,
        notifications: {
          ...config.notifications,
          allowOtherApps: !config.notifications.allowOtherApps,
        },
      };
      persistConfig();
      emit();
    },

    toggleFullscreenPopout() {
      config = {
        ...config,
        notifications: {
          ...config.notifications,
          fullscreenPopout: !config.notifications.fullscreenPopout,
        },
      };
      persistConfig();
      emit();
    },

    toggleDnd() {
      const nextDnd = !config.notifications.dnd;
      config = {
        ...config,
        notifications: { ...config.notifications, dnd: nextDnd },
      };
      if (nextDnd && (mode === "alert" || mode === "fullscreen-alert")) {
        cancelAlertTimer();
        activeMessage = null;
        alertHovered = false;
        alertFocused = false;
        mode = isFullscreen ? "fullscreen-hidden" : "idle";
      }
      persistConfig();
      emit();
    },

    togglePinRunningApp(item) {
      if (!item || !item.exeKey) return;
      const exeKey = String(item.exeKey).toLowerCase();
      const ruleKey = String(item.ruleKey || exeKey).toLowerCase();
      let pinned = [...config.runningApps.pinnedExes];
      let excluded = [...config.runningApps.excludedKeys];

      if (item.isFeatured) {
        pinned = pinned.filter((k) => k !== exeKey && k !== ruleKey);
        if (!excluded.includes(ruleKey)) excluded.push(ruleKey);
      } else {
        excluded = excluded.filter((k) => k !== exeKey && k !== ruleKey);
        if (!pinned.includes(exeKey)) pinned.push(exeKey);
      }

      config = {
        ...config,
        runningApps: {
          ...config.runningApps,
          pinnedExes: pinned,
          excludedKeys: excluded,
        },
      };
      persistConfig();
      emit();
    },

    toggleRunningCategory(category) {
      if (!(category in config.runningApps.categories)) return;
      config = {
        ...config,
        runningApps: {
          ...config.runningApps,
          categories: {
            ...config.runningApps.categories,
            [category]: !config.runningApps.categories[category],
          },
        },
      };
      persistConfig();
      emit();
    },

    setRunningAppsView(view) {
      const next = {
        curated: Array.isArray(view?.curated) ? [...view.curated] : [],
        otherRunning: Array.isArray(view?.otherRunning) ? [...view.otherRunning] : [],
        allRunning: Array.isArray(view?.allRunning) ? [...view.allRunning] : [],
      };
      const sig = JSON.stringify(next);
      if (sig === lastRunningAppsSig) return;
      lastRunningAppsSig = sig;
      runningApps = next;
      if (mode === "drawer") emit();
    },

    setConnectivity(next) {
      if (!next || typeof next !== "object") return;
      const wifiOn = Boolean(next.wifiOn);
      const bluetoothOn = Boolean(next.bluetoothOn);
      const hasBluetoothRadio = Boolean(next.hasBluetoothRadio);
      if (
        wifiOn === connectivity.wifiOn &&
        bluetoothOn === connectivity.bluetoothOn &&
        hasBluetoothRadio === connectivity.hasBluetoothRadio
      ) {
        return;
      }
      connectivity = { wifiOn, bluetoothOn, hasBluetoothRadio };
      if (mode === "idle") emit();
    },

    setActiveMedia(media) {
      const prevPlaying = Boolean(activeMedia?.playing);
      const nextPlaying = Boolean(media?.playing);
      const changed =
        prevPlaying !== nextPlaying ||
        activeMedia?.id !== media?.id ||
        activeMedia?.title !== media?.title ||
        activeMedia?.author !== media?.author ||
        activeMedia?.ownerName !== media?.ownerName ||
        Boolean(activeMedia?.controls?.previous) !== Boolean(media?.controls?.previous) ||
        Boolean(activeMedia?.controls?.next) !== Boolean(media?.controls?.next) ||
        Boolean(activeMedia?.controls?.togglePlayPause) !== Boolean(media?.controls?.togglePlayPause);
      activeMedia = media || null;
      if (!changed) return;
      if (mode === "drawer" || mode === "idle") {
        emit();
      }
    },

    clearRecent() {
      recentMessages = [];
      unreadCount = 0;
      emit();
    },

    setFullscreen(fullscreen, presentation = false) {
      const nextFs = Boolean(fullscreen);
      const nextPres = Boolean(presentation);
      if (nextFs === isFullscreen && nextPres === isPresentation) return;
      isFullscreen = nextFs;
      isPresentation = nextPres;

      if (isFullscreen) {
        extraAppsOpen = false;
        if (mode === "alert" && !isPresentation && config.notifications.fullscreenPopout) {
          mode = "fullscreen-alert";
        } else {
          cancelAlertTimer();
          activeMessage = null;
          alertHovered = false;
          alertFocused = false;
          settingsOpen = false;
          mode = "fullscreen-hidden";
        }
      } else {
        if (mode === "fullscreen-alert") {
          mode = "alert";
        } else if (mode === "fullscreen-hidden") {
          mode = "idle";
        }
      }
      emit();
    },

    setAlertHovered(hovered) {
      if (mode !== "alert" && mode !== "fullscreen-alert") return;
      const next = Boolean(hovered);
      if (next === alertHovered) return;
      alertHovered = next;
      if (isAlertPaused()) cancelAlertTimer();
      else scheduleAlertDismiss();
    },

    setAlertFocused(focused) {
      if (mode !== "alert" && mode !== "fullscreen-alert") return;
      const next = Boolean(focused);
      if (next === alertFocused) return;
      alertFocused = next;
      if (isAlertPaused()) cancelAlertTimer();
      else scheduleAlertDismiss();
    },

    dispose() {
      cancelAlertTimer();
    },
  };
}

export function createWindowSyncScheduler(applyFn) {
  let running = false;
  let pending = null;
  let currentPromise = Promise.resolve();

  async function drain() {
    running = true;
    try {
      while (pending !== null) {
        const next = pending;
        pending = null;
        await applyFn(next);
      }
    } finally {
      running = false;
    }
  }

  return {
    schedule(payload) {
      pending = payload;
      if (!running) {
        currentPromise = drain();
      }
      return currentPromise;
    },
    flush() {
      return currentPromise;
    },
  };
}
