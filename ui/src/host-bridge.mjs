export function createHostBridge() {
  const webview = typeof window !== "undefined" ? window.chrome?.webview : null;
  let seq = 1;
  const pending = new Map();
  const listeners = new Map();

  if (webview && typeof webview.addEventListener === "function") {
    webview.addEventListener("message", (event) => {
      const msg = typeof event.data === "string" ? safeJsonParse(event.data) : event.data;
      if (!msg || typeof msg !== "object") return;

      if (msg.type === "response" && msg.id != null) {
        const entry = pending.get(msg.id);
        if (!entry) return;
        pending.delete(msg.id);
        if (msg.error) entry.reject(new Error(String(msg.error)));
        else entry.resolve(msg.result);
        return;
      }

      if (msg.type === "event" && msg.event) {
        const set = listeners.get(msg.event);
        if (!set) return;
        for (const fn of set) {
          try {
            fn(msg.payload);
          } catch (err) {
            console.error("[LuminaDesk] event handler error:", msg.event, err);
          }
        }
      }
    });
  }

  function safeJsonParse(raw) {
    try {
      return JSON.parse(raw);
    } catch {
      return null;
    }
  }

  function request(cmd, payload = {}) {
    if (!webview || typeof webview.postMessage !== "function") {
      return Promise.resolve(null);
    }
    const id = seq++;
    return new Promise((resolve, reject) => {
      const timer = setTimeout(() => {
        if (pending.has(id)) {
          pending.delete(id);
          reject(new Error(`Host command timed out: ${cmd}`));
        }
      }, cmd === "startup.set" ? 45000 : 6000);

      pending.set(id, {
        resolve: (v) => {
          clearTimeout(timer);
          resolve(v);
        },
        reject: (e) => {
          clearTimeout(timer);
          reject(e);
        },
      });
      webview.postMessage({ id, cmd, payload });
    });
  }

  return {
    isNativeHost: Boolean(webview),

    subscribe(eventName, handler) {
      let set = listeners.get(eventName);
      if (!set) {
        set = new Set();
        listeners.set(eventName, set);
      }
      set.add(handler);
      return () => {
        set.delete(handler);
      };
    },

    init() {
      return request("init", {});
    },

    syncWindow(geometry) {
      return request("window.sync", geometry).catch(() => false);
    },

    saveConfig(config) {
      return request("config.save", { config }).catch(() => false);
    },

    activateApp(item) {
      return request("app.activate", {
        windowId: item?.windowId ?? null,
        exePath: item?.exePath || "",
        appUmid: item?.appUmid || "",
        allowLaunchNew: false,
      }).catch(() => false);
    },

    closeApp(item, force = false) {
      return request("app.close", {
        windowId: item?.windowId ?? null,
        exePath: item?.exePath || "",
        force: Boolean(force),
      }).catch(() => false);
    },

    activateNotification(msg) {
      return request("notification.activate", {
        rawAppUmid: msg?.rawAppUmid || "",
        rawLaunchArgs: msg?.rawLaunchArgs || "",
        rawActivationType: msg?.rawActivationType || "Foreground",
        sourceHint: msg?.sourceId || "",
      }).catch(() => false);
    },

    mediaControl(id, cmd) {
      return request("media.control", { id, cmd }).catch(() => false);
    },

    setStartup(enabled) {
      return request("startup.set", { enabled: Boolean(enabled) }).catch(() => false);
    },

    refreshApps() {
      return request("apps.refresh", {}).catch(() => null);
    },

    discoverNotifications() {
      return request("notifications.discover", {}).catch(() => null);
    },

    openSettingsApp(section = "island") {
      return request("host.openSettings", { section }).catch(() => false);
    },

    toggleWifi() {
      return request("connectivity.toggleWifi", {}).catch(() => null);
    },

    toggleBluetooth() {
      return request("connectivity.toggleBluetooth", {}).catch(() => null);
    },

    openConnectivitySettings(target) {
      return request("connectivity.openSettings", { target }).catch(() => false);
    },
  };
}
