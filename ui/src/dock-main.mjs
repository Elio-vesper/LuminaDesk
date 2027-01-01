import { applyGlobalUiFont, normalizeDesktopTemplate } from "./desktop-filmstrip.mjs";
import { resolveLocale, t } from "./i18n.mjs";
import { MATERIAL_PRESETS, computeMaterialTokens } from "./theme-engine.mjs";

const SAFE_DOCK_ICON_RE = /^data:image\/(?:png|jpeg|webp|x-icon);base64,[A-Za-z0-9+/=]+$/;

const START_ORB_SVG = `<svg viewBox="0 0 36 36" fill="none" aria-hidden="true">
  <defs>
    <linearGradient id="ld-start-grad" x1="4" y1="3" x2="32" y2="33" gradientUnits="userSpaceOnUse">
      <stop offset="0%" stop-color="#38BDF8"/>
      <stop offset="52%" stop-color="#007AFF"/>
      <stop offset="100%" stop-color="#6366F1"/>
    </linearGradient>
  </defs>
  <rect x="2" y="2" width="32" height="32" rx="10" fill="url(#ld-start-grad)"/>
  <path d="M18 9.2 20.5 15.5 26.8 18 20.5 20.5 18 26.8 15.5 20.5 9.2 18 15.5 15.5 18 9.2Z" fill="#FFFFFF"/>
</svg>`;

const LOCK_SVG = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><rect x="5" y="11" width="14" height="9" rx="2"/><path d="M8 11V7.5a4 4 0 0 1 8 0V11"/></svg>`;
const SLEEP_SVG = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M19 14.8A7.2 7.2 0 0 1 9.2 5a7.3 7.3 0 1 0 9.8 9.8Z"/></svg>`;
const RESTART_SVG = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M21 12a9 9 0 1 1-2.64-6.36"/><path d="M21 3v6h-6"/></svg>`;
const POWER_SVG = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 3v8"/><path d="M18.36 6.64a9 9 0 1 1-12.73 0"/></svg>`;

function esc(v) {
  return String(v ?? "")
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&#39;");
}

function applyDockTheme(desktopMaterial, desktopTemplate = "classic") {
  const tpl = normalizeDesktopTemplate(desktopTemplate);
  const s = document.documentElement.style;
  if (tpl === "chrono-obsidian") {
    s.setProperty("--dock-bg", "linear-gradient(180deg, rgba(30, 36, 48, 0.86) 0%, rgba(16, 20, 28, 0.92) 100%)");
    s.setProperty("--dock-sheet-bg", "rgba(18, 22, 30, 0.95)");
    s.setProperty("--dock-border", "rgba(222, 185, 130, 0.28)");
    s.setProperty("--dock-rim", "rgba(255, 255, 255, 0.20)");
    s.setProperty("--dock-div", "rgba(255, 255, 255, 0.14)");
    s.setProperty("--dock-ink", "#F4F2ED");
    s.setProperty("--dock-muted", "#949BA8");
    s.setProperty("--dock-well", "rgba(255, 255, 255, 0.055)");
    s.setProperty("--dock-well-hover", "rgba(222, 185, 130, 0.14)");
    s.setProperty("--dock-dot", "#DEB982");
    s.setProperty("--dock-tip-bg", "rgba(15, 18, 26, 0.94)");
    s.setProperty("--dock-tip-ink", "#F4F2ED");
    return;
  }
  if (tpl === "chrono-silver") {
    s.setProperty("--dock-bg", "linear-gradient(180deg, rgba(255, 255, 255, 0.88) 0%, rgba(240, 242, 246, 0.84) 100%)");
    s.setProperty("--dock-sheet-bg", "rgba(252, 252, 250, 0.96)");
    s.setProperty("--dock-border", "rgba(20, 24, 32, 0.14)");
    s.setProperty("--dock-rim", "rgba(255, 255, 255, 0.96)");
    s.setProperty("--dock-div", "rgba(20, 24, 32, 0.14)");
    s.setProperty("--dock-ink", "#16191F");
    s.setProperty("--dock-muted", "#5F6673");
    s.setProperty("--dock-well", "rgba(20, 24, 32, 0.045)");
    s.setProperty("--dock-well-hover", "rgba(166, 120, 60, 0.12)");
    s.setProperty("--dock-dot", "#A6783C");
    s.setProperty("--dock-tip-bg", "rgba(255, 255, 255, 0.96)");
    s.setProperty("--dock-tip-ink", "#16191F");
    return;
  }

  const effective =
    !desktopMaterial || desktopMaterial === "transparent" ? "pearl" : desktopMaterial;
  const preset = MATERIAL_PRESETS[effective] || MATERIAL_PRESETS.pearl;
  const tokens = computeMaterialTokens(
    { material: preset.id, tintHex: preset.defaultHex, opacity: preset.defaultOpacity },
    false,
  );
  if (!tokens.isLightSurface) {
    s.setProperty("--dock-bg", preset.id === "obsidian" ? "rgba(10, 12, 18, 0.88)" : "rgba(18, 24, 36, 0.74)");
    s.setProperty("--dock-sheet-bg", "rgba(14, 19, 30, 0.92)");
    s.setProperty("--dock-border", "rgba(255, 255, 255, 0.16)");
    s.setProperty("--dock-rim", "rgba(255, 255, 255, 0.22)");
    s.setProperty("--dock-div", "rgba(255, 255, 255, 0.16)");
    s.setProperty("--dock-ink", "#F8FAFC");
    s.setProperty("--dock-muted", "#94A3B8");
    s.setProperty("--dock-well", "rgba(255, 255, 255, 0.08)");
    s.setProperty("--dock-well-hover", "rgba(255, 255, 255, 0.15)");
    s.setProperty("--dock-dot", "#38BDF8");
    s.setProperty("--dock-tip-bg", "rgba(15, 23, 42, 0.86)");
    s.setProperty("--dock-tip-ink", "#F8FAFC");
  } else {
    s.setProperty("--dock-bg", "rgba(246, 249, 253, 0.74)");
    s.setProperty("--dock-sheet-bg", "rgba(249, 251, 255, 0.93)");
    s.setProperty("--dock-border", "rgba(15, 23, 42, 0.12)");
    s.setProperty("--dock-rim", "rgba(255, 255, 255, 0.88)");
    s.setProperty("--dock-div", "rgba(15, 23, 42, 0.15)");
    s.setProperty("--dock-ink", "#0F172A");
    s.setProperty("--dock-muted", "#475569");
    s.setProperty("--dock-well", "rgba(15, 23, 42, 0.055)");
    s.setProperty("--dock-well-hover", "rgba(15, 23, 42, 0.105)");
    s.setProperty("--dock-dot", "#007AFF");
    s.setProperty("--dock-tip-bg", "rgba(15, 23, 42, 0.86)");
    s.setProperty("--dock-tip-ink", "#F8FAFC");
  }
}

function dockLaunchKey(path, hwnd) {
  return String(path || ("hwnd:" + (hwnd || 0))).trim().toLowerCase();
}

function sameDockItems(previous, next) {
  const fields = ["name", "targetPath", "exeKey", "iconDataUri", "pinned", "running", "windowId"];
  return previous.length === next.length &&
    previous.every((item, idx) => fields.every(field => item[field] === next[idx][field]));
}

// One user intent per target across the icon, Start sheet, and context menu.
// Never retry a timed-out RPC: its native operation may already have dispatched.
export function createDockLaunchController(send, changed, schedule = setTimeout) {
  const status = new Map();
  return {
    state(path, hwnd) { return status.get(dockLaunchKey(path, hwnd)) || ""; },
    async launch(path, hwnd) {
      const id = dockLaunchKey(path, hwnd);
      if (status.has(id)) return;
      status.set(id, "pending");
      changed(id);
      let next;
      try {
        const result = await send("app.activate", { exePath: path || "", windowId: hwnd || null, appUmid: "" });
        next = result === true ? "sent" : result === false ? "unconfirmed" : "timeout";
      } catch { next = "timeout"; }
      status.set(id, next);
      changed(id);
      // Switching an existing HWND can respond quickly; leave the longer guard
      // for a new process whose window may not yet exist.
      const cooldown = next === "sent" ? (hwnd ? 250 : 850) : 2400;
      schedule(() => { status.delete(id); changed(id); }, cooldown);
    },
  };
}

export async function bootDock() {
  const rootEl = document.getElementById("dock-root");
  if (!rootEl) return;

  const state = {
    osLocale: navigator.language || "zh-CN",
    config: null,
    items: [],
    startOpen: false,
    appMenu: null, // { name, targetPath, exeKey, iconDataUri, pinned, running, windowId }
    confirmPower: null, // "restart" | "shutdown" | null
  };
  let confirmTimer = null;

  function getLocale() {
    return resolveLocale(state.config?.ui?.language || "auto", state.osLocale);
  }

  let seq = 3000;
  const pending = new Map();
  const launches = createDockLaunchController(callHost, syncLaunchStatus);
  let lastFont, lastMaterial, lastTemplate;

  function launchLabels(locale) {
    return locale.startsWith("zh")
      ? { pending: "正在打开…", sent: "已发送请求", unconfirmed: "未确认打开，请检查窗口", timeout: "未收到响应，请稍候" }
      : { pending: "Opening…", sent: "Request sent", unconfirmed: "Open not confirmed; check window", timeout: "No response yet; please wait" };
  }

  function syncLaunchStatus(id) {
    // Never replace the Dock DOM on a click/acknowledgment/timeout.
    // Preserving the actual hovered node also preserves its transform and tooltip.
    const labels = launchLabels(getLocale());
    for (const button of rootEl.querySelectorAll('.dock-item[data-act="launch"]')) {
      const hwnd = button.dataset.win ? Number(button.dataset.win) : null;
      if (dockLaunchKey(button.dataset.path, hwnd) !== id) continue;
      const status = launches.state(button.dataset.path, hwnd);
      button.dataset.launchStatus = status;
      button.setAttribute("aria-busy", String(status === "pending"));
      button.setAttribute("aria-description", labels[status] || "");
    }
  }

  function configVisualKey(config) {
    return JSON.stringify([config?.appearance?.uiFont || "", config?.appearance?.desktopMaterial || "transparent",
      normalizeDesktopTemplate(config?.desktop?.template),
      config?.ui?.language || "auto", config?.modules?.showDockStart !== false]);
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
        if (msg.event === "config.changed" && msg.payload) {
          const visualChanged = configVisualKey(state.config) !== configVisualKey(msg.payload);
          state.config = msg.payload;
          if (visualChanged) render();
        } else if (msg.event === "dock.itemsChanged" && Array.isArray(msg.payload)) {
          const itemsChanged = !sameDockItems(state.items, msg.payload);
          state.items = msg.payload;
          if (!itemsChanged) return;
          if (state.appMenu) {
            const fresh = state.items.find(
              (it) =>
                (it.exeKey && state.appMenu.exeKey && it.exeKey === state.appMenu.exeKey) ||
                it.targetPath === state.appMenu.targetPath,
            );
            if (fresh) {
              state.appMenu = { ...fresh };
            } else {
              state.appMenu = null;
              callHost("dock.setAppMenuOpen", { open: false });
            }
          }
          render();
        } else if (msg.event === "dock.closeStart") {
          if (!state.startOpen && !state.confirmPower) return;
          state.startOpen = false;
          clearPowerConfirm();
          render();
        } else if (msg.event === "dock.closePopover") {
          if (!state.startOpen && !state.appMenu && !state.confirmPower) return;
          state.startOpen = false;
          state.appMenu = null;
          clearPowerConfirm();
          render();
        }
      }
    });
  }

  function callHost(cmd, payload = {}) {
    if (!window.chrome?.webview) return Promise.resolve(null);
    const id = seq++;
    return new Promise((resolve) => {
      const timer = setTimeout(() => {
        if (pending.has(id)) {
          pending.delete(id);
          resolve(null);
        }
      }, cmd === "app.activate" ? 5500 : 4000);
      pending.set(id, (result) => { clearTimeout(timer); resolve(result); });
      try { window.chrome.webview.postMessage({ id, cmd, payload }); }
      catch { pending.delete(id); clearTimeout(timer); resolve(null); }
    });
  }

  function clearPowerConfirm() {
    state.confirmPower = null;
    if (confirmTimer) {
      clearTimeout(confirmTimer);
      confirmTimer = null;
    }
  }

  function setStartOpen(open) {
    state.startOpen = Boolean(open);
    if (state.startOpen) state.appMenu = null;
    if (!state.startOpen) clearPowerConfirm();
    callHost("dock.setStartOpen", { open: state.startOpen });
    render();
  }

  function setAppMenu(item) {
    state.appMenu = item ? { ...item } : null;
    if (state.appMenu) {
      state.startOpen = false;
      clearPowerConfirm();
    }
    callHost("dock.setAppMenuOpen", { open: Boolean(state.appMenu) });
    render();
  }

  function renderIcon(item) {
    const uri = String(item.iconDataUri || "").trim();
    if (SAFE_DOCK_ICON_RE.test(uri)) {
      return `<img src="${esc(uri)}" alt="" draggable="false" />`;
    }
    const ch = esc(String(item.name || "A").slice(0, 1).toUpperCase());
    return `<span class="dock-monogram">${ch}</span>`;
  }

  function renderStartSheet(locale, pinned) {
    if (!state.startOpen) return "";
    const quickApps = pinned.slice(0, 8);
    const restartLabel =
      state.confirmPower === "restart"
        ? t(locale, "powerConfirmRestart")
        : t(locale, "powerRestart");
    const shutdownLabel =
      state.confirmPower === "shutdown"
        ? t(locale, "powerConfirmShutdown")
        : t(locale, "powerShutdown");

    return `
      <section class="dock-start-sheet" role="dialog" aria-label="${esc(t(locale, "startMenuTitle"))}">
        <div class="start-head">
          <span class="start-brand">✦ LuminaDesk</span>
          <button type="button" class="start-close-btn" data-act="close-start" aria-label="${esc(t(locale, "closePanelAria"))}">×</button>
        </div>
        ${quickApps.length > 0 ? `
          <div class="start-apps-grid">
            ${quickApps
              .map(
                (app) => `
                  <button type="button" class="start-app-tile" data-act="launch" data-path="${esc(app.targetPath)}" data-win="${app.windowId || ""}">
                    <span class="start-app-icon">${renderIcon(app)}</span>
                    <span class="start-app-name">${esc(app.name)}</span>
                  </button>
                `,
              )
              .join("")}
          </div>
        ` : ""}
        <div class="start-shortcuts">
          <button type="button" class="start-shortcut-btn" data-act="open-settings">⚙ ${esc(t(locale, "startOpenSettings"))}</button>
          <button type="button" class="start-shortcut-btn" data-act="open-win-start">⊞ ${esc(t(locale, "startOpenWinMenu"))}</button>
          <button type="button" class="start-shortcut-btn" data-act="open-taskmgr">▤ ${esc(t(locale, "startOpenTaskMgr"))}</button>
        </div>
        <div class="start-power-row">
          <button type="button" class="power-btn" data-act="power-lock">${LOCK_SVG}<span>${esc(t(locale, "powerLock"))}</span></button>
          <button type="button" class="power-btn" data-act="power-sleep">${SLEEP_SVG}<span>${esc(t(locale, "powerSleep"))}</span></button>
          <button type="button" class="power-btn power-btn-warn" data-armed="${state.confirmPower === "restart" ? "true" : "false"}" data-act="power-restart">${RESTART_SVG}<span>${esc(restartLabel)}</span></button>
          <button type="button" class="power-btn power-btn-danger" data-armed="${state.confirmPower === "shutdown" ? "true" : "false"}" data-act="power-shutdown">${POWER_SVG}<span>${esc(shutdownLabel)}</span></button>
        </div>
      </section>
    `;
  }

  function renderAppMenuSheet(locale) {
    const item = state.appMenu;
    if (!item) return "";
    const openLabel = item.running ? t(locale, "appSwitchAction") : t(locale, "appOpenAction");
    const pinLabel = item.pinned ? t(locale, "dockUnpin") : t(locale, "dockPin");
    return `
      <section class="dock-app-menu" role="menu" aria-label="${esc(item.name)}">
        <div class="dock-menu-head">
          <span class="dock-menu-ico">${renderIcon(item)}</span>
          <div class="dock-menu-meta">
            <span class="dock-menu-title">${esc(item.name)}</span>
            <span class="dock-menu-status" data-running="${item.running ? "true" : "false"}">${esc(item.running ? t(locale, "statusRunning") : pinLabel)}</span>
          </div>
          <button type="button" class="start-close-btn" data-act="close-app-menu" aria-label="${esc(t(locale, "closePanelAria"))}">×</button>
        </div>
        <div class="dock-menu-actions">
          <button type="button" class="dock-menu-btn" data-act="menu-launch">${esc(openLabel)}</button>
          <button type="button" class="dock-menu-btn" data-act="menu-toggle-pin">${esc(pinLabel)}</button>
          ${item.running ? `
            <div class="dock-menu-sep"></div>
            <button type="button" class="dock-menu-btn dock-menu-btn-close" data-act="menu-close-app">✕ ${esc(t(locale, "appCloseWindowAction"))}</button>
            <button type="button" class="dock-menu-btn dock-menu-btn-danger" data-act="menu-force-close">⏻ ${esc(t(locale, "appForceQuitAction"))}</button>
          ` : ""}
        </div>
      </section>
    `;
  }

  function render() {
    const locale = getLocale();
    const font = state.config?.appearance?.uiFont || "";
    const material = state.config?.appearance?.desktopMaterial || "transparent";
    const template = normalizeDesktopTemplate(state.config?.desktop?.template);
    if (font !== lastFont) {
      applyGlobalUiFont(font);
      lastFont = font;
    }
    if (material !== lastMaterial || template !== lastTemplate) {
      applyDockTheme(material, template);
      lastMaterial = material;
      lastTemplate = template;
    }
    const showStart = state.config?.modules?.showDockStart !== false;
    const pinned = state.items.filter((i) => i.pinned);
    const runningExtra = state.items.filter((i) => !i.pinned && i.running);

    const labels = launchLabels(locale);
    const renderBtn = (item) => {
      const status = launches.state(item.targetPath, item.windowId);
      const launchDescription = status ? labels[status] : "";
      return `
      <div class="dock-slot" data-running="${item.running ? "true" : "false"}">
        <button
          type="button"
          class="dock-item"
          data-act="launch"
          data-path="${esc(item.targetPath)}"
          data-exekey="${esc(item.exeKey || "")}"
          data-win="${item.windowId || ""}"
          data-pinned="${item.pinned ? "true" : "false"}"
          data-running="${item.running ? "true" : "false"}"
          data-name="${esc(item.name)}"
          aria-label="${esc(item.name)}"
          aria-description="${esc(launchDescription)}"
          aria-busy="${status === "pending"}"
          data-launch-status="${status}"
        >
          <span class="dock-tooltip">${esc(item.name)}</span>
          <span class="dock-icon">${renderIcon(item)}</span>
          <span class="dock-dot" data-active="${item.running ? "true" : "false"}"></span>
        </button>
        ${item.running ? `
          <button
            type="button"
            class="dock-close-badge"
            data-act="close-app"
            data-path="${esc(item.targetPath)}"
            data-win="${item.windowId || ""}"
            data-name="${esc(item.name)}"
            title="${esc(t(locale, "appCloseAction"))}"
            aria-label="${esc(t(locale, "appCloseAria", { name: item.name }))}"
          >×</button>
        ` : ""}
      </div>
    `;
    };

    const startBtn = showStart
      ? `
          <button
            type="button"
            class="dock-item dock-start-btn"
            data-act="toggle-start"
            aria-expanded="${state.startOpen ? "true" : "false"}"
            aria-label="${esc(t(locale, "startMenuTitle"))}"
          >
            <span class="dock-tooltip">${esc(t(locale, "startMenuTitle"))}</span>
            <span class="dock-icon">${START_ORB_SVG}</span>
            <span class="dock-dot" data-active="${state.startOpen ? "true" : "false"}"></span>
          </button>
          ${pinned.length > 0 || runningExtra.length > 0 ? `<span class="dock-divider"></span>` : ""}
        `
      : "";

    const divider =
      pinned.length > 0 && runningExtra.length > 0 ? `<span class="dock-divider"></span>` : "";

    rootEl.innerHTML = `
      ${renderStartSheet(locale, pinned)}
      ${renderAppMenuSheet(locale)}
      <nav class="dock-pill" aria-label="Application Dock">
        ${startBtn}
        ${pinned.map(renderBtn).join("")}
        ${divider}
        ${runningExtra.map(renderBtn).join("")}
      </nav>
    `;
  }

  rootEl.addEventListener("click", (ev) => {
    const actEl = ev.target.closest("[data-act]");
    if (!actEl) return;
    const act = actEl.dataset.act;

    if (act === "toggle-start") {
      setStartOpen(!state.startOpen);
    } else if (act === "close-start") {
      setStartOpen(false);
    } else if (act === "close-app-menu") {
      setAppMenu(null);
    } else if (act === "close-app") {
      ev.stopPropagation();
      if (state.appMenu) setAppMenu(null);
      const winId = actEl.dataset.win ? Number(actEl.dataset.win) : null;
      callHost("app.close", {
        windowId: winId,
        exePath: actEl.dataset.path || "",
        force: false,
      });
    } else if (act === "menu-launch" && state.appMenu) {
      const target = state.appMenu;
      setAppMenu(null);
      void launches.launch(target.targetPath, target.windowId);
    } else if (act === "menu-toggle-pin" && state.appMenu) {
      const target = state.appMenu;
      setAppMenu(null);
      callHost("dock.togglePin", {
        name: target.name || "",
        targetPath: target.targetPath || "",
      });
    } else if ((act === "menu-close-app" || act === "menu-force-close") && state.appMenu) {
      const target = state.appMenu;
      const force = act === "menu-force-close";
      setAppMenu(null);
      callHost("app.close", {
        windowId: target.windowId ?? null,
        exePath: target.targetPath || "",
        force,
      });
    } else if (act === "launch") {
      if (state.startOpen) setStartOpen(false);
      if (state.appMenu) setAppMenu(null);
      const winId = actEl.dataset.win ? Number(actEl.dataset.win) : null;
      void launches.launch(actEl.dataset.path, winId);
    } else if (act === "open-settings") {
      setStartOpen(false);
      callHost("host.openSettings", { section: "dock" });
    } else if (act === "open-win-start") {
      setStartOpen(false);
      callHost("system.openStartMenu", {});
    } else if (act === "open-taskmgr") {
      setStartOpen(false);
      callHost("system.openTaskManager", {});
    } else if (act === "power-lock") {
      setStartOpen(false);
      callHost("system.lock", {});
    } else if (act === "power-sleep") {
      setStartOpen(false);
      callHost("system.sleep", {});
    } else if (act === "power-restart" || act === "power-shutdown") {
      const kind = act === "power-restart" ? "restart" : "shutdown";
      if (state.confirmPower === kind) {
        clearPowerConfirm();
        setStartOpen(false);
        callHost(kind === "restart" ? "system.restart" : "system.shutdown", {});
      } else {
        clearPowerConfirm();
        state.confirmPower = kind;
        confirmTimer = setTimeout(() => {
          state.confirmPower = null;
          render();
        }, 4200);
        render();
      }
    }
  });

  rootEl.addEventListener("contextmenu", (ev) => {
    const btn = ev.target.closest("[data-act='launch']");
    if (!btn || !btn.dataset.name) return;
    ev.preventDefault();
    const pathStr = btn.dataset.path || "";
    const exeKey = btn.dataset.exekey || "";
    const found = state.items.find(
      (it) => (exeKey && it.exeKey === exeKey) || (pathStr && it.targetPath === pathStr),
    );
    if (found) {
      setAppMenu(found);
    }
  });

  window.addEventListener("keydown", (ev) => {
    if (ev.key === "Escape") {
      if (state.appMenu) setAppMenu(null);
      else if (state.startOpen) setStartOpen(false);
    }
  });

  const init = await callHost("dock.init", {});
  if (init) {
    state.osLocale = init.osLocale || state.osLocale;
    state.config = init.config;
    if (Array.isArray(init.items)) state.items = init.items;
  }
  render();
}

if (typeof window !== "undefined" && typeof document !== "undefined") {
  bootDock();
}
