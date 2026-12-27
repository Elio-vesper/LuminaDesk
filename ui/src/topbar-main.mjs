import { resolveLocale, t } from "./i18n.mjs";
import { MATERIAL_PRESETS, computeMaterialTokens } from "./theme-engine.mjs";

function esc(v) {
  return String(v ?? "")
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&#39;");
}

function applyBarTheme(desktopMaterial) {
  const preset = MATERIAL_PRESETS[desktopMaterial] || MATERIAL_PRESETS.pearl;
  const tokens = computeMaterialTokens(
    { material: preset.id, tintHex: preset.defaultHex, opacity: preset.defaultOpacity },
    false,
  );
  const s = document.documentElement.style;
  if (!tokens.isLightSurface) {
    s.setProperty("--bar-bg", preset.id === "obsidian" ? "rgba(8, 10, 16, 0.90)" : "rgba(18, 24, 36, 0.76)");
    s.setProperty("--bar-border", "rgba(255, 255, 255, 0.12)");
    s.setProperty("--bar-ink", "#F8FAFC");
    s.setProperty("--bar-muted", "#94A3B8");
    s.setProperty("--bar-hover", "rgba(255, 255, 255, 0.12)");
    s.setProperty("--bar-menu-bg", "rgba(16, 22, 34, 0.95)");
  } else {
    s.setProperty("--bar-bg", "rgba(246, 249, 253, 0.78)");
    s.setProperty("--bar-border", "rgba(15, 23, 42, 0.08)");
    s.setProperty("--bar-ink", "#0F172A");
    s.setProperty("--bar-muted", "#475569");
    s.setProperty("--bar-hover", "rgba(15, 23, 42, 0.08)");
    s.setProperty("--bar-menu-bg", "rgba(250, 252, 255, 0.95)");
  }
}

export async function bootTopBar() {
  const rootEl = document.getElementById("topbar-root");
  if (!rootEl) return;

  const state = {
    osLocale: navigator.language || "zh-CN",
    config: null,
    activeApp: "",
    batteryPct: null,
    batteryCharging: false,
    networkOnline: true,
    menuOpen: false,
  };

  let seq = 2000;
  const pending = new Map();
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
        if (msg.event === "topbar.closeMenu") {
          if (state.menuOpen) {
            state.menuOpen = false;
            render();
          }
        } else if (msg.event === "config.changed" && msg.payload) {
          state.config = msg.payload;
          render();
        } else if (msg.event === "system.status" && msg.payload) {
          state.activeApp = msg.payload.activeApp || "";
          state.batteryPct = msg.payload.batteryPct;
          state.batteryCharging = Boolean(msg.payload.batteryCharging);
          state.networkOnline = msg.payload.networkOnline !== false;
          render();
        }
      }
    });
  }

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
      }, 4000);
    });
  }

  function getLocale() {
    return resolveLocale(state.config?.ui?.language || "auto", state.osLocale);
  }

  function render() {
    const locale = getLocale();
    applyBarTheme(state.config?.appearance?.desktopMaterial || "pearl");
    const now = new Date();
    const clock = now.toLocaleTimeString(locale === "zh-CN" ? "zh-CN" : "en-US", {
      hour: "2-digit",
      minute: "2-digit",
      hour12: false,
    });
    const appName = state.activeApp || t(locale, "topBarDesktopFallback");
    const batHtml =
      typeof state.batteryPct === "number"
        ? `<span class="bar-pill">${state.batteryCharging ? "⚡" : ""}${state.batteryPct}%</span>`
        : "";

    rootEl.innerHTML = `
      <header class="topbar-strip">
        <div class="topbar-left">
          <button type="button" class="bar-btn" data-act="toggle-menu" aria-label="LuminaDesk Menu">✦</button>
          <span class="bar-active-app">${esc(appName)}</span>
        </div>
        <div></div>
        <div class="topbar-right">
          <span class="bar-pill">${state.networkOnline ? "Wi-Fi" : "Offline"}</span>
          ${batHtml}
          <span id="topbar-clock" class="bar-pill">${clock}</span>
          <button type="button" class="bar-btn" data-act="open-settings" title="${esc(t(locale, "settingsTitle"))}">⚙</button>
        </div>
      </header>
      ${state.menuOpen
        ? `
          <div class="bar-menu">
            <button type="button" class="bar-menu-item" data-act="open-settings">${esc(t(locale, "topBarMenuSettings"))}</button>
            <button type="button" class="bar-menu-item" data-act="toggle-icons">${esc(t(locale, "topBarMenuToggleIcons"))}</button>
            <button type="button" class="bar-menu-item" data-act="restore-shell">${esc(t(locale, "topBarMenuRestoreShell"))}</button>
            <div class="bar-menu-sep"></div>
            <button type="button" class="bar-menu-item" data-act="lock-pc">${esc(t(locale, "topBarMenuLock"))}</button>
            <button type="button" class="bar-menu-item" data-act="exit-app">${esc(t(locale, "topBarMenuExit"))}</button>
          </div>
        `
        : ""}
    `;
  }

  rootEl.addEventListener("click", (ev) => {
    const btn = ev.target.closest("[data-act]");
    if (!btn) return;
    const act = btn.dataset.act;
    if (act === "toggle-menu") {
      state.menuOpen = !state.menuOpen;
      callHost("topbar.setExpanded", { expanded: state.menuOpen });
      render();
    } else if (act === "open-settings") {
      state.menuOpen = false;
      callHost("topbar.setExpanded", { expanded: false });
      callHost("host.openSettings", { section: "modules" });
      render();
    } else if (act === "toggle-icons") {
      state.menuOpen = false;
      callHost("topbar.setExpanded", { expanded: false });
      callHost("shell.toggleDesktopIcons", {});
      render();
    } else if (act === "restore-shell") {
      state.menuOpen = false;
      callHost("topbar.setExpanded", { expanded: false });
      callHost("shell.restoreNative", {});
      render();
    } else if (act === "lock-pc") {
      state.menuOpen = false;
      callHost("topbar.setExpanded", { expanded: false });
      callHost("system.lock", {});
      render();
    } else if (act === "exit-app") {
      callHost("app.exit", {});
    }
  });

  window.addEventListener("keydown", (ev) => {
    if (ev.key === "Escape" && state.menuOpen) {
      state.menuOpen = false;
      callHost("topbar.setExpanded", { expanded: false });
      render();
    }
  });

  setInterval(() => {
    const el = document.getElementById("topbar-clock");
    if (el) {
      el.textContent = new Date().toLocaleTimeString(getLocale() === "zh-CN" ? "zh-CN" : "en-US", {
        hour: "2-digit",
        minute: "2-digit",
        hour12: false,
      });
    }
  }, 15000);

  const init = await callHost("topbar.init", {});
  if (init) {
    state.osLocale = init.osLocale || state.osLocale;
    state.config = init.config;
    if (init.status) {
      state.activeApp = init.status.activeApp || "";
      state.batteryPct = init.status.batteryPct;
      state.batteryCharging = Boolean(init.status.batteryCharging);
      state.networkOnline = init.status.networkOnline !== false;
    }
  }
  render();
}

if (typeof window !== "undefined" && typeof document !== "undefined") {
  bootTopBar();
}
