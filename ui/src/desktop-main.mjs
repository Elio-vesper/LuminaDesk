import {
  buildCalendarGrid,
  classifyFileKind,
  renderFileTypeSvg,
  sanitizeIconDataUri,
} from "./desktop-core.mjs";
import {
  applyDragDelta,
  applyResizeDelta,
  resolveWidgetRect,
} from "./desktop-layout.mjs";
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

function applyDesktopTheme(rootEl, desktopMaterial, transparentInk = "light") {
  const isTransparent = !desktopMaterial || desktopMaterial === "transparent";
  rootEl.dataset.material = isTransparent ? "transparent" : desktopMaterial;
  rootEl.dataset.ink = transparentInk === "dark" ? "dark" : "light";

  const s = document.documentElement.style;
  if (isTransparent) {
    const darkInk = transparentInk === "dark";
    rootEl.dataset.dark = darkInk ? "false" : "true";
    s.setProperty("--desk-bg", "transparent");
    s.setProperty("--desk-card-border", "transparent");
    s.setProperty("--desk-card-hover-bg", darkInk ? "rgba(255, 255, 255, 0.24)" : "rgba(15, 23, 42, 0.22)");
    s.setProperty("--desk-card-hover-border", darkInk ? "rgba(15, 23, 42, 0.22)" : "rgba(255, 255, 255, 0.28)");
    s.setProperty("--desk-card-shadow", "none");
    s.setProperty("--desk-blur", "0px");
    s.setProperty("--desk-well", "transparent");
    s.setProperty("--desk-cell-bg", "transparent");
    s.setProperty("--desk-ink-primary", darkInk ? "#0F172A" : "#FFFFFF");
    s.setProperty("--desk-ink-body", darkInk ? "#1E293B" : "rgba(255, 255, 255, 0.94)");
    s.setProperty("--desk-ink-muted", darkInk ? "#334155" : "rgba(255, 255, 255, 0.84)");
    s.setProperty(
      "--desk-text-shadow",
      darkInk
        ? "0 1px 10px rgba(255, 255, 255, 0.92), 0 0 3px rgba(255, 255, 255, 0.85)"
        : "0 2px 14px rgba(0, 0, 0, 0.62), 0 1px 3px rgba(0, 0, 0, 0.52)",
    );
    s.setProperty("--desk-modal-bg", "rgba(248, 251, 255, 0.92)");
    s.setProperty("--desk-modal-ink", "#0F172A");
    s.setProperty("--desk-modal-muted", "#475569");
    s.setProperty("--desk-modal-well", "rgba(15, 23, 42, 0.06)");
    s.setProperty("--desk-modal-well-hover", "rgba(15, 23, 42, 0.11)");
    s.setProperty("--desk-outer-ring", "rgba(15, 23, 42, 0.12)");
    s.setProperty("--desk-rim", "rgba(255, 255, 255, 0.85)");
    return;
  }

  const preset = MATERIAL_PRESETS[desktopMaterial] || MATERIAL_PRESETS.pearl;
  const tokens = computeMaterialTokens(
    { material: preset.id, tintHex: preset.defaultHex, opacity: preset.defaultOpacity },
    false,
  );
  const dark = !tokens.isLightSurface;
  rootEl.dataset.dark = dark ? "true" : "false";
  s.setProperty("--desk-text-shadow", "none");
  s.setProperty("--desk-blur", "24px");

  if (dark) {
    s.setProperty("--desk-bg", preset.id === "obsidian" ? "rgba(10, 13, 20, 0.86)" : "rgba(18, 24, 36, 0.68)");
    s.setProperty("--desk-card-border", "rgba(255, 255, 255, 0.16)");
    s.setProperty("--desk-card-hover-bg", "rgba(24, 32, 48, 0.78)");
    s.setProperty("--desk-card-hover-border", "rgba(255, 255, 255, 0.28)");
    s.setProperty("--desk-card-shadow", "0 18px 42px rgba(0, 0, 0, 0.30)");
    s.setProperty("--desk-well", "rgba(255, 255, 255, 0.08)");
    s.setProperty("--desk-cell-bg", "rgba(255, 255, 255, 0.08)");
    s.setProperty("--desk-ink-primary", "#F8FAFC");
    s.setProperty("--desk-ink-body", "#E2E8F0");
    s.setProperty("--desk-ink-muted", "#94A3B8");
    s.setProperty("--desk-modal-bg", "rgba(16, 22, 34, 0.92)");
    s.setProperty("--desk-modal-ink", "#F8FAFC");
    s.setProperty("--desk-modal-muted", "#94A3B8");
    s.setProperty("--desk-modal-well", "rgba(255, 255, 255, 0.08)");
    s.setProperty("--desk-modal-well-hover", "rgba(255, 255, 255, 0.14)");
    s.setProperty("--desk-outer-ring", "rgba(255, 255, 255, 0.14)");
    s.setProperty("--desk-rim", "rgba(255, 255, 255, 0.20)");
  } else {
    s.setProperty("--desk-bg", "rgba(246, 249, 253, 0.72)");
    s.setProperty("--desk-card-border", "rgba(15, 23, 42, 0.10)");
    s.setProperty("--desk-card-hover-bg", "rgba(246, 249, 253, 0.84)");
    s.setProperty("--desk-card-hover-border", "rgba(15, 23, 42, 0.18)");
    s.setProperty("--desk-card-shadow", "0 18px 42px rgba(15, 23, 42, 0.14)");
    s.setProperty("--desk-well", "rgba(15, 23, 42, 0.055)");
    s.setProperty("--desk-cell-bg", "rgba(255, 255, 255, 0.42)");
    s.setProperty("--desk-ink-primary", "#0F172A");
    s.setProperty("--desk-ink-body", "#1E293B");
    s.setProperty("--desk-ink-muted", "#475569");
    s.setProperty("--desk-modal-bg", "rgba(250, 252, 255, 0.92)");
    s.setProperty("--desk-modal-ink", "#0F172A");
    s.setProperty("--desk-modal-muted", "#475569");
    s.setProperty("--desk-modal-well", "rgba(15, 23, 42, 0.06)");
    s.setProperty("--desk-modal-well-hover", "rgba(15, 23, 42, 0.11)");
    s.setProperty("--desk-outer-ring", "rgba(15, 23, 42, 0.12)");
    s.setProperty("--desk-rim", "rgba(255, 255, 255, 0.85)");
  }
}

export async function bootDesktopCanvas() {
  const rootEl = document.getElementById("desktop-root");
  if (!rootEl) return;

  const state = {
    osLocale: navigator.language || "zh-CN",
    config: null,
    lastFoldersSig: "",
    folderPreviews: {},
    openFolderId: null,
    currentSubPath: null,
    openEntries: [],
    searchQuery: "",
    appPickerOpen: false,
    installedApps: [],
    calYear: new Date().getFullYear(),
    calMonth: new Date().getMonth(),
  };

  let suppressNextClickUntil = 0;

  function getLocale() {
    return resolveLocale(state.config?.ui?.language || "auto", state.osLocale);
  }

  function getViewport() {
    return {
      w: Math.max(400, window.innerWidth || 1600),
      h: Math.max(320, window.innerHeight || 900),
    };
  }

  function formatClock() {
    const now = new Date();
    const hh = String(now.getHours()).padStart(2, "0");
    const mm = String(now.getMinutes()).padStart(2, "0");
    const locale = getLocale();
    const dateStr = now.toLocaleDateString(locale === "zh-CN" ? "zh-CN" : "en-US", {
      month: "long",
      day: "numeric",
      weekday: "long",
    });
    return { timeStr: `${hh}:${mm}`, dateStr };
  }

  function renderEntryIcon(entry) {
    const kind = classifyFileKind(entry);
    if (kind === "archive" || kind === "folder") {
      return renderFileTypeSvg(kind, entry.name);
    }
    const safeUri = sanitizeIconDataUri(entry.iconDataUri);
    if (safeUri) {
      return `<img src="${esc(safeUri)}" alt="" draggable="false" />`;
    }
    return renderFileTypeSvg(kind, entry.name);
  }

  function rectStyle(rect) {
    return `left:${rect.x}px;top:${rect.y}px;width:${rect.w}px;height:${rect.h}px;--w:${rect.w}px;--h:${rect.h}px;`;
  }

  function renderClockHtml() {
    if (state.config?.desktop?.showClock === false) return "";
    const { w, h } = getViewport();
    const saved = state.config?.desktop?.layout?.clock || null;
    const rect = resolveWidgetRect("clock", saved, 0, w, h);
    const { timeStr, dateStr } = formatClock();
    return `
      <section
        class="desktop-widget bento-glass clock-card"
        data-widget-kind="clock"
        data-widget-id="clock"
        style="${rectStyle(rect)}"
        aria-label="Clock"
      >
        <div id="clock-time-val" class="clock-time">${timeStr}</div>
        <div id="clock-date-val" class="clock-date">${esc(dateStr)}</div>
        <div class="widget-resize-handle" data-resize="true" aria-hidden="true"></div>
      </section>
    `;
  }

  function renderCalendarHtml() {
    if (state.config?.desktop?.showCalendar === false) return "";
    const { w, h } = getViewport();
    const saved = state.config?.desktop?.layout?.calendar || null;
    const rect = resolveWidgetRect("calendar", saved, 0, w, h);
    const locale = getLocale();
    const grid = buildCalendarGrid(state.calYear, state.calMonth, new Date());
    const dows =
      locale === "zh-CN"
        ? ["一", "二", "三", "四", "五", "六", "日"]
        : ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];
    const monthTitle =
      locale === "zh-CN"
        ? `${grid.year}年${grid.monthIndex + 1}月`
        : new Date(grid.year, grid.monthIndex, 1).toLocaleDateString("en-US", {
            month: "long",
            year: "numeric",
          });

    return `
      <section
        class="desktop-widget bento-glass calendar-card"
        data-widget-kind="calendar"
        data-widget-id="calendar"
        style="${rectStyle(rect)}"
        aria-label="Calendar"
      >
        <div class="cal-head">
          <span class="cal-month">${esc(monthTitle)}</span>
          <div class="cal-nav">
            <button type="button" class="cal-btn" data-act="cal-prev" aria-label="Previous month">‹</button>
            <button type="button" class="cal-btn" data-act="cal-today">${esc(t(locale, "desktopToday"))}</button>
            <button type="button" class="cal-btn" data-act="cal-next" aria-label="Next month">›</button>
          </div>
        </div>
        <div class="cal-grid">
          ${dows.map((d) => `<div class="cal-dow">${d}</div>`).join("")}
          ${grid.cells
            .map(
              (c) => `
                <div
                  class="cal-cell"
                  data-muted="${!c.inMonth}"
                  data-weekend="${c.isWeekend}"
                  data-today="${c.isToday}"
                >${c.day}</div>
              `,
            )
            .join("")}
        </div>
        <div class="widget-resize-handle" data-resize="true" aria-hidden="true"></div>
      </section>
    `;
  }

  function renderFolderCardsHtml() {
    const locale = getLocale();
    const { w, h } = getViewport();
    const folders = state.config?.desktop?.folders || [];
    const layoutMap = state.config?.desktop?.layout || {};
    return folders
      .map((f, idx) => {
        const saved = layoutMap[`folder:${f.id}`] || f.rect || null;
        const rect = resolveWidgetRect("folder", saved, idx, w, h);
        const previewItems =
          f.kind === "apps"
            ? (f.apps || []).map((a) => ({
                name: a.name,
                isDirectory: false,
                iconDataUri: a.iconDataUri || "",
              }))
            : state.folderPreviews[f.id] || [];
        const top4 = previewItems.slice(0, 4);
        const cells = [];
        for (let i = 0; i < 4; i++) {
          const item = top4[i];
          cells.push(`<div class="folder-mini-cell">${item ? renderEntryIcon(item) : ""}</div>`);
        }
        return `
          <div
            role="button"
            tabindex="0"
            class="desktop-widget bento-glass large-folder-card"
            data-widget-kind="folder"
            data-widget-id="folder:${esc(f.id)}"
            data-act="open-folder"
            data-id="${esc(f.id)}"
            style="${rectStyle(rect)}"
          >
            <div class="folder-preview-box">${cells.join("")}</div>
            <div class="folder-meta">
              <span class="folder-title">${esc(f.title)}</span>
              <span class="folder-count">${esc(t(locale, "desktopItemCount", { count: previewItems.length }))}</span>
            </div>
            <div class="widget-resize-handle" data-resize="true" aria-hidden="true"></div>
          </div>
        `;
      })
      .join("");
  }

  function buildAppPickerItemsHtml(locale) {
    const q = state.searchQuery.trim().toLowerCase();
    const apps = state.installedApps.filter((a) => !q || a.name.toLowerCase().includes(q));
    if (apps.length === 0) {
      return `<div class="modal-empty">${esc(t(locale, "notifNoMatch"))}</div>`;
    }
    return apps
      .map(
        (app, idx) => `
          <button type="button" class="folder-entry-btn" data-act="pick-installed-app" data-path="${esc(app.targetPath)}" data-name="${esc(app.name)}" data-idx="${idx}">
            <div class="entry-icon-wrap">${renderEntryIcon({ name: app.name, isDirectory: false, iconDataUri: app.iconDataUri })}</div>
            <span class="entry-label">${esc(app.name)}</span>
          </button>
        `,
      )
      .join("");
  }

  function buildFolderEntriesHtml(folder, locale) {
    const q = state.searchQuery.trim().toLowerCase();
    const isDir = folder.kind === "directory";
    const rawItems = isDir
      ? state.openEntries
      : (folder.apps || []).map((a) => ({
          name: a.name,
          fullPath: a.targetPath,
          isDirectory: false,
          iconDataUri: a.iconDataUri || "",
        }));
    const items = q ? rawItems.filter((it) => it.name.toLowerCase().includes(q)) : rawItems;
    if (items.length === 0) {
      return `<div class="modal-empty">${esc(t(locale, "desktopEmptyFolder"))}</div>`;
    }
    return items
      .map(
        (entry, idx) => `
          <button
            type="button"
            class="folder-entry-btn"
            data-act="${entry.isDirectory ? "enter-subdir" : "open-entry"}"
            data-path="${esc(entry.fullPath)}"
            data-index="${idx}"
          >
            ${!isDir ? `<span class="entry-remove-dot" data-act="remove-app-from-group" data-path="${esc(entry.fullPath)}">×</span>` : ""}
            <div class="entry-icon-wrap">${renderEntryIcon(entry)}</div>
            <span class="entry-label">${esc(entry.name)}</span>
          </button>
        `,
      )
      .join("");
  }

  function renderExpandedModalHtml() {
    const locale = getLocale();
    if (!state.openFolderId) return "";
    const folder = (state.config?.desktop?.folders || []).find((f) => f.id === state.openFolderId);
    if (!folder) return "";

    if (state.appPickerOpen) {
      return `
        <div class="folder-backdrop" data-act="close-modals">
          <div class="folder-modal" data-stop="true">
            <div class="modal-header">
              <div class="modal-title-group">
                <button type="button" class="modal-pill-btn" data-act="close-app-picker">← ${esc(t(locale, "desktopBackUp"))}</button>
                <span class="modal-title">${esc(t(locale, "desktopAddApp"))}</span>
              </div>
              <button type="button" class="modal-pill-btn" data-act="close-modals">×</button>
            </div>
            <input id="folder-search-input" type="text" class="modal-search" value="${esc(state.searchQuery)}" placeholder="${esc(t(locale, "desktopSearchFiles"))}" />
            <div id="modal-items-grid" class="modal-items-grid">
              ${buildAppPickerItemsHtml(locale)}
            </div>
          </div>
        </div>
      `;
    }

    const isDir = folder.kind === "directory";
    const canGoUp = isDir && state.currentSubPath && state.currentSubPath !== folder.path;

    return `
      <div class="folder-backdrop" data-act="close-modals">
        <div class="folder-modal" data-stop="true">
          <div class="modal-header">
            <div class="modal-title-group">
              ${canGoUp ? `<button type="button" class="modal-pill-btn" data-act="dir-up">← ${esc(t(locale, "desktopBackUp"))}</button>` : ""}
              <div>
                <div class="modal-title">${esc(folder.title)}</div>
                ${isDir ? `<div class="modal-subpath">${esc(state.currentSubPath || folder.path || "")}</div>` : ""}
              </div>
            </div>
            <div class="modal-actions">
              ${isDir
                ? `<button type="button" class="modal-pill-btn" data-act="open-in-explorer">${esc(t(locale, "desktopOpenInExplorer"))}</button>`
                : `<button type="button" class="modal-pill-btn" data-act="open-app-picker">+ ${esc(t(locale, "desktopAddApp"))}</button>`}
              <button type="button" class="modal-pill-btn modal-pill-danger" data-act="delete-folder">${esc(t(locale, "desktopDeleteFolder"))}</button>
              <button type="button" class="modal-pill-btn" data-act="close-modals">×</button>
            </div>
          </div>
          <input id="folder-search-input" type="text" class="modal-search" value="${esc(state.searchQuery)}" placeholder="${esc(t(locale, "desktopSearchFiles"))}" />
          <div id="modal-items-grid" class="modal-items-grid">
            ${buildFolderEntriesHtml(folder, locale)}
          </div>
        </div>
      </div>
    `;
  }

  function render() {
    applyDesktopTheme(
      rootEl,
      state.config?.appearance?.desktopMaterial || "transparent",
      state.config?.desktop?.transparentInk || "light",
    );

    rootEl.innerHTML = `
      ${renderClockHtml()}
      ${renderCalendarHtml()}
      ${renderFolderCardsHtml()}
      ${renderExpandedModalHtml()}
    `;
  }

  let reqSeq = 1000;
  const reqMap = new Map();
  if (window.chrome?.webview) {
    window.chrome.webview.addEventListener("message", (ev) => {
      let msg;
      try {
        msg = typeof ev.data === "string" ? JSON.parse(ev.data) : ev.data;
      } catch {
        return;
      }
      if (!msg || typeof msg !== "object") return;
      if (msg.type === "response" && reqMap.has(msg.id)) {
        const entry = reqMap.get(msg.id);
        reqMap.delete(msg.id);
        entry.resolve(msg.error ? null : msg.result);
      } else if (msg.type === "event") {
        if (msg.event === "config.changed" && msg.payload) {
          state.config = msg.payload;
          const nextSig = JSON.stringify(state.config?.desktop?.folders || []);
          if (nextSig !== state.lastFoldersSig) {
            state.lastFoldersSig = nextSig;
            refreshAllPreviews().then(() => {
              if (!state.openFolderId) render();
            });
          } else {
            if (!state.openFolderId) render();
          }
        }
      }
    });
  }

  function sendHost(cmd, payload = {}) {
    if (!window.chrome?.webview) return Promise.resolve(null);
    const id = reqSeq++;
    return new Promise((resolve) => {
      reqMap.set(id, { resolve });
      window.chrome.webview.postMessage({ id, cmd, payload });
      setTimeout(() => {
        if (reqMap.has(id)) {
          reqMap.delete(id);
          resolve(null);
        }
      }, 8000);
    });
  }

  async function refreshAllPreviews() {
    const folders = state.config?.desktop?.folders || [];
    for (const f of folders) {
      if (f.kind === "directory" && f.path) {
        const list = await sendHost("desktop.listFolder", { path: f.path, limit: 48 });
        if (Array.isArray(list)) state.folderPreviews[f.id] = list;
      }
    }
  }

  async function openDirectoryPath(pathStr) {
    state.currentSubPath = pathStr;
    const list = await sendHost("desktop.listFolder", { path: pathStr, limit: 200 });
    state.openEntries = Array.isArray(list) ? list : [];
    render();
  }

  function saveDesktopSection(patch) {
    if (!state.config || typeof state.config !== "object") return;
    state.config = {
      ...state.config,
      desktop: { ...(state.config.desktop || {}), ...patch },
    };
    state.lastFoldersSig = JSON.stringify(state.config.desktop.folders || []);
    sendHost("config.save", { config: state.config });
  }

  function persistWidgetRect(widgetId, rect) {
    const nextLayout = { ...(state.config?.desktop?.layout || {}), [widgetId]: rect };
    saveDesktopSection({ layout: nextLayout });
  }

  // Smooth free drag-to-move and corner resize for every widget
  let activeInteraction = null;

  rootEl.addEventListener("pointerdown", (ev) => {
    if (ev.button !== 0 || state.openFolderId) return;
    if (ev.target.closest(".cal-btn")) return;

    const widgetEl = ev.target.closest(".desktop-widget");
    if (!widgetEl) return;

    const kind = widgetEl.dataset.widgetKind || "folder";
    const widgetId = widgetEl.dataset.widgetId || "";
    const isResize = Boolean(ev.target.closest("[data-resize='true']"));
    const box = widgetEl.getBoundingClientRect();
    const startRect = {
      x: Math.round(box.left),
      y: Math.round(box.top),
      w: Math.round(box.width),
      h: Math.round(box.height),
    };

    activeInteraction = {
      el: widgetEl,
      kind,
      widgetId,
      mode: isResize ? "resize" : "drag",
      pointerId: ev.pointerId,
      startX: ev.clientX,
      startY: ev.clientY,
      startRect,
      currentRect: startRect,
      moved: isResize,
    };

    try {
      widgetEl.setPointerCapture(ev.pointerId);
    } catch {
      // Ignore synthetic pointer events without capture.
    }
    if (isResize) {
      ev.preventDefault();
      widgetEl.dataset.interacting = "resize";
    }
  });

  rootEl.addEventListener("pointermove", (ev) => {
    if (!activeInteraction || ev.pointerId !== activeInteraction.pointerId) return;
    const dx = ev.clientX - activeInteraction.startX;
    const dy = ev.clientY - activeInteraction.startY;
    if (!activeInteraction.moved && Math.hypot(dx, dy) < 6) return;

    activeInteraction.moved = true;
    activeInteraction.el.dataset.interacting = activeInteraction.mode;

    const { w, h } = getViewport();
    const nextRect =
      activeInteraction.mode === "resize"
        ? applyResizeDelta(activeInteraction.startRect, dx, dy, activeInteraction.kind, w, h)
        : applyDragDelta(activeInteraction.startRect, dx, dy, activeInteraction.kind, w, h);

    activeInteraction.currentRect = nextRect;
    const st = activeInteraction.el.style;
    st.left = `${nextRect.x}px`;
    st.top = `${nextRect.y}px`;
    st.width = `${nextRect.w}px`;
    st.height = `${nextRect.h}px`;
    st.setProperty("--w", `${nextRect.w}px`);
    st.setProperty("--h", `${nextRect.h}px`);
  });

  function finishInteraction(ev) {
    if (!activeInteraction || ev.pointerId !== activeInteraction.pointerId) return;
    const done = activeInteraction;
    activeInteraction = null;
    delete done.el.dataset.interacting;
    try {
      done.el.releasePointerCapture(ev.pointerId);
    } catch {
      // Ignore.
    }
    if (done.moved) {
      suppressNextClickUntil = Date.now() + 260;
      persistWidgetRect(done.widgetId, done.currentRect);
    }
  }

  rootEl.addEventListener("pointerup", finishInteraction);
  rootEl.addEventListener("pointercancel", finishInteraction);

  rootEl.addEventListener("click", async (ev) => {
    if (Date.now() < suppressNextClickUntil) return;
    const stopEl = ev.target.closest("[data-stop]");
    const actEl = ev.target.closest("[data-act]");
    if (!actEl) return;
    const act = actEl.dataset.act;
    if (act === "close-modals" && stopEl && actEl !== ev.target) return;

    if (act === "cal-prev") {
      state.calMonth -= 1;
      if (state.calMonth < 0) { state.calMonth = 11; state.calYear -= 1; }
      render();
    } else if (act === "cal-next") {
      state.calMonth += 1;
      if (state.calMonth > 11) { state.calMonth = 0; state.calYear += 1; }
      render();
    } else if (act === "cal-today") {
      const now = new Date();
      state.calYear = now.getFullYear();
      state.calMonth = now.getMonth();
      render();
    } else if (act === "open-folder") {
      const f = (state.config?.desktop?.folders || []).find((x) => x.id === actEl.dataset.id);
      if (!f) return;
      state.openFolderId = f.id;
      state.searchQuery = "";
      state.appPickerOpen = false;
      if (f.kind === "directory" && f.path) {
        await openDirectoryPath(f.path);
      } else {
        render();
      }
    } else if (act === "enter-subdir") {
      state.searchQuery = "";
      await openDirectoryPath(actEl.dataset.path);
    } else if (act === "dir-up") {
      const folder = (state.config?.desktop?.folders || []).find((x) => x.id === state.openFolderId);
      if (!folder || !state.currentSubPath) return;
      const parent = state.currentSubPath.replace(/[\\/][^\\/]+[\\/]?$/, "");
      const target = parent && parent.length >= folder.path.length ? parent : folder.path;
      state.searchQuery = "";
      await openDirectoryPath(target);
    } else if (act === "open-entry") {
      sendHost("desktop.openPath", { path: actEl.dataset.path });
    } else if (act === "open-in-explorer") {
      const folder = (state.config?.desktop?.folders || []).find((x) => x.id === state.openFolderId);
      const target = state.currentSubPath || folder?.path;
      if (target) sendHost("desktop.openPath", { path: target });
    } else if (act === "open-app-picker") {
      state.appPickerOpen = true;
      state.searchQuery = "";
      const list = await sendHost("desktop.discoverApps", {});
      state.installedApps = Array.isArray(list) ? list : [];
      render();
    } else if (act === "close-app-picker") {
      state.appPickerOpen = false;
      state.searchQuery = "";
      render();
    } else if (act === "pick-installed-app") {
      const targetPath = actEl.dataset.path;
      const name = actEl.dataset.name;
      const picked = state.installedApps.find((a) => a.targetPath === targetPath);
      const folders = (state.config?.desktop?.folders || []).map((f) => {
        if (f.id !== state.openFolderId) return f;
        const apps = Array.isArray(f.apps) ? [...f.apps] : [];
        if (!apps.some((a) => a.targetPath.toLowerCase() === targetPath.toLowerCase())) {
          apps.push({ name, targetPath, iconDataUri: picked?.iconDataUri || "" });
        }
        return { ...f, apps };
      });
      saveDesktopSection({ folders });
      state.appPickerOpen = false;
      state.searchQuery = "";
      render();
    } else if (act === "remove-app-from-group") {
      ev.stopPropagation();
      const targetPath = actEl.dataset.path;
      const folders = (state.config?.desktop?.folders || []).map((f) => {
        if (f.id !== state.openFolderId) return f;
        return { ...f, apps: (f.apps || []).filter((a) => a.targetPath !== targetPath) };
      });
      saveDesktopSection({ folders });
      render();
    } else if (act === "delete-folder") {
      const folders = (state.config?.desktop?.folders || []).filter((f) => f.id !== state.openFolderId);
      state.openFolderId = null;
      saveDesktopSection({ folders });
      render();
    } else if (act === "close-modals") {
      state.openFolderId = null;
      state.appPickerOpen = false;
      state.searchQuery = "";
      render();
    }
  });

  rootEl.addEventListener("input", (ev) => {
    if (ev.target?.id === "folder-search-input") {
      state.searchQuery = ev.target.value || "";
      const gridEl = document.getElementById("modal-items-grid");
      if (!gridEl) return;
      const locale = getLocale();
      if (state.appPickerOpen) {
        gridEl.innerHTML = buildAppPickerItemsHtml(locale);
      } else {
        const folder = (state.config?.desktop?.folders || []).find((f) => f.id === state.openFolderId);
        if (folder) gridEl.innerHTML = buildFolderEntriesHtml(folder, locale);
      }
    }
  });

  window.addEventListener("keydown", (ev) => {
    if (ev.key === "Escape" && state.openFolderId) {
      state.openFolderId = null;
      state.appPickerOpen = false;
      render();
    }
  });

  window.addEventListener("resize", () => {
    if (!state.openFolderId) render();
  });

  setInterval(() => {
    const tEl = document.getElementById("clock-time-val");
    const dEl = document.getElementById("clock-date-val");
    if (tEl && dEl) {
      const { timeStr, dateStr } = formatClock();
      tEl.textContent = timeStr;
      dEl.textContent = dateStr;
    }
  }, 10000);

  const init = await sendHost("desktop.init", {});
  if (init) {
    state.osLocale = init.osLocale || state.osLocale;
    state.config = init.config;
    state.lastFoldersSig = JSON.stringify(state.config?.desktop?.folders || []);
    if (init.folderPreviews) state.folderPreviews = init.folderPreviews;
  }
  render();
}

if (typeof window !== "undefined" && typeof document !== "undefined") {
  bootDesktopCanvas();
}
