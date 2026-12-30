import { applyGlobalUiFont } from "./desktop-filmstrip.mjs";
import { createHostBridge } from "./host-bridge.mjs";
import {
  classifyAndParseNotification,
  createFlashFallbackTracker,
} from "./message-parser.mjs";
import { buildRunningAppsView, selectActiveMedia } from "./running-apps.mjs";
import {
  calcWindowGeometry,
  createIslandStore,
  createWindowSyncScheduler,
} from "./state-machine.mjs";
import { createIslandRenderer, formatIslandClock } from "./ui-renderer.mjs";

export async function bootLuminaIsland() {
  const stageEl = document.getElementById("island-stage");
  const rootEl = document.getElementById("island-root");
  const liveEl = document.getElementById("island-live");
  if (!stageEl || !rootEl) return;

  const bridge = createHostBridge();
  let primaryMonitor = null;
  let latestWindows = [];
  let latestTrayProcesses = [];
  let lastGeoSig = "";
  let saveTimer = null;

  function scheduleConfigSave(cfg) {
    if (saveTimer) clearTimeout(saveTimer);
    saveTimer = setTimeout(() => {
      saveTimer = null;
      bridge.saveConfig(cfg);
    }, 80);
  }

  async function applyGeometry(snapshot) {
    const geo = calcWindowGeometry(
      snapshot.mode,
      snapshot.config.appearance,
      primaryMonitor,
      window.devicePixelRatio || 1,
      snapshot.transparencyEnabled,
    );
    const sig = `${geo.left},${geo.top},${geo.width},${geo.height},${geo.visible},${geo.ignoreCursor},${geo.interactiveFocus},${geo.backdropMode},${geo.cornerRadiusPx},${geo.tintArgb}`;
    if (sig === lastGeoSig) return;
    const ok = await bridge.syncWindow(geo);
    if (ok !== false) {
      lastGeoSig = sig;
    }
  }

  const windowSync = createWindowSyncScheduler(applyGeometry);

  let pendingStartupChange = false;
  const renderer = createIslandRenderer(stageEl, rootEl, liveEl, {
    onToggleDrawer: () => store.toggleDrawer(),
    onCloseDrawer: () => store.closeDrawer(),
    onDismissAlert: () => store.dismissAlert(),
    onActivateMessage: (msg) => {
      bridge.activateNotification(msg);
      if (store.getSnapshot().mode === "drawer") store.closeDrawer();
      else store.dismissAlert();
    },
    onOpenSettingsApp: () => {
      store.closeDrawer();
      bridge.openSettingsApp("island");
    },
    onToggleWifi: async () => {
      const next = await bridge.toggleWifi();
      if (next) store.setConnectivity(next);
    },
    onToggleBluetooth: async () => {
      const next = await bridge.toggleBluetooth();
      if (next) store.setConnectivity(next);
    },
    onOpenConnSettings: (target) => {
      bridge.openConnectivitySettings(target);
    },
    onSelectTab: (tab) => store.setActiveTab(tab),
    onToggleDnd: () => store.toggleDnd(),
    onToggleFullscreenPopout: () => store.toggleFullscreenPopout(),
    onToggleAllowOther: () => store.toggleAllowOtherApps(),
    onTogglePrimaryNotif: (id) => store.togglePrimaryNotifEnabled(id),
    onAddPrimaryNotif: (entry) => store.addPrimaryNotifApp(entry),
    onRemovePrimaryNotif: (id) => store.removePrimaryNotifApp(id),
    onToggleExtraApps: () => store.toggleExtraApps(),
    onActivateApp: (item) => {
      // Activate while IslandForm still holds legal foreground lock so Windows allows direct
      // foreground transfer without focus hacks; then close drawer smoothly right after.
      bridge.activateApp(item);
      setTimeout(() => store.closeDrawer(), 70);
    },
    onCloseApp: (item, force = false) => {
      bridge.closeApp(item, force);
    },
    onTogglePinRunning: (item) => {
      store.togglePinRunningApp(item);
      recomputeRunningApps();
    },
    onToggleRunningCategory: (cat) => {
      store.toggleRunningCategory(cat);
      recomputeRunningApps();
    },
    onMediaControl: (id, cmd) => bridge.mediaControl(id, cmd),
    onClearRecent: () => store.clearRecent(),
    onUpdateAppearance: (patch) => store.updateAppearance(patch),
    onToggleModule: (key) => store.toggleModule(key),
    onToggleDesktopWidget: (key) => store.toggleDesktopWidget(key),
    onResetAppearance: () => store.resetAppearance(),
    onSetLanguage: (lang) => {
      store.setLanguage(lang);
      recomputeRunningApps();
    },
    onToggleStartup: async (enabled) => {
      if (pendingStartupChange) return;
      pendingStartupChange = true;
      try {
        const ack = await bridge.setStartup(enabled);
        if (typeof ack?.enabled === "boolean") store.setStartupEnabled(ack.enabled);
        if (ack?.ok !== true || ack?.enabled !== enabled)
          console.warn("[LuminaDesk] Startup change not confirmed:", ack?.error || "Check Settings");
      } finally { pendingStartupChange = false; }
    },
    onHoverAlert: (hovered) => store.setAlertHovered(hovered),
    onFocusAlert: (focused) => store.setAlertFocused(focused),
  });

  const store = createIslandStore({
    osLocale: navigator.language || "en-US",
    onConfigSave: scheduleConfigSave,
    onChange(snapshot) {
      renderer.render(snapshot);
      windowSync.schedule(snapshot);
    },
  });

  const flashTracker = createFlashFallbackTracker({
    onFallback(msg) {
      const snap = store.getSnapshot();
      const primary = snap.config.notifications.primaryApps.find((a) => a.id === msg.sourceId);
      if (primary && primary.enabled) {
        store.pushMessage(msg);
      }
    },
  });

  function recomputeRunningApps() {
    const snap = store.getSnapshot();
    const view = buildRunningAppsView(
      latestWindows,
      latestTrayProcesses,
      snap.config.runningApps,
      snap.locale,
    );
    store.setRunningAppsView(view);
  }

  function applyRunningSnapshot(payload) {
    latestWindows = Array.isArray(payload?.windows) ? payload.windows : [];
    latestTrayProcesses = Array.isArray(payload?.trayProcesses) ? payload.trayProcesses : [];
    flashTracker.setPhoneLinkActive(Boolean(payload?.phoneLinkActive));
    recomputeRunningApps();
  }

  bridge.subscribe("notification.received", (raw) => {
    const snap = store.getSnapshot();
    const parsed = classifyAndParseNotification(raw, snap.config.notifications.primaryApps, {
      locale: snap.locale,
      allowOtherApps: snap.config.notifications.allowOtherApps,
    });
    if (!parsed) return;
    flashTracker.recordToast(parsed);
    store.pushMessage(parsed);
  });

  bridge.subscribe("notification.handlersChanged", (apps) => {
    store.setDiscoveredNotifApps(apps);
  });

  bridge.subscribe("runningApps.changed", (payload) => {
    applyRunningSnapshot(payload);
  });

  bridge.subscribe("window.flashed", (evt) => {
    const snap = store.getSnapshot();
    flashTracker.processFlashEvent(evt, Date.now(), snap.locale);
  });

  bridge.subscribe("media.changed", (sessions) => {
    store.setActiveMedia(selectActiveMedia(sessions));
  });

  bridge.subscribe("connectivity.changed", (conn) => {
    store.setConnectivity(conn);
  });

  bridge.subscribe("fullscreen.changed", (payload) => {
    store.setFullscreen(Boolean(payload?.isFullscreen), Boolean(payload?.isPresentation));
  });

  bridge.subscribe("monitors.changed", (mon) => {
    if (mon) {
      primaryMonitor = mon;
      lastGeoSig = "";
      windowSync.schedule(store.getSnapshot());
    }
  });

  bridge.subscribe("transparency.changed", (payload) => {
    store.setTransparencyEnabled(Boolean(payload?.enabled));
  });

  bridge.subscribe("config.changed", (cfg) => {
    if (cfg && typeof cfg === "object") {
      applyGlobalUiFont(cfg.appearance?.uiFont || "");
      store.hydrate({ config: cfg });
      recomputeRunningApps();
    }
  });
  bridge.subscribe("host.toggleDrawer", () => store.toggleDrawer());
  bridge.subscribe("host.closeDrawer", () => store.closeDrawer());
  bridge.subscribe("host.toggleDnd", () => store.toggleDnd());
  bridge.subscribe("host.resetAppearance", () => store.resetAppearance());

  const initData = await bridge.init();
  if (initData && typeof initData === "object") {
    applyGlobalUiFont(initData.config?.appearance?.uiFont || "");
    if (initData.primaryMonitor) primaryMonitor = initData.primaryMonitor;
    store.hydrate({
      osLocale: initData.osLocale || navigator.language || "en-US",
      config: initData.config || undefined,
      transparencyEnabled: initData.transparencyEnabled !== false,
      startupEnabled: Boolean(initData.startupEnabled),
      discoveredNotifApps: initData.discoveredNotificationApps || [],
    });
    if (initData.runningApps) applyRunningSnapshot(initData.runningApps);
    if (initData.mediaSessions) store.setActiveMedia(selectActiveMedia(initData.mediaSessions));
    if (initData.connectivity) store.setConnectivity(initData.connectivity);
    if (initData.fullscreen) {
      store.setFullscreen(
        Boolean(initData.fullscreen.isFullscreen),
        Boolean(initData.fullscreen.isPresentation),
      );
    }
  } else {
    renderer.render(store.getSnapshot());
  }

  let lastClockText = formatIslandClock();
  setInterval(() => {
    const nextClock = formatIslandClock();
    if (nextClock === lastClockText) return;
    lastClockText = nextClock;
    rootEl.querySelectorAll('[data-clock="time"]').forEach((el) => {
      el.textContent = nextClock;
    });
  }, 1000);

  window.__LUMINA_ISLAND__ = {
    getSnapshot: () => store.getSnapshot(),
    openDrawer: (settings = false) => store.openDrawer(settings),
    closeDrawer: () => store.closeDrawer(),
    updateAppearance: (patch) => store.updateAppearance(patch),
    setLanguage: (lang) => {
      store.setLanguage(lang);
      recomputeRunningApps();
    },
    setSettingsSection: (sec) => store.setSettingsSection(sec),
    previewAlert: (msg) => store.pushMessage(msg),
    setFullscreen: (fs, pres = false) => store.setFullscreen(fs, pres),
  };
}

if (typeof window !== "undefined" && typeof document !== "undefined") {
  bootLuminaIsland().catch((err) => {
    console.error("[LuminaDesk] boot failed:", err);
  });
}
