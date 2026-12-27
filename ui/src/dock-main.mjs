import { MATERIAL_PRESETS, computeMaterialTokens } from "./theme-engine.mjs";

const SAFE_DOCK_ICON_RE = /^data:image\/(?:png|jpeg|webp|x-icon);base64,[A-Za-z0-9+/=]+$/;

function esc(v) {
  return String(v ?? "")
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&#39;");
}

function applyDockTheme(desktopMaterial) {
  const preset = MATERIAL_PRESETS[desktopMaterial] || MATERIAL_PRESETS.pearl;
  const tokens = computeMaterialTokens(
    { material: preset.id, tintHex: preset.defaultHex, opacity: preset.defaultOpacity },
    false,
  );
  const s = document.documentElement.style;
  if (!tokens.isLightSurface) {
    s.setProperty("--dock-bg", preset.id === "obsidian" ? "rgba(10, 12, 18, 0.88)" : "rgba(18, 24, 36, 0.72)");
    s.setProperty("--dock-border", "rgba(255, 255, 255, 0.16)");
    s.setProperty("--dock-rim", "rgba(255, 255, 255, 0.22)");
    s.setProperty("--dock-div", "rgba(255, 255, 255, 0.16)");
    s.setProperty("--dock-dot", "#38BDF8");
  } else {
    s.setProperty("--dock-bg", "rgba(246, 249, 253, 0.74)");
    s.setProperty("--dock-border", "rgba(15, 23, 42, 0.12)");
    s.setProperty("--dock-rim", "rgba(255, 255, 255, 0.88)");
    s.setProperty("--dock-div", "rgba(15, 23, 42, 0.15)");
    s.setProperty("--dock-dot", "#007AFF");
  }
}

export async function bootDock() {
  const rootEl = document.getElementById("dock-root");
  if (!rootEl) return;

  const state = {
    config: null,
    items: [], // { name, targetPath, exeKey, iconDataUri, pinned, running, windowId }
  };

  let seq = 3000;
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
        if (msg.event === "config.changed" && msg.payload) {
          state.config = msg.payload;
          render();
        } else if (msg.event === "dock.itemsChanged" && Array.isArray(msg.payload)) {
          state.items = msg.payload;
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

  function renderIcon(item) {
    const uri = String(item.iconDataUri || "").trim();
    if (SAFE_DOCK_ICON_RE.test(uri)) {
      return `<img src="${esc(uri)}" alt="" draggable="false" />`;
    }
    const ch = esc(String(item.name || "A").slice(0, 1).toUpperCase());
    return `<span class="dock-monogram">${ch}</span>`;
  }

  function render() {
    applyDockTheme(state.config?.appearance?.desktopMaterial || "pearl");
    const pinned = state.items.filter((i) => i.pinned);
    const runningExtra = state.items.filter((i) => !i.pinned && i.running);

    const renderBtn = (item) => `
      <button
        type="button"
        class="dock-item"
        data-act="launch"
        data-path="${esc(item.targetPath)}"
        data-win="${item.windowId || ""}"
        data-pinned="${item.pinned ? "true" : "false"}"
        data-name="${esc(item.name)}"
        aria-label="${esc(item.name)}"
      >
        <span class="dock-tooltip">${esc(item.name)}</span>
        <span class="dock-icon">${renderIcon(item)}</span>
        <span class="dock-dot" data-active="${item.running ? "true" : "false"}"></span>
      </button>
    `;

    const divider =
      pinned.length > 0 && runningExtra.length > 0 ? `<span class="dock-divider"></span>` : "";

    rootEl.innerHTML = `
      <nav class="dock-pill" aria-label="Application Dock">
        ${pinned.map(renderBtn).join("")}
        ${divider}
        ${runningExtra.map(renderBtn).join("")}
      </nav>
    `;
  }

  rootEl.addEventListener("click", (ev) => {
    const btn = ev.target.closest("[data-act='launch']");
    if (!btn) return;
    const winId = btn.dataset.win ? Number(btn.dataset.win) : null;
    callHost("app.activate", {
      windowId: winId,
      exePath: btn.dataset.path || "",
      appUmid: "",
    });
  });

  rootEl.addEventListener("contextmenu", (ev) => {
    const btn = ev.target.closest("[data-act='launch']");
    if (!btn) return;
    ev.preventDefault();
    callHost("dock.togglePin", {
      name: btn.dataset.name || "",
      targetPath: btn.dataset.path || "",
    });
  });

  const init = await callHost("dock.init", {});
  if (init) {
    state.config = init.config;
    if (Array.isArray(init.items)) state.items = init.items;
  }
  render();
}

if (typeof window !== "undefined" && typeof document !== "undefined") {
  bootDock();
}
