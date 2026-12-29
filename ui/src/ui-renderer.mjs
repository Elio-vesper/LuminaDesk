import { formatRelativeTime, t } from "./i18n.mjs";
import { sanitizeHex } from "./theme-engine.mjs";

const CLOSE_SVG = `<svg viewBox="0 0 24 24" fill="none" aria-hidden="true"><path d="M7 7l10 10M17 7 7 17" stroke="currentColor" stroke-width="2" stroke-linecap="round"/></svg>`;
const MOON_SVG = `<svg viewBox="0 0 24 24" fill="none" aria-hidden="true"><path d="M19 14.8A7.2 7.2 0 0 1 9.2 5a7.3 7.3 0 1 0 9.8 9.8Z" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round"/></svg>`;
const GEAR_SVG = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><circle cx="12" cy="12" r="3.2"/><path d="M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 1 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 1 1-4 0v-.09A1.65 1.65 0 0 0 9 19.4a1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 1 1-2.83-2.83l.06-.06a1.65 1.65 0 0 0 .33-1.82 1.65 1.65 0 0 0-1.51-1H3a2 2 0 1 1 0-4h.09A1.65 1.65 0 0 0 4.6 9a1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 1 1 2.83-2.83l.06.06a1.65 1.65 0 0 0 1.82.33H9a1.65 1.65 0 0 0 1-1.51V3a2 2 0 1 1 4 0v.09a1.65 1.65 0 0 0 1 1.51 1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 1 1 2.83 2.83l-.06.06a1.65 1.65 0 0 0-.33 1.82V9c.26.604.852.997 1.51 1H21a2 2 0 1 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1Z"/></svg>`;
const WIFI_SVG = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.1" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M5 12.6a10 10 0 0 1 14 0"/><path d="M8.5 16.1a5 5 0 0 1 7 0"/><circle cx="12" cy="19.3" r="1.2" fill="currentColor" stroke="none"/></svg>`;
const BLUETOOTH_SVG = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m7 7 10 10-5 4V3l5 4L7 17"/></svg>`;
const PREV_SVG = `<svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true"><path d="M6 6h2v12H6V6Zm3.5 6 8.5 6V6l-8.5 6Z"/></svg>`;
const NEXT_SVG = `<svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true"><path d="M16 6h2v12h-2V6ZM6 18l8.5-6L6 6v12Z"/></svg>`;
const PLAY_SVG = `<svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true"><path d="M8 5v14l11-7-11-7Z"/></svg>`;
const PAUSE_SVG = `<svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true"><path d="M7 5h3.5v14H7V5Zm6.5 0H17v14h-3.5V5Z"/></svg>`;

const ICON_SVGS = {
  wechat: `<svg viewBox="0 0 24 24" fill="none" aria-hidden="true"><path d="M9.6 4.5C5.9 4.5 3 7 3 10.1c0 1.7.9 3.3 2.4 4.3l-.6 2.1 2.2-1.1c.8.2 1.7.4 2.6.4.4 0 .7 0 1.1-.1-.2-.5-.3-1.1-.3-1.7 0-2.8 2.6-5.1 5.9-5.1h.3C15.9 6.3 13 4.5 9.6 4.5Z" fill="#07C160"/><circle cx="7.6" cy="9.2" r="0.9" fill="#000000"/><circle cx="11.6" cy="9.2" r="0.9" fill="#000000"/><path d="M16.1 10.2c-3 0-5.4 2-5.4 4.5s2.4 4.5 5.4 4.5c.7 0 1.4-.1 2-.3l1.8.9-.5-1.7c1.2-.8 2.1-2 2.1-3.4 0-2.5-2.4-4.5-5.4-4.5Z" fill="#32D67B"/><circle cx="14.4" cy="14" r="0.8" fill="#000000"/><circle cx="17.8" cy="14" r="0.8" fill="#000000"/></svg>`,
  qq: `<svg viewBox="0 0 24 24" fill="none" aria-hidden="true"><path d="M12 3.2c-3.5 0-5.8 2.7-5.8 6.4 0 .6.1 1.2.2 1.8-.9 1.2-1.6 2.7-1.5 3.6.1.6.7.6 1.4-.2.4 1.3 1.2 2.4 2.2 3-.7.4-1.3.9-1.2 1.4.1.6 1.3.8 2.8.8 1 0 1.6-.2 1.9-.4.3.2.9.4 1.9.4 1.5 0 2.7-.2 2.8-.8.1-.5-.5-1-1.2-1.4 1-.6 1.8-1.7 2.2-3 .7.8 1.3.8 1.4.2.1-.9-.6-2.4-1.5-3.6.1-.6.2-1.2.2-1.8 0-3.7-2.3-6.4-5.8-6.4Z" fill="#12B7F5"/><path d="M8.7 13.6c.8-.5 2-.8 3.3-.8s2.5.3 3.3.8c-.4 2.3-1.7 3.8-3.3 3.8s-2.9-1.5-3.3-3.8Z" fill="#F8FAFC"/><circle cx="10.2" cy="9.4" r="1" fill="#000000"/><circle cx="13.8" cy="9.4" r="1" fill="#000000"/><path d="M10.1 11.4c.6.5 3.2.5 3.8 0-.4.9-1.1 1.3-1.9 1.3s-1.5-.4-1.9-1.3Z" fill="#F59E0B"/></svg>`,
  chatgpt: `<svg viewBox="0 0 24 24" fill="none" aria-hidden="true"><circle cx="12" cy="12" r="8.2" stroke="#10A37F" stroke-width="1.8"/><path d="M12 6.8v10.4M7.5 9.4l9 5.2M16.5 9.4l-9 5.2" stroke="#10A37F" stroke-width="1.6" stroke-linecap="round"/><circle cx="12" cy="12" r="2.2" fill="#000000" stroke="#10A37F" stroke-width="1.6"/></svg>`,
  antigravity: `<svg viewBox="0 0 24 24" fill="none" aria-hidden="true"><path d="M12 3.5 14.6 9.4 20.5 12l-5.9 2.6L12 20.5l-2.6-5.9L3.5 12l5.9-2.6L12 3.5Z" fill="#818CF8"/><circle cx="12" cy="12" r="2.3" fill="#F8FAFC"/></svg>`,
  netease: `<svg viewBox="0 0 24 24" fill="none" aria-hidden="true"><circle cx="12" cy="12" r="9" fill="#E60026"/><path d="M10.5 15.5a2 2 0 1 1-1.5-1.9V9.2l5-1.2v5.3a2 2 0 1 1-1.5-1.9V9.9l-2 .5v5.1Z" fill="#FFFFFF"/></svg>`,
  bilibili: `<svg viewBox="0 0 24 24" fill="none" aria-hidden="true"><path d="M7.5 4.5 10 7h4l2.5-2.5" stroke="#FB7299" stroke-width="1.8" stroke-linecap="round"/><rect x="3.5" y="7" width="17" height="12.5" rx="3.5" stroke="#FB7299" stroke-width="1.8"/><path d="M9 12v2M15 12v2" stroke="#FB7299" stroke-width="2" stroke-linecap="round"/></svg>`,
  steam: `<svg viewBox="0 0 24 24" fill="none" aria-hidden="true"><circle cx="12" cy="12" r="9" stroke="#66C0F4" stroke-width="1.8"/><circle cx="14.5" cy="9.5" r="2.5" stroke="#66C0F4" stroke-width="1.6"/><path d="M5 14.5l4.8 2a2.2 2.2 0 1 0 3.2-1.8l1.6-2.7" stroke="#66C0F4" stroke-width="1.6" stroke-linecap="round"/></svg>`,
  game: `<svg viewBox="0 0 24 24" fill="none" aria-hidden="true"><rect x="3.5" y="7.5" width="17" height="9.5" rx="4.5" stroke="#66C0F4" stroke-width="1.8"/><path d="M8.5 10.5v3.5M6.75 12.25h3.5" stroke="#66C0F4" stroke-width="1.7" stroke-linecap="round"/><circle cx="15.3" cy="11.3" r="0.9" fill="#66C0F4"/><circle cx="17.2" cy="13.2" r="0.9" fill="#66C0F4"/></svg>`,
  media: `<svg viewBox="0 0 24 24" fill="none" aria-hidden="true"><circle cx="12" cy="12" r="8.5" stroke="#38BDF8" stroke-width="1.7"/><path d="M10.2 8.7 16 12l-5.8 3.3V8.7Z" fill="#38BDF8"/></svg>`,
  chat: `<svg viewBox="0 0 24 24" fill="none" aria-hidden="true"><path d="M4.5 6.5A2.5 2.5 0 0 1 7 4h10a2.5 2.5 0 0 1 2.5 2.5v7A2.5 2.5 0 0 1 17 16H10l-4.5 3.5V6.5Z" stroke="#38BDF8" stroke-width="1.8" stroke-linejoin="round"/></svg>`,
  other: `<svg viewBox="0 0 24 24" fill="none" aria-hidden="true"><path d="M12 4.5a4.8 4.8 0 0 0-4.8 4.8v2.6c0 .9-.3 1.7-.9 2.4l-.8.9h13l-.8-.9c-.6-.7-.9-1.5-.9-2.4V9.3A4.8 4.8 0 0 0 12 4.5Z" stroke="currentColor" stroke-width="1.7" stroke-linejoin="round"/><path d="M9.8 17.5a2.3 2.3 0 0 0 4.4 0" stroke="currentColor" stroke-width="1.7" stroke-linecap="round"/></svg>`,
};

export function escapeHtml(value) {
  return String(value ?? "")
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&#39;");
}

function renderIconInner(iconKey, label, color, isAlert = false) {
  if (iconKey && ICON_SVGS[iconKey]) return ICON_SVGS[iconKey];
  const ch = escapeHtml(String(label || "?").trim().slice(0, 1).toUpperCase() || "?");
  const safeColor = sanitizeHex(color, "#38BDF8");
  return `<span class="${isAlert ? "island-alert-monogram" : ""}" style="color:${safeColor}">${ch}</span>`;
}

function resolvePrimaryAppLabel(app, locale) {
  return app.labelKey ? t(locale, app.labelKey) : app.label || app.id;
}

function resolvePrimaryAppSub(app, snapshot) {
  if (app.id === "wechat" && snapshot.hasPhoneLinkWeChat && app.connectedSubKey) {
    return t(snapshot.locale, app.connectedSubKey);
  }
  if (app.subKey) return t(snapshot.locale, app.subKey);
  return app.umidPattern || t(snapshot.locale, "discoveredAppSub");
}

export function formatIslandClock(now = Date.now()) {
  const d = new Date(now);
  const hh = String(d.getHours()).padStart(2, "0");
  const mm = String(d.getMinutes()).padStart(2, "0");
  return `${hh}:${mm}`;
}

export function buildIdleMarkup(snapshot, options = {}) {
  const locale = snapshot.locale || "en-US";
  const now = options.now ?? Date.now();
  const timeText = formatIslandClock(now);
  const scale = snapshot.config?.appearance?.scale ?? 1.0;
  const idleLength = snapshot.config?.appearance?.idleLength ?? 1.45;
  const unreadCount = snapshot.unreadCount || 0;
  const dnd = Boolean(snapshot.config?.notifications?.dnd);
  const mediaPlaying = Boolean(snapshot.activeMedia?.playing);
  const latest = snapshot.recentMessages?.[0];
  const conn = snapshot.connectivity || { wifiOn: true, bluetoothOn: false };

  const dotColor =
    unreadCount > 0
      ? latest?.color || "#38BDF8"
      : mediaPlaying
        ? "#E60026"
        : "#38BDF8";
  const dotActive = unreadCount > 0 || (mediaPlaying && !dnd);
  const showTrack = mediaPlaying && !dnd && Boolean(snapshot.activeMedia?.title);

  const eqBars = showTrack
    ? `<span class="island-eq-bars" aria-hidden="true"><span></span><span></span><span></span></span>`
    : "";

  const trackPiece = showTrack
    ? `<span class="island-idle-sep" aria-hidden="true">·</span>${eqBars}<span class="island-idle-track">${escapeHtml(snapshot.activeMedia.title)}</span>`
    : "";

  const statusBadge =
    unreadCount > 0
      ? `<span class="island-idle-badge">${unreadCount > 99 ? "99+" : unreadCount}</span>`
      : dnd
        ? `<span class="island-dnd-glyph" aria-hidden="true">${MOON_SVG}</span>`
        : "";

  return `
    <div
      class="island-shell island-idle-btn"
      role="group"
      aria-label="${escapeHtml(t(locale, "openPanelAria"))}"
      style="--island-scale: ${scale}; --island-idle-length: ${idleLength};"
    >
      <button
        type="button"
        class="island-idle-main-hit"
        data-action="toggle-drawer"
        aria-label="${escapeHtml(t(locale, "openPanelAria"))}"
        aria-expanded="false"
      >
        <span class="island-idle-left">
          <span class="island-idle-time" data-clock="time">${timeText}</span>
          ${trackPiece}
        </span>
        <span class="island-idle-center" aria-hidden="true">
          <span
            class="island-lens-dot"
            data-active="${dotActive ? "true" : "false"}"
            data-playing="${unreadCount === 0 && mediaPlaying && !dnd ? "true" : "false"}"
            style="--dot-color: ${dotColor}"
          ></span>
        </span>
      </button>
      <span class="island-idle-right">
        ${statusBadge}
        <button
          type="button"
          class="island-conn-btn"
          data-action="toggle-wifi"
          data-ctx-action="open-wifi-settings"
          data-indicator="wifi"
          data-on="${conn.wifiOn ? "true" : "false"}"
          title="${escapeHtml(t(locale, "wifiQuickTip"))}"
          aria-label="Wi-Fi"
        >${WIFI_SVG}</button>
        <button
          type="button"
          class="island-conn-btn"
          data-action="toggle-bluetooth"
          data-ctx-action="open-bt-settings"
          data-indicator="bluetooth"
          data-on="${conn.bluetoothOn ? "true" : "false"}"
          title="${escapeHtml(t(locale, "btQuickTip"))}"
          aria-label="Bluetooth"
        >${BLUETOOTH_SVG}</button>
      </span>
    </div>
  `;
}

export function buildAlertMarkup(message, options = {}) {
  const scale = options.scale ?? 1.0;
  const locale = options.locale || "en-US";
  const now = options.now ?? Date.now();
  const color = sanitizeHex(message.color, "#38BDF8");
  const senderText = escapeHtml(message.sender || message.appLabel || t(locale, "fallbackAppLabel"));
  const bodyText = escapeHtml(message.body || t(locale, "fallbackGenericBody"));
  const timeText = escapeHtml(formatRelativeTime(message.timestamp, locale, now));

  return `
    <div
      class="island-shell island-alert"
      role="button"
      tabindex="0"
      data-action="activate-alert"
      aria-label="${senderText} ${bodyText}"
      style="--island-scale: ${scale};"
    >
      <div class="island-alert-icon" style="--icon-ring: ${color}44">
        ${renderIconInner(message.iconKey, message.appLabel, color, true)}
      </div>
      <div class="island-alert-content">
        <div class="island-alert-head">
          <span class="island-alert-sender">${senderText}</span>
          <span class="island-alert-time">${timeText}</span>
        </div>
        <p class="island-alert-body">${bodyText}</p>
      </div>
      <button
        type="button"
        class="island-icon-btn"
        data-action="dismiss-alert"
        aria-label="${escapeHtml(t(locale, "closeAlertAria"))}"
      >
        ${CLOSE_SVG}
      </button>
    </div>
  `;
}

function buildMediaStripMarkup(activeMedia, locale) {
  if (!activeMedia) return "";
  const owner = escapeHtml(activeMedia.ownerName || t(locale, "mediaPlayingDefault"));
  const title = escapeHtml(activeMedia.title || "");
  const author = escapeHtml(activeMedia.author || "");
  const sub = author ? `${owner} · ${author}` : owner;

  return `
    <div class="island-media-strip">
      <div class="island-media-info">
        <span class="island-media-title">${title}</span>
        <span class="island-media-sub">${sub}</span>
      </div>
      <div class="island-media-controls">
        ${activeMedia.controls?.previous ? `<button type="button" class="island-media-btn" data-action="media-control" data-media-cmd="previous" aria-label="${escapeHtml(t(locale, "mediaPrevAria"))}">${PREV_SVG}</button>` : ""}
        <button type="button" class="island-media-btn island-media-btn-primary" data-action="media-control" data-media-cmd="toggle" aria-label="${escapeHtml(activeMedia.playing ? t(locale, "mediaPauseAria") : t(locale, "mediaPlayAria"))}">${activeMedia.playing ? PAUSE_SVG : PLAY_SVG}</button>
        ${activeMedia.controls?.next ? `<button type="button" class="island-media-btn" data-action="media-control" data-media-cmd="next" aria-label="${escapeHtml(t(locale, "mediaNextAria"))}">${NEXT_SVG}</button>` : ""}
      </div>
    </div>
  `;
}

function buildCuratedAppsMarkup(curated, locale, openMenuKey = null) {
  if (!Array.isArray(curated) || curated.length === 0) {
    return `<div class="island-empty-apps">${escapeHtml(t(locale, "noRunningApps"))}</div>`;
  }
  return curated
    .map((item, idx) => {
      const menuKey = `curated:${item.exeKey || idx}`;
      const isOpen = openMenuKey === menuKey;
      const actionBar = isOpen
        ? `
          <div class="island-app-action-bar" role="menu">
            <button type="button" class="island-app-act-pill" data-action="activate-app" data-app-index="${idx}">${escapeHtml(t(locale, "appSwitchAction"))}</button>
            <button type="button" class="island-app-act-pill island-app-act-warn" data-action="close-app" data-app-index="${idx}">${escapeHtml(t(locale, "appCloseWindowAction"))}</button>
            <button type="button" class="island-app-act-pill island-app-act-danger" data-action="force-close-app" data-app-index="${idx}">${escapeHtml(t(locale, "appForceQuitAction"))}</button>
          </div>
        `
        : "";
      return `
        <div class="island-app-entry" data-menu-open="${isOpen ? "true" : "false"}">
          <div class="island-row island-app-row" data-ctx-app-key="${escapeHtml(menuKey)}">
            <button type="button" class="island-app-main" data-action="activate-app" data-app-index="${idx}">
              <div class="island-row-left">
                <div class="island-row-icon">${renderIconInner(item.iconKey, item.label, item.dotColor)}</div>
                <span class="island-row-label">${escapeHtml(item.label)}</span>
              </div>
              <div class="island-app-status">
                <span class="island-recent-dot" style="--dot-color: ${item.dotColor}" aria-hidden="true"></span>
                <span class="island-app-status-text">${escapeHtml(item.statusText)}</span>
              </div>
            </button>
            <div class="island-app-ops">
              <button
                type="button"
                class="island-app-op-btn"
                data-action="toggle-app-menu"
                data-app-key="${escapeHtml(menuKey)}"
                aria-expanded="${isOpen ? "true" : "false"}"
                title="${escapeHtml(t(locale, "appMoreActionsAria"))}"
                aria-label="${escapeHtml(t(locale, "appMoreActionsAria"))}"
              >⋯</button>
              <button
                type="button"
                class="island-app-op-btn island-app-op-close"
                data-action="close-app"
                data-app-index="${idx}"
                title="${escapeHtml(t(locale, "appCloseAction"))}"
                aria-label="${escapeHtml(t(locale, "appCloseAria", { name: item.label }))}"
              >×</button>
            </div>
          </div>
          ${actionBar}
        </div>
      `;
    })
    .join("");
}

function buildExtraAppsMarkup(otherRunning, open, locale, openMenuKey = null) {
  if (!Array.isArray(otherRunning) || otherRunning.length === 0) return "";
  let selectedOtherIdx = -1;
  if (open && openMenuKey && openMenuKey.startsWith("other:")) {
    const keyPart = openMenuKey.slice(6);
    selectedOtherIdx = otherRunning.findIndex((it, i) => String(it.exeKey || i) === keyPart);
  }
  const extraActionBar =
    selectedOtherIdx >= 0
      ? `
        <div class="island-app-action-bar island-extra-action-bar" role="menu">
          <span class="island-extra-act-name">${escapeHtml(otherRunning[selectedOtherIdx].label)}</span>
          <button type="button" class="island-app-act-pill" data-action="activate-other-app" data-other-index="${selectedOtherIdx}">${escapeHtml(t(locale, "appSwitchAction"))}</button>
          <button type="button" class="island-app-act-pill island-app-act-warn" data-action="close-other-app" data-other-index="${selectedOtherIdx}">${escapeHtml(t(locale, "appCloseWindowAction"))}</button>
          <button type="button" class="island-app-act-pill island-app-act-danger" data-action="force-close-other-app" data-other-index="${selectedOtherIdx}">${escapeHtml(t(locale, "appForceQuitAction"))}</button>
        </div>
      `
      : "";

  const chips = open
    ? `
      <div class="island-extra-chips">
        ${otherRunning
          .map((item, idx) => {
            const menuKey = `other:${item.exeKey || idx}`;
            return `
              <span class="island-extra-chip-wrap" data-ctx-app-key="${escapeHtml(menuKey)}" data-selected="${openMenuKey === menuKey ? "true" : "false"}">
                <button type="button" class="island-extra-chip" data-action="activate-other-app" data-other-index="${idx}">
                  ${escapeHtml(item.label)}
                </button>
                <button
                  type="button"
                  class="island-extra-chip-close"
                  data-action="close-other-app"
                  data-other-index="${idx}"
                  title="${escapeHtml(t(locale, "appCloseAction"))}"
                  aria-label="${escapeHtml(t(locale, "appCloseAria", { name: item.label }))}"
                >×</button>
              </span>
            `;
          })
          .join("")}
      </div>
      ${extraActionBar}
    `
    : "";

  return `
    <div class="island-card-group">
      <button type="button" class="island-extra-toggle" data-action="toggle-extra-apps" aria-expanded="${open ? "true" : "false"}">
        <span>${escapeHtml(t(locale, "extraAppsToggle", { count: otherRunning.length }))}</span>
        <span>${escapeHtml(open ? t(locale, "collapseLabel") : t(locale, "expandLabel"))}</span>
      </button>
      ${chips}
    </div>
  `;
}

function buildRecentItemsMarkup(recentMessages, locale, now = Date.now()) {
  if (!Array.isArray(recentMessages) || recentMessages.length === 0) {
    return `<div class="island-recent-empty">${escapeHtml(t(locale, "noRecentMessages"))}</div>`;
  }
  return recentMessages
    .map(
      (msg, idx) => `
        <button type="button" class="island-recent-item" data-action="activate-recent" data-index="${idx}">
          <span class="island-recent-dot" style="--dot-color: ${sanitizeHex(msg.color, "#38BDF8")}" aria-hidden="true"></span>
          <span class="island-recent-main">
            <span class="island-recent-sender">${escapeHtml(msg.sender || msg.appLabel)}</span>
            <span class="island-recent-snippet">${escapeHtml(msg.body || "")}</span>
          </span>
          <span class="island-recent-time">${escapeHtml(formatRelativeTime(msg.timestamp, locale, now))}</span>
        </button>
      `,
    )
    .join("");
}

function buildPrimaryNotifRowsMarkup(snapshot) {
  const locale = snapshot.locale;
  const primaryApps = snapshot.config.notifications.primaryApps || [];
  const rows = primaryApps
    .map((app) => {
      const label = resolvePrimaryAppLabel(app, locale);
      const sub = resolvePrimaryAppSub(app, snapshot);
      const iconKey = app.matchType === "preset" ? app.id : "custom";
      return `
        <div class="island-row">
          <div class="island-row-left">
            <div class="island-row-icon">${renderIconInner(iconKey, label, app.color)}</div>
            <div class="island-row-text">
              <span class="island-row-label">${escapeHtml(label)}</span>
              <span class="island-row-sub">${escapeHtml(sub)}</span>
            </div>
          </div>
          <button
            type="button"
            class="island-switch"
            role="switch"
            aria-checked="${app.enabled ? "true" : "false"}"
            aria-label="${escapeHtml(t(locale, "toggleNotifAria", { name: label }))}"
            data-action="toggle-primary-notif"
            data-source="${escapeHtml(app.id)}"
            style="--switch-color: ${sanitizeHex(app.color, "#38BDF8")}"
          >
            <span class="island-switch-thumb" aria-hidden="true"></span>
          </button>
        </div>
      `;
    })
    .join("");

  return `
    ${rows}
    <div class="island-row">
      <div class="island-row-left">
        <div class="island-row-icon">${ICON_SVGS.other}</div>
        <div class="island-row-text">
          <span class="island-row-label">${escapeHtml(t(locale, "otherNotifsLabel"))}</span>
          <span class="island-row-sub">${escapeHtml(t(locale, "otherNotifsSub"))}</span>
        </div>
      </div>
      <button
        type="button"
        class="island-switch"
        role="switch"
        aria-checked="${snapshot.config.notifications.allowOtherApps ? "true" : "false"}"
        aria-label="${escapeHtml(t(locale, "otherNotifsLabel"))}"
        data-action="toggle-allow-other"
        style="--switch-color: var(--island-focus)"
      >
        <span class="island-switch-thumb" aria-hidden="true"></span>
      </button>
    </div>
  `;
}

function buildConnStripMarkup(conn, locale) {
  const wifiOn = conn?.wifiOn !== false;
  const btOn = Boolean(conn?.bluetoothOn);
  return `
    <div class="island-conn-pill" data-on="${wifiOn ? "true" : "false"}">
      <button type="button" class="island-conn-main" data-action="toggle-wifi">
        <span class="island-conn-pill-ico">${WIFI_SVG}</span>
        <span class="island-conn-pill-txt">
          <strong>Wi-Fi</strong>
          <small>${escapeHtml(wifiOn ? t(locale, "connOn") : t(locale, "connOff"))}</small>
        </span>
      </button>
      <button type="button" class="island-conn-more" data-action="open-wifi-settings" title="${escapeHtml(t(locale, "openSysWifi"))}">›</button>
    </div>
    <div class="island-conn-pill" data-on="${btOn ? "true" : "false"}">
      <button type="button" class="island-conn-main" data-action="toggle-bluetooth">
        <span class="island-conn-pill-ico">${BLUETOOTH_SVG}</span>
        <span class="island-conn-pill-txt">
          <strong>${escapeHtml(t(locale, "btLabel"))}</strong>
          <small>${escapeHtml(btOn ? t(locale, "connOn") : t(locale, "connOff"))}</small>
        </span>
      </button>
      <button type="button" class="island-conn-more" data-action="open-bt-settings" title="${escapeHtml(t(locale, "openSysBt"))}">›</button>
    </div>
  `;
}

export function buildDrawerMarkup(snapshot, options = {}) {
  const locale = snapshot.locale || "en-US";
  const now = options.now ?? Date.now();
  const openAppMenuKey = options.openAppMenuKey ?? null;
  const scale = snapshot.config.appearance.scale ?? 1.0;
  const drawerScale = Math.min(1.25, Math.max(0.92, scale));
  const activeTab = snapshot.config.ui.activeTab === "messages" ? "messages" : "apps";
  const running = snapshot.runningApps || { curated: [], otherRunning: [], allRunning: [] };

  const clearBtn =
    snapshot.recentMessages.length > 0
      ? `<button type="button" class="island-text-btn" data-action="clear-recent">${escapeHtml(t(locale, "clearRecent"))}</button>`
      : "";

  return `
    <section
      class="island-shell island-drawer"
      role="dialog"
      aria-label="${escapeHtml(t(locale, "appTitle"))}"
      style="--island-drawer-scale: ${drawerScale};"
    >
      <header class="island-drawer-header">
        <div class="island-seg-tabs" role="tablist" aria-label="${escapeHtml(t(locale, "tabListAria"))}">
          <button
            type="button"
            class="island-seg-tab"
            role="tab"
            id="island-tab-apps"
            aria-controls="island-panel-apps"
            aria-selected="${activeTab === "apps" ? "true" : "false"}"
            data-action="select-tab"
            data-tab="apps"
          >${escapeHtml(t(locale, "tabApps"))}</button>
          <button
            type="button"
            class="island-seg-tab"
            role="tab"
            id="island-tab-messages"
            aria-controls="island-panel-messages"
            aria-selected="${activeTab === "messages" ? "true" : "false"}"
            data-action="select-tab"
            data-tab="messages"
          >${escapeHtml(t(locale, "tabMessages"))}</button>
        </div>
        <span class="island-drawer-time" data-clock="time">${formatIslandClock(now)}</span>
        <div class="island-drawer-actions">
          <button
            type="button"
            class="island-icon-btn island-icon-btn-surface"
            data-action="toggle-dnd"
            aria-pressed="${snapshot.config.notifications.dnd ? "true" : "false"}"
            aria-label="${escapeHtml(t(locale, "dndAria"))}"
            title="${escapeHtml(t(locale, "dndLabel"))}"
          >${MOON_SVG}</button>
          <button
            type="button"
            class="island-icon-btn island-icon-btn-surface"
            data-action="open-settings-app"
            aria-label="${escapeHtml(t(locale, "settingsAria"))}"
            title="${escapeHtml(t(locale, "settingsAppTitle"))}"
          >${GEAR_SVG}</button>
          <button
            type="button"
            class="island-icon-btn"
            data-action="close-drawer"
            aria-label="${escapeHtml(t(locale, "closePanelAria"))}"
          >${CLOSE_SVG}</button>
        </div>
      </header>

      <div id="island-conn-slot" class="island-conn-strip">
        ${buildConnStripMarkup(snapshot.connectivity, locale)}
      </div>

      <div id="island-panel-apps" class="island-tab-panel" data-tab-panel="apps" role="tabpanel" aria-labelledby="island-tab-apps"${activeTab !== "apps" ? " hidden" : ""}>
        <div id="island-media-slot">${buildMediaStripMarkup(snapshot.activeMedia, locale)}</div>
        <div id="island-apps-list" class="island-card-group">
          ${buildCuratedAppsMarkup(running.curated, locale, openAppMenuKey)}
        </div>
        <div id="island-extra-apps-slot">${buildExtraAppsMarkup(running.otherRunning, Boolean(snapshot.extraAppsOpen), locale, openAppMenuKey)}</div>
      </div>

      <div id="island-panel-messages" class="island-tab-panel" data-tab-panel="messages" role="tabpanel" aria-labelledby="island-tab-messages"${activeTab !== "messages" ? " hidden" : ""}>
        <div id="island-primary-notifs-slot" class="island-card-group">
          ${buildPrimaryNotifRowsMarkup(snapshot)}
        </div>
        <div class="island-card-group">
          <div class="island-row">
            <span class="island-row-label">${escapeHtml(t(locale, "fullscreenPopoutLabel"))}</span>
            <button
              type="button"
              class="island-switch"
              role="switch"
              aria-checked="${snapshot.config.notifications.fullscreenPopout ? "true" : "false"}"
              aria-label="${escapeHtml(t(locale, "fullscreenPopoutLabel"))}"
              data-action="toggle-fullscreen-popout"
              style="--switch-color: var(--island-focus)"
            >
              <span class="island-switch-thumb" aria-hidden="true"></span>
            </button>
          </div>
        </div>
        <div class="island-recent-head">
          <span class="island-sec-label">${escapeHtml(t(locale, "recentHeading"))}</span>
          <span id="island-recent-clear-slot">${clearBtn}</span>
        </div>
        <div id="island-recent-list" class="island-card-group">
          ${buildRecentItemsMarkup(snapshot.recentMessages, locale, now)}
        </div>
      </div>
    </section>
  `;
}

export function createIslandRenderer(stageEl, rootEl, liveEl, handlers = {}) {
  let lastSnapshot = null;
  let lastAnnouncedId = null;
  let renderedViewKey = null;
  let renderedAlertId = null;
  let openAppMenuKey = null;
  let cachedSlots = {};

  function applyThemeVars(snapshot) {
    const vars = snapshot.themeTokens?.cssVars;
    if (vars && stageEl?.style?.setProperty) {
      for (const [k, v] of Object.entries(vars)) {
        stageEl.style.setProperty(k, v);
      }
      if (typeof document !== "undefined" && document.documentElement?.style) {
        for (const [k, v] of Object.entries(vars)) {
          document.documentElement.style.setProperty(k, v);
        }
      }
    }
    if (stageEl?.dataset) {
      stageEl.dataset.mode = snapshot.mode;
      stageEl.dataset.backdrop = snapshot.themeTokens?.useNativeAcrylic ? "acrylic" : "transparent";
    }
  }

  rootEl.addEventListener("click", (event) => {
    const target = event.target?.closest?.("[data-action]");
    if (!target) return;
    const action = target.dataset.action;

    if (action === "toggle-drawer") handlers.onToggleDrawer?.();
    else if (action === "close-drawer") handlers.onCloseDrawer?.();
    else if (action === "dismiss-alert") {
      event.stopPropagation();
      handlers.onDismissAlert?.();
    } else if (action === "activate-alert") {
      if (lastSnapshot?.activeMessage) handlers.onActivateMessage?.(lastSnapshot.activeMessage);
    } else if (action === "open-settings-app") {
      handlers.onOpenSettingsApp?.();
    } else if (action === "toggle-wifi") {
      event.stopPropagation();
      handlers.onToggleWifi?.();
    } else if (action === "toggle-bluetooth") {
      event.stopPropagation();
      handlers.onToggleBluetooth?.();
    } else if (action === "open-wifi-settings") {
      event.stopPropagation();
      handlers.onOpenConnSettings?.("wifi");
    } else if (action === "open-bt-settings") {
      event.stopPropagation();
      handlers.onOpenConnSettings?.("bluetooth");
    } else if (action === "select-tab") {
      handlers.onSelectTab?.(target.dataset.tab);
    } else if (action === "toggle-dnd") {
      handlers.onToggleDnd?.();
    } else if (action === "toggle-fullscreen-popout") {
      handlers.onToggleFullscreenPopout?.();
    } else if (action === "toggle-allow-other") {
      handlers.onToggleAllowOther?.();
    } else if (action === "toggle-primary-notif") {
      handlers.onTogglePrimaryNotif?.(target.dataset.source);
    } else if (action === "toggle-extra-apps") {
      handlers.onToggleExtraApps?.();
    } else if (action === "toggle-app-menu") {
      event.stopPropagation();
      const key = target.dataset.appKey || null;
      openAppMenuKey = openAppMenuKey === key ? null : key;
      if (lastSnapshot?.mode === "drawer") patchMainDrawerInPlace(lastSnapshot);
    } else if (action === "activate-app") {
      const item = lastSnapshot?.runningApps?.curated?.[Number(target.dataset.appIndex)];
      openAppMenuKey = null;
      if (item) handlers.onActivateApp?.(item);
    } else if (action === "close-app" || action === "force-close-app") {
      event.stopPropagation();
      const item = lastSnapshot?.runningApps?.curated?.[Number(target.dataset.appIndex)];
      openAppMenuKey = null;
      if (lastSnapshot?.mode === "drawer") patchMainDrawerInPlace(lastSnapshot);
      if (item) handlers.onCloseApp?.(item, action === "force-close-app");
    } else if (action === "activate-other-app") {
      const item = lastSnapshot?.runningApps?.otherRunning?.[Number(target.dataset.otherIndex)];
      openAppMenuKey = null;
      if (item) handlers.onActivateApp?.(item);
    } else if (action === "close-other-app" || action === "force-close-other-app") {
      event.stopPropagation();
      const item = lastSnapshot?.runningApps?.otherRunning?.[Number(target.dataset.otherIndex)];
      openAppMenuKey = null;
      if (lastSnapshot?.mode === "drawer") patchMainDrawerInPlace(lastSnapshot);
      if (item) handlers.onCloseApp?.(item, action === "force-close-other-app");
    } else if (action === "media-control") {
      const id = lastSnapshot?.activeMedia?.id;
      if (id) handlers.onMediaControl?.(id, target.dataset.mediaCmd);
    } else if (action === "clear-recent") {
      handlers.onClearRecent?.();
    } else if (action === "activate-recent") {
      const msg = lastSnapshot?.recentMessages?.[Number(target.dataset.index)];
      if (msg) handlers.onActivateMessage?.(msg);
    }
  });

  rootEl.addEventListener("contextmenu", (event) => {
    const appCtx = event.target?.closest?.("[data-ctx-app-key]");
    if (appCtx) {
      event.preventDefault();
      const key = appCtx.dataset.ctxAppKey || null;
      openAppMenuKey = openAppMenuKey === key ? null : key;
      if (lastSnapshot?.mode === "drawer") patchMainDrawerInPlace(lastSnapshot);
      return;
    }
    const target = event.target?.closest?.("[data-ctx-action]");
    if (!target) return;
    event.preventDefault();
    if (target.dataset.ctxAction === "open-wifi-settings") {
      handlers.onOpenConnSettings?.("wifi");
    } else if (target.dataset.ctxAction === "open-bt-settings") {
      handlers.onOpenConnSettings?.("bluetooth");
    }
  });

  rootEl.addEventListener("keydown", (event) => {
    if (event.key === "Escape" && lastSnapshot?.mode === "drawer") {
      handlers.onCloseDrawer?.();
      return;
    }
    if (
      (event.key === "ArrowLeft" || event.key === "ArrowRight") &&
      event.target?.getAttribute?.("role") === "tab" &&
      event.target?.dataset?.action === "select-tab"
    ) {
      event.preventDefault();
      handlers.onSelectTab?.(event.target.dataset.tab === "apps" ? "messages" : "apps");
      return;
    }
    if (
      (event.key === "Enter" || event.key === " ") &&
      event.target?.dataset?.action === "activate-alert"
    ) {
      event.preventDefault();
      if (lastSnapshot?.activeMessage) handlers.onActivateMessage?.(lastSnapshot.activeMessage);
    }
  });

  rootEl.addEventListener("pointerenter", () => {
    if (lastSnapshot?.mode === "alert" || lastSnapshot?.mode === "fullscreen-alert") {
      handlers.onHoverAlert?.(true);
    }
  });

  rootEl.addEventListener("pointerleave", () => {
    if (lastSnapshot?.mode === "alert" || lastSnapshot?.mode === "fullscreen-alert") {
      handlers.onHoverAlert?.(false);
    }
  });

  rootEl.addEventListener("focusin", () => {
    if (lastSnapshot?.mode === "alert" || lastSnapshot?.mode === "fullscreen-alert") {
      handlers.onFocusAlert?.(true);
    }
  });

  rootEl.addEventListener("focusout", (event) => {
    if (lastSnapshot?.mode === "alert" || lastSnapshot?.mode === "fullscreen-alert") {
      const next = event?.relatedTarget;
      if (!next || !rootEl.contains(next)) {
        handlers.onFocusAlert?.(false);
      }
    }
  });

  function patchMainDrawerInPlace(snapshot) {
    const locale = snapshot.locale;
    const activeTab = snapshot.config.ui.activeTab === "messages" ? "messages" : "apps";
    const running = snapshot.runningApps || { curated: [], otherRunning: [] };

    for (const tab of ["apps", "messages"]) {
      const btn = rootEl.querySelector(`[data-action="select-tab"][data-tab="${tab}"]`);
      if (btn) btn.setAttribute("aria-selected", activeTab === tab ? "true" : "false");
      const panel = rootEl.querySelector(`[data-tab-panel="${tab}"]`);
      if (panel) panel.hidden = activeTab !== tab;
    }

    const dndBtn = rootEl.querySelector('[data-action="toggle-dnd"]');
    if (dndBtn) dndBtn.setAttribute("aria-pressed", snapshot.config.notifications.dnd ? "true" : "false");

    const fsSw = rootEl.querySelector('[data-action="toggle-fullscreen-popout"]');
    if (fsSw) fsSw.setAttribute("aria-checked", snapshot.config.notifications.fullscreenPopout ? "true" : "false");

    const patchSlot = (key, selector, html) => {
      if (html === cachedSlots[key]) return;
      cachedSlots[key] = html;
      const el = rootEl.querySelector(selector);
      if (el) el.innerHTML = html;
    };

    patchSlot("conn", "#island-conn-slot", buildConnStripMarkup(snapshot.connectivity, locale));
    patchSlot("media", "#island-media-slot", buildMediaStripMarkup(snapshot.activeMedia, locale));
    patchSlot("apps", "#island-apps-list", buildCuratedAppsMarkup(running.curated, locale, openAppMenuKey));
    patchSlot(
      "extra",
      "#island-extra-apps-slot",
      buildExtraAppsMarkup(running.otherRunning, Boolean(snapshot.extraAppsOpen), locale, openAppMenuKey),
    );
    patchSlot("primaryNotifs", "#island-primary-notifs-slot", buildPrimaryNotifRowsMarkup(snapshot));
    patchSlot(
      "clear",
      "#island-recent-clear-slot",
      snapshot.recentMessages.length > 0
        ? `<button type="button" class="island-text-btn" data-action="clear-recent">${escapeHtml(t(locale, "clearRecent"))}</button>`
        : "",
    );
    patchSlot("recent", "#island-recent-list", buildRecentItemsMarkup(snapshot.recentMessages, locale));
  }

  return {
    render(snapshot) {
      lastSnapshot = snapshot;
      applyThemeVars(snapshot);

      if (snapshot.mode === "fullscreen-hidden") {
        if (renderedViewKey !== "fullscreen-hidden") {
          renderedViewKey = "fullscreen-hidden";
          renderedAlertId = null;
          rootEl.innerHTML = "";
        }
        return;
      }

      if (snapshot.mode === "drawer") {
        const viewKey = `drawer:main:${snapshot.locale}`;
        if (renderedViewKey === viewKey) {
          patchMainDrawerInPlace(snapshot);
        } else {
          renderedViewKey = viewKey;
          renderedAlertId = null;
          openAppMenuKey = null;
          cachedSlots = {};
          rootEl.innerHTML = buildDrawerMarkup(snapshot, { openAppMenuKey });
        }
        return;
      }

      openAppMenuKey = null;

      if ((snapshot.mode === "alert" || snapshot.mode === "fullscreen-alert") && snapshot.activeMessage) {
        const alertKey = `alert:${snapshot.activeMessage.id}:${snapshot.config.appearance.scale}:${snapshot.locale}`;
        if (renderedViewKey !== alertKey || renderedAlertId !== snapshot.activeMessage.id) {
          renderedViewKey = alertKey;
          renderedAlertId = snapshot.activeMessage.id;
          rootEl.innerHTML = buildAlertMarkup(snapshot.activeMessage, {
            scale: snapshot.config.appearance.scale,
            locale: snapshot.locale,
          });
        }
        if (liveEl && snapshot.activeMessage.id !== lastAnnouncedId) {
          lastAnnouncedId = snapshot.activeMessage.id;
          liveEl.textContent = `${snapshot.activeMessage.appLabel} ${snapshot.activeMessage.sender} ${snapshot.activeMessage.body}`;
        }
        return;
      }

      const idleKey = [
        "idle",
        snapshot.locale,
        snapshot.unreadCount,
        snapshot.config.notifications.dnd,
        snapshot.config.appearance.scale,
        snapshot.config.appearance.idleLength,
        snapshot.activeMedia?.playing ? snapshot.activeMedia?.title || "p" : "n",
        snapshot.connectivity?.wifiOn ? "w1" : "w0",
        snapshot.connectivity?.bluetoothOn ? "b1" : "b0",
      ].join(":");
      if (renderedViewKey !== idleKey) {
        renderedViewKey = idleKey;
        renderedAlertId = null;
        rootEl.innerHTML = buildIdleMarkup(snapshot);
      }
    },
  };
}
