import { formatRelativeTime, t } from "./i18n.mjs";
import { BUILTIN_NOTIF_PRESETS, pickAccentColor } from "./message-parser.mjs";
import {
  CURATED_SWATCHES,
  MATERIAL_PRESETS,
  hexToRgb,
  hslToHex,
  rgbToHsl,
  sanitizeHex,
} from "./theme-engine.mjs";

const CLOSE_SVG = `<svg viewBox="0 0 24 24" fill="none" aria-hidden="true"><path d="M7 7l10 10M17 7 7 17" stroke="currentColor" stroke-width="2" stroke-linecap="round"/></svg>`;
const MOON_SVG = `<svg viewBox="0 0 24 24" fill="none" aria-hidden="true"><path d="M19 14.8A7.2 7.2 0 0 1 9.2 5a7.3 7.3 0 1 0 9.8 9.8Z" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round"/></svg>`;
const GEAR_SVG = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><circle cx="12" cy="12" r="3.2"/><path d="M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 1 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 1 1-4 0v-.09A1.65 1.65 0 0 0 9 19.4a1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 1 1-2.83-2.83l.06-.06a1.65 1.65 0 0 0 .33-1.82 1.65 1.65 0 0 0-1.51-1H3a2 2 0 1 1 0-4h.09A1.65 1.65 0 0 0 4.6 9a1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 1 1 2.83-2.83l.06.06a1.65 1.65 0 0 0 1.82.33H9a1.65 1.65 0 0 0 1-1.51V3a2 2 0 1 1 4 0v.09a1.65 1.65 0 0 0 1 1.51 1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 1 1 2.83 2.83l-.06.06a1.65 1.65 0 0 0-.33 1.82V9c.26.604.852.997 1.51 1H21a2 2 0 1 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1Z"/></svg>`;
const BACK_SVG = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M15 18l-6-6 6-6"/></svg>`;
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
  const idleLength = snapshot.config?.appearance?.idleLength ?? 1.0;
  const unreadCount = snapshot.unreadCount || 0;
  const dnd = Boolean(snapshot.config?.notifications?.dnd);
  const mediaPlaying = Boolean(snapshot.activeMedia?.playing);
  const latest = snapshot.recentMessages?.[0];
  const dotColor =
    unreadCount > 0
      ? latest?.color || "#38BDF8"
      : mediaPlaying
        ? "#E60026"
        : "#38BDF8";
  const dotActive = unreadCount > 0 || (mediaPlaying && !dnd);
  const showTrack = idleLength >= 1.32 && mediaPlaying && !dnd && Boolean(snapshot.activeMedia?.title);
  const isCalm = unreadCount === 0 && !dnd && !showTrack;

  const rightPiece =
    unreadCount > 0
      ? `<span class="island-idle-badge">${unreadCount > 99 ? "99+" : unreadCount}</span>`
      : dnd
        ? `<span class="island-dnd-glyph" aria-hidden="true">${MOON_SVG}</span>`
        : "";

  const trackPiece = showTrack
    ? `<span class="island-idle-sep" aria-hidden="true">·</span><span class="island-idle-track">${escapeHtml(snapshot.activeMedia.title)}</span>`
    : "";

  return `
    <button
      type="button"
      class="island-shell island-idle-btn"
      data-action="toggle-drawer"
      data-calm="${isCalm ? "true" : "false"}"
      aria-label="${escapeHtml(t(locale, "openPanelAria"))}"
      aria-expanded="false"
      style="--island-scale: ${scale}; --island-idle-length: ${idleLength};"
    >
      <span class="island-idle-left">
        <span
          class="island-lens-dot"
          data-active="${dotActive ? "true" : "false"}"
          data-playing="${unreadCount === 0 && mediaPlaying && !dnd ? "true" : "false"}"
          style="--dot-color: ${dotColor}"
          aria-hidden="true"
        ></span>
        <span class="island-idle-time" data-clock="time">${timeText}</span>
        ${trackPiece}
      </span>
      ${rightPiece}
    </button>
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
  const author = activeMedia.author ? ` · ${escapeHtml(activeMedia.author)}` : "";
  const iconKey = /网易云|cloudmusic|netease/i.test(activeMedia.ownerName || activeMedia.id)
    ? "netease"
    : /bili|哔哩/i.test(activeMedia.ownerName || activeMedia.id)
      ? "bilibili"
      : "media";
  const playLabel = activeMedia.playing ? t(locale, "mediaPauseAria") : t(locale, "mediaPlayAria");
  const playSvg = activeMedia.playing ? PAUSE_SVG : PLAY_SVG;
  const prevDis = activeMedia.controls?.previous === false ? ' disabled aria-disabled="true"' : "";
  const togDis = activeMedia.controls?.togglePlayPause === false ? ' disabled aria-disabled="true"' : "";
  const nextDis = activeMedia.controls?.next === false ? ' disabled aria-disabled="true"' : "";

  return `
    <div class="island-card-group island-media-card">
      <div class="island-media-left">
        <div class="island-row-icon">${renderIconInner(iconKey, owner, "#38BDF8")}</div>
        <div class="island-row-text">
          <span class="island-row-label">${owner}</span>
          <span class="island-row-sub">${title}${author}</span>
        </div>
      </div>
      <div class="island-media-controls">
        <button type="button" class="island-media-btn" data-action="media-control" data-media-cmd="prev" aria-label="${escapeHtml(t(locale, "mediaPrevAria"))}"${prevDis}>${PREV_SVG}</button>
        <button type="button" class="island-media-btn island-media-btn-primary" data-action="media-control" data-media-cmd="toggle" aria-label="${escapeHtml(playLabel)}"${togDis}>${playSvg}</button>
        <button type="button" class="island-media-btn" data-action="media-control" data-media-cmd="next" aria-label="${escapeHtml(t(locale, "mediaNextAria"))}"${nextDis}>${NEXT_SVG}</button>
      </div>
    </div>
  `;
}

function buildCuratedAppsMarkup(curated, locale) {
  if (!Array.isArray(curated) || curated.length === 0) {
    return `<div class="island-recent-empty">${escapeHtml(t(locale, "noRunningApps"))}</div>`;
  }
  return curated
    .map(
      (item, idx) => `
        <button type="button" class="island-app-item" data-action="activate-app" data-app-index="${idx}">
          <div class="island-row-left">
            <div class="island-row-icon">${renderIconInner(item.iconKey, item.label, item.dotColor)}</div>
            <span class="island-row-label">${escapeHtml(item.label)}</span>
          </div>
          <div class="island-app-status">
            <span class="island-recent-dot" style="--dot-color: ${item.dotColor}" aria-hidden="true"></span>
            <span class="island-app-status-text">${escapeHtml(item.statusText)}</span>
          </div>
        </button>
      `,
    )
    .join("");
}

function buildExtraAppsMarkup(otherRunning, open, locale) {
  if (!Array.isArray(otherRunning) || otherRunning.length === 0) return "";
  const chips = open
    ? `
      <div class="island-extra-chips">
        ${otherRunning
          .map(
            (item, idx) => `
              <button type="button" class="island-extra-chip" data-action="activate-other-app" data-other-index="${idx}">
                ${escapeHtml(item.label)}
              </button>
            `,
          )
          .join("")}
      </div>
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

function buildSettingsAppearanceMarkup(snapshot) {
  const locale = snapshot.locale;
  const app = snapshot.config.appearance;
  const hsl = rgbToHsl(hexToRgb(app.tintHex));
  const langPref = snapshot.config.ui.language;

  return `
    <div class="island-tab-panel" data-settings-view="appearance">
      <div class="island-sec-label">${escapeHtml(t(locale, "materialHeading"))}</div>
      <div class="island-mat-grid">
        ${Object.values(MATERIAL_PRESETS)
          .map(
            (m) => `
              <button
                type="button"
                class="island-mat-btn"
                data-action="set-material"
                data-material="${m.id}"
                aria-pressed="${app.material === m.id ? "true" : "false"}"
              >
                <span class="island-mat-name">${escapeHtml(t(locale, m.nameKey))}</span>
                <span class="island-mat-hint">${escapeHtml(t(locale, m.hintKey))}</span>
              </button>
            `,
          )
          .join("")}
      </div>

      <div class="island-card-group island-card-padded">
        <div class="island-swatch-row">
          <span class="island-sec-label">${escapeHtml(t(locale, "customColorHeading"))}</span>
          <input
            type="text"
            class="island-hex-input"
            data-input="tint-hex"
            value="${escapeHtml(app.tintHex)}"
            maxlength="7"
            aria-label="${escapeHtml(t(locale, "customColorHeading"))}"
          />
        </div>
        <div class="island-swatches">
          ${CURATED_SWATCHES.map(
            (sw) => `
              <button
                type="button"
                class="island-swatch"
                data-action="set-swatch"
                data-hex="${sw.hex}"
                aria-label="${escapeHtml(t(locale, sw.labelKey))}"
                aria-pressed="${app.tintHex.toUpperCase() === sw.hex ? "true" : "false"}"
                style="background: ${sw.hex}"
              ></button>
            `,
          ).join("")}
        </div>
        <div class="island-hsl-grid">
          <label class="island-slider-block">
            <span class="island-slider-head">
              <span class="island-sec-label">${escapeHtml(t(locale, "hueLabel"))}</span>
              <span class="island-slider-val" data-readout="hue">${hsl.h}°</span>
            </span>
            <input type="range" class="island-range" data-slider="hue" min="0" max="359" value="${hsl.h}" />
          </label>
          <label class="island-slider-block">
            <span class="island-slider-head">
              <span class="island-sec-label">${escapeHtml(t(locale, "satLabel"))}</span>
              <span class="island-slider-val" data-readout="sat">${hsl.s}%</span>
            </span>
            <input type="range" class="island-range" data-slider="sat" min="0" max="100" value="${hsl.s}" />
          </label>
          <label class="island-slider-block">
            <span class="island-slider-head">
              <span class="island-sec-label">${escapeHtml(t(locale, "lightLabel"))}</span>
              <span class="island-slider-val" data-readout="light">${hsl.l}%</span>
            </span>
            <input type="range" class="island-range" data-slider="light" min="0" max="100" value="${hsl.l}" />
          </label>
        </div>
        <label class="island-slider-block">
          <span class="island-slider-head">
            <span class="island-sec-label">${escapeHtml(t(locale, "opacityLabel"))}</span>
            <span class="island-slider-val" data-readout="opacity">${app.opacity}%</span>
          </span>
          <input type="range" class="island-range" data-slider="opacity" min="35" max="100" value="${app.opacity}" />
        </label>
      </div>

      <div class="island-card-group island-card-padded">
        <label class="island-slider-block">
          <span class="island-slider-head">
            <span class="island-row-label">${escapeHtml(t(locale, "scaleLabel"))}</span>
            <span class="island-slider-val" data-readout="scale">${Math.round(app.scale * 100)}%</span>
          </span>
          <input type="range" class="island-range" data-slider="scale" min="85" max="140" step="1" value="${Math.round(app.scale * 100)}" />
        </label>
        <label class="island-slider-block">
          <span class="island-slider-head">
            <span class="island-row-label">${escapeHtml(t(locale, "idleLengthLabel"))}</span>
            <span class="island-slider-val" data-readout="idleLength">${Math.round(app.idleLength * 100)}%</span>
          </span>
          <input type="range" class="island-range" data-slider="idleLength" min="80" max="180" step="2" value="${Math.round(app.idleLength * 100)}" />
        </label>
      </div>

      <div class="island-card-group">
        <div class="island-row">
          <span class="island-row-label">${escapeHtml(t(locale, "languageLabel"))}</span>
          <div class="island-lang-pills">
            ${[
              ["auto", "langAuto"],
              ["zh-CN", "langZh"],
              ["en-US", "langEn"],
            ]
              .map(
                ([val, k]) => `
                  <button
                    type="button"
                    class="island-chip-btn"
                    data-action="set-language"
                    data-lang="${val}"
                    aria-pressed="${langPref === val ? "true" : "false"}"
                  >${escapeHtml(t(locale, k))}</button>
                `,
              )
              .join("")}
          </div>
        </div>
        <div class="island-row">
          <span class="island-row-label">${escapeHtml(t(locale, "startupLabel"))}</span>
          <button
            type="button"
            class="island-switch"
            role="switch"
            aria-checked="${snapshot.startupEnabled ? "true" : "false"}"
            aria-label="${escapeHtml(t(locale, "startupLabel"))}"
            data-action="toggle-startup"
            style="--switch-color: var(--island-focus)"
          >
            <span class="island-switch-thumb" aria-hidden="true"></span>
          </button>
        </div>
      </div>

      <div class="island-recent-head">
        <span></span>
        <button type="button" class="island-text-btn" data-action="reset-appearance">
          ${escapeHtml(t(locale, "resetAppearance"))}
        </button>
      </div>
    </div>
  `;
}

function buildNotifCandidatesListMarkup(snapshot, searchQuery = "") {
  const locale = snapshot.locale;
  const primaryApps = snapshot.config.notifications.primaryApps || [];
  const primaryIds = new Set(primaryApps.map((a) => a.id));
  const primaryUmids = new Set(
    primaryApps.filter((a) => a.umidPattern).map((a) => a.umidPattern.toLowerCase()),
  );

  const candidates = [];
  for (const preset of BUILTIN_NOTIF_PRESETS) {
    candidates.push({
      key: preset.id,
      id: preset.id,
      label: t(locale, preset.labelKey),
      sub: t(locale, preset.subKey),
      iconKey: preset.id,
      color: preset.color,
      isPrimary: primaryIds.has(preset.id),
      isPreset: true,
    });
  }

  for (const app of primaryApps) {
    if (app.matchType !== "umid") continue;
    candidates.push({
      key: app.id,
      id: app.id,
      appUmid: app.umidPattern,
      label: app.label,
      sub: app.umidPattern,
      iconKey: "custom",
      color: app.color,
      isPrimary: true,
      isPreset: false,
    });
  }

  for (const disc of snapshot.discoveredNotifApps || []) {
    if (!disc?.appUmid) continue;
    const umidLower = disc.appUmid.toLowerCase();
    if (primaryUmids.has(umidLower)) continue;
    if (/yourphonenotifications_com\.tencent\.(mm|mobileqq)|^qq$|antigravity|openai\.codex/i.test(umidLower)) {
      continue;
    }
    const id = `umid:${umidLower}`;
    candidates.push({
      key: id,
      id,
      appUmid: disc.appUmid,
      label: disc.displayName || disc.appUmid,
      sub: disc.appUmid,
      iconKey: "custom",
      color: pickAccentColor(disc.appUmid),
      isPrimary: false,
      isPreset: false,
    });
  }

  const q = String(searchQuery || "").trim().toLowerCase();
  const filtered = q
    ? candidates.filter(
        (c) => c.label.toLowerCase().includes(q) || String(c.sub || "").toLowerCase().includes(q),
      )
    : candidates;

  if (filtered.length === 0) {
    return `<div class="island-recent-empty">${escapeHtml(t(locale, "notifNoMatch"))}</div>`;
  }

  return filtered
    .map(
      (c) => `
        <div class="island-row">
          <div class="island-row-left">
            <div class="island-row-icon">${renderIconInner(c.iconKey, c.label, c.color)}</div>
            <div class="island-row-text">
              <span class="island-row-label">${escapeHtml(c.label)}</span>
              <span class="island-row-sub">${escapeHtml(c.sub)}</span>
            </div>
          </div>
          <button
            type="button"
            class="island-chip-btn"
            data-action="${c.isPrimary ? "remove-primary-notif" : "add-primary-notif"}"
            data-id="${escapeHtml(c.id)}"
            data-umid="${escapeHtml(c.appUmid || "")}"
            data-label="${escapeHtml(c.label)}"
            data-color="${escapeHtml(c.color)}"
            aria-pressed="${c.isPrimary ? "true" : "false"}"
          >
            ${escapeHtml(c.isPrimary ? t(locale, "notifAdded") : t(locale, "notifAdd"))}
          </button>
        </div>
      `,
    )
    .join("");
}

function buildSettingsNotifMarkup(snapshot, searchQuery = "") {
  const locale = snapshot.locale;
  return `
    <div class="island-tab-panel" data-settings-view="notif">
      <div class="island-sec-label">${escapeHtml(t(locale, "notifAppsDesc"))}</div>
      <input
        type="text"
        class="island-search-input"
        data-input="notif-search"
        value="${escapeHtml(searchQuery)}"
        placeholder="${escapeHtml(t(locale, "notifSearchPlaceholder"))}"
        aria-label="${escapeHtml(t(locale, "notifSearchPlaceholder"))}"
      />
      <div id="island-notif-picker-list" class="island-card-group island-list-scroll">
        ${buildNotifCandidatesListMarkup(snapshot, searchQuery)}
      </div>
    </div>
  `;
}

function buildSettingsRunningListMarkup(snapshot) {
  const locale = snapshot.locale;
  const all = snapshot.runningApps?.allRunning || [];
  if (all.length === 0) {
    return `<div class="island-recent-empty">${escapeHtml(t(locale, "noActiveRunningList"))}</div>`;
  }
  return all
    .map(
      (item, idx) => `
        <div class="island-row">
          <div class="island-row-left">
            <div class="island-row-icon">${renderIconInner(item.iconKey, item.label, item.dotColor)}</div>
            <div class="island-row-text">
              <span class="island-row-label">${escapeHtml(item.label)}</span>
              <span class="island-row-sub">${escapeHtml(item.statusText)}</span>
            </div>
          </div>
          <button
            type="button"
            class="island-chip-btn"
            data-action="toggle-pin-running"
            data-running-index="${idx}"
            aria-pressed="${item.isFeatured ? "true" : "false"}"
          >
            ${escapeHtml(item.isFeatured ? t(locale, "pinnedBadge") : t(locale, "pinAction"))}
          </button>
        </div>
      `,
    )
    .join("");
}

function buildSettingsRunningMarkup(snapshot) {
  const locale = snapshot.locale;
  const cats = snapshot.config.runningApps.categories;
  return `
    <div class="island-tab-panel" data-settings-view="running">
      <div class="island-sec-label">${escapeHtml(t(locale, "categoryHeading"))}</div>
      <div class="island-card-group island-card-padded">
        <div class="island-swatches">
          ${[
            ["chat", "catChat"],
            ["media", "catMedia"],
            ["game", "catGame"],
          ]
            .map(
              ([cat, key]) => `
                <button
                  type="button"
                  class="island-chip-btn"
                  data-action="toggle-running-cat"
                  data-category="${cat}"
                  aria-pressed="${cats[cat] ? "true" : "false"}"
                >${escapeHtml(t(locale, key))}</button>
              `,
            )
            .join("")}
        </div>
      </div>
      <div class="island-sec-label">${escapeHtml(t(locale, "runningAppsDesc"))}</div>
      <div id="island-running-picker-list" class="island-card-group island-list-scroll">
        ${buildSettingsRunningListMarkup(snapshot)}
      </div>
    </div>
  `;
}

function buildSettingsModulesMarkup(snapshot) {
  const locale = snapshot.locale;
  const mods = snapshot.config.modules || {};
  const desk = snapshot.config.desktop || {};
  const desktopMat = snapshot.config.appearance.desktopMaterial || "pearl";

  const moduleRows = [
    ["desktopCanvas", "modDesktopCanvas", Boolean(mods.desktopCanvas), "toggle-module"],
    ["showClock", "modShowClock", Boolean(desk.showClock), "toggle-desktop-widget"],
    ["showCalendar", "modShowCalendar", Boolean(desk.showCalendar), "toggle-desktop-widget"],
    ["dock", "modDock", Boolean(mods.dock), "toggle-module"],
    ["autoHideDock", "modAutoHideDock", Boolean(mods.autoHideDock), "toggle-module"],
    ["hideNativeDesktopIcons", "modHideNativeIcons", Boolean(mods.hideNativeDesktopIcons), "toggle-module"],
    ["hideNativeTaskbar", "modHideNativeTaskbar", Boolean(mods.hideNativeTaskbar), "toggle-module"],
  ];

  return `
    <div class="island-tab-panel" data-settings-view="modules">
      <div class="island-sec-label">${escapeHtml(t(locale, "desktopMaterialHeading"))}</div>
      <div class="island-mat-grid">
        ${Object.values(MATERIAL_PRESETS)
          .map(
            (m) => `
              <button
                type="button"
                class="island-mat-btn"
                data-action="set-desktop-material"
                data-material="${m.id}"
                aria-pressed="${desktopMat === m.id ? "true" : "false"}"
              >
                <span class="island-mat-name">${escapeHtml(t(locale, m.nameKey))}</span>
                <span class="island-mat-hint">${escapeHtml(t(locale, m.hintKey))}</span>
              </button>
            `,
          )
          .join("")}
      </div>
      <div class="island-card-group">
        ${moduleRows
          .map(
            ([key, labelKey, checked, action]) => `
              <div class="island-row">
                <span class="island-row-label">${escapeHtml(t(locale, labelKey))}</span>
                <button
                  type="button"
                  class="island-switch"
                  role="switch"
                  aria-checked="${checked ? "true" : "false"}"
                  aria-label="${escapeHtml(t(locale, labelKey))}"
                  data-action="${action}"
                  data-key="${key}"
                  style="--switch-color: var(--island-focus)"
                >
                  <span class="island-switch-thumb" aria-hidden="true"></span>
                </button>
              </div>
            `,
          )
          .join("")}
      </div>
    </div>
  `;
}

export function buildDrawerMarkup(snapshot, options = {}) {
  const locale = snapshot.locale || "en-US";
  const now = options.now ?? Date.now();
  const searchQuery = options.searchQuery || "";
  const scale = snapshot.config.appearance.scale ?? 1.0;
  const drawerScale = Math.min(1.25, Math.max(0.92, scale));
  const activeTab = snapshot.config.ui.activeTab === "messages" ? "messages" : "apps";
  const running = snapshot.runningApps || { curated: [], otherRunning: [], allRunning: [] };

  if (snapshot.settingsOpen) {
    const sec = snapshot.settingsSection || "appearance";
    const body =
      sec === "notif"
        ? buildSettingsNotifMarkup(snapshot, searchQuery)
        : sec === "running"
          ? buildSettingsRunningMarkup(snapshot)
          : sec === "modules"
            ? buildSettingsModulesMarkup(snapshot)
            : buildSettingsAppearanceMarkup(snapshot);

    return `
      <section
        class="island-shell island-drawer"
        role="dialog"
        aria-label="${escapeHtml(t(locale, "settingsTitle"))}"
        style="--island-drawer-scale: ${drawerScale};"
      >
        <header class="island-drawer-header">
          <button type="button" class="island-back-btn" data-action="toggle-settings">
            ${BACK_SVG}
            <span>${escapeHtml(t(locale, "backToDrawer"))}</span>
          </button>
          <span class="island-settings-heading">${escapeHtml(t(locale, "settingsTitle"))}</span>
          <button type="button" class="island-icon-btn" data-action="close-drawer" aria-label="${escapeHtml(t(locale, "closePanelAria"))}">
            ${CLOSE_SVG}
          </button>
        </header>
        <div class="island-subtabs" role="tablist">
          ${[
            ["appearance", "secAppearance"],
            ["modules", "secModules"],
            ["notif", "secNotifApps"],
            ["running", "secRunningApps"],
          ]
            .map(
              ([id, key]) => `
                <button
                  type="button"
                  class="island-subtab"
                  role="tab"
                  data-action="select-settings-sec"
                  data-section="${id}"
                  aria-selected="${sec === id ? "true" : "false"}"
                >${escapeHtml(t(locale, key))}</button>
              `,
            )
            .join("")}
        </div>
        ${body}
      </section>
    `;
  }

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
            data-action="toggle-settings"
            aria-label="${escapeHtml(t(locale, "settingsAria"))}"
            title="${escapeHtml(t(locale, "settingsTitle"))}"
          >${GEAR_SVG}</button>
          <button
            type="button"
            class="island-icon-btn"
            data-action="close-drawer"
            aria-label="${escapeHtml(t(locale, "closePanelAria"))}"
          >${CLOSE_SVG}</button>
        </div>
      </header>

      <div id="island-panel-apps" class="island-tab-panel" data-tab-panel="apps" role="tabpanel" aria-labelledby="island-tab-apps"${activeTab !== "apps" ? " hidden" : ""}>
        <div id="island-media-slot">${buildMediaStripMarkup(snapshot.activeMedia, locale)}</div>
        <div id="island-apps-list" class="island-card-group">
          ${buildCuratedAppsMarkup(running.curated, locale)}
        </div>
        <div id="island-extra-apps-slot">${buildExtraAppsMarkup(running.otherRunning, Boolean(snapshot.extraAppsOpen), locale)}</div>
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
  let notifSearchQuery = "";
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
    } else if (action === "toggle-settings") {
      handlers.onToggleSettings?.();
    } else if (action === "select-tab") {
      handlers.onSelectTab?.(target.dataset.tab);
    } else if (action === "select-settings-sec") {
      handlers.onSelectSettingsSection?.(target.dataset.section);
    } else if (action === "toggle-dnd") {
      handlers.onToggleDnd?.();
    } else if (action === "toggle-fullscreen-popout") {
      handlers.onToggleFullscreenPopout?.();
    } else if (action === "toggle-allow-other") {
      handlers.onToggleAllowOther?.();
    } else if (action === "toggle-primary-notif") {
      handlers.onTogglePrimaryNotif?.(target.dataset.source);
    } else if (action === "add-primary-notif") {
      handlers.onAddPrimaryNotif?.({
        id: target.dataset.id,
        appUmid: target.dataset.umid,
        displayName: target.dataset.label,
        color: target.dataset.color,
      });
    } else if (action === "remove-primary-notif") {
      handlers.onRemovePrimaryNotif?.(target.dataset.id);
    } else if (action === "toggle-extra-apps") {
      handlers.onToggleExtraApps?.();
    } else if (action === "activate-app") {
      const item = lastSnapshot?.runningApps?.curated?.[Number(target.dataset.appIndex)];
      if (item) handlers.onActivateApp?.(item);
    } else if (action === "activate-other-app") {
      const item = lastSnapshot?.runningApps?.otherRunning?.[Number(target.dataset.otherIndex)];
      if (item) handlers.onActivateApp?.(item);
    } else if (action === "toggle-pin-running") {
      const item = lastSnapshot?.runningApps?.allRunning?.[Number(target.dataset.runningIndex)];
      if (item) handlers.onTogglePinRunning?.(item);
    } else if (action === "toggle-running-cat") {
      handlers.onToggleRunningCategory?.(target.dataset.category);
    } else if (action === "media-control") {
      const id = lastSnapshot?.activeMedia?.id;
      if (id) handlers.onMediaControl?.(id, target.dataset.mediaCmd);
    } else if (action === "clear-recent") {
      handlers.onClearRecent?.();
    } else if (action === "activate-recent") {
      const msg = lastSnapshot?.recentMessages?.[Number(target.dataset.index)];
      if (msg) handlers.onActivateMessage?.(msg);
    } else if (action === "set-material") {
      handlers.onUpdateAppearance?.({ material: target.dataset.material });
    } else if (action === "set-desktop-material") {
      handlers.onUpdateAppearance?.({ desktopMaterial: target.dataset.material });
    } else if (action === "toggle-module") {
      handlers.onToggleModule?.(target.dataset.key);
    } else if (action === "toggle-desktop-widget") {
      handlers.onToggleDesktopWidget?.(target.dataset.key);
    } else if (action === "set-swatch") {
      handlers.onUpdateAppearance?.({ tintHex: target.dataset.hex });
    } else if (action === "reset-appearance") {
      handlers.onResetAppearance?.();
    } else if (action === "set-language") {
      handlers.onSetLanguage?.(target.dataset.lang);
    } else if (action === "toggle-startup") {
      handlers.onToggleStartup?.(!lastSnapshot?.startupEnabled);
    }
  });

  rootEl.addEventListener("input", (event) => {
    const el = event.target;
    if (!el || !el.dataset) return;

    if (el.dataset.slider) {
      const kind = el.dataset.slider;
      const val = Number(el.value);
      if (kind === "opacity") {
        handlers.onUpdateAppearance?.({ opacity: val });
      } else if (kind === "scale") {
        handlers.onUpdateAppearance?.({ scale: Math.round(val) / 100 });
      } else if (kind === "idleLength") {
        handlers.onUpdateAppearance?.({ idleLength: Math.round(val) / 100 });
      } else if (kind === "hue" || kind === "sat" || kind === "light") {
        const cur = rgbToHsl(hexToRgb(lastSnapshot?.config?.appearance?.tintHex || "#000000"));
        const nextHsl = {
          h: kind === "hue" ? val : cur.h,
          s: kind === "sat" ? val : cur.s,
          l: kind === "light" ? val : cur.l,
        };
        handlers.onUpdateAppearance?.({ tintHex: hslToHex(nextHsl) });
      }
      return;
    }

    if (el.dataset.input === "tint-hex") {
      const cleaned = el.value.trim();
      if (/^#?[0-9a-fA-F]{6}$/.test(cleaned)) {
        handlers.onUpdateAppearance?.({ tintHex: sanitizeHex(cleaned) });
      }
      return;
    }

    if (el.dataset.input === "notif-search") {
      notifSearchQuery = el.value || "";
      if (lastSnapshot) {
        const listEl = rootEl.querySelector("#island-notif-picker-list");
        if (listEl) listEl.innerHTML = buildNotifCandidatesListMarkup(lastSnapshot, notifSearchQuery);
      }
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

  function patchSettingsInPlace(snapshot) {
    const sec = snapshot.settingsSection;
    if (sec === "appearance") {
      const app = snapshot.config.appearance;
      const hsl = rgbToHsl(hexToRgb(app.tintHex));
      const drawerEl = rootEl.querySelector(".island-drawer");
      if (drawerEl?.style?.setProperty) {
        const drawerScale = Math.min(1.25, Math.max(0.92, app.scale ?? 1.0));
        drawerEl.style.setProperty("--island-drawer-scale", String(drawerScale));
      }
      const setReadout = (key, text) => {
        const el = rootEl.querySelector(`[data-readout="${key}"]`);
        if (el) el.textContent = text;
      };
      const setSliderVal = (key, val) => {
        const el = rootEl.querySelector(`[data-slider="${key}"]`);
        if (el && (typeof document === "undefined" || document.activeElement !== el)) {
          el.value = String(val);
        }
      };
      setReadout("hue", `${hsl.h}°`);
      setReadout("sat", `${hsl.s}%`);
      setReadout("light", `${hsl.l}%`);
      setReadout("opacity", `${app.opacity}%`);
      setReadout("scale", `${Math.round(app.scale * 100)}%`);
      setReadout("idleLength", `${Math.round(app.idleLength * 100)}%`);
      setSliderVal("hue", hsl.h);
      setSliderVal("sat", hsl.s);
      setSliderVal("light", hsl.l);
      setSliderVal("opacity", app.opacity);
      setSliderVal("scale", Math.round(app.scale * 100));
      setSliderVal("idleLength", Math.round(app.idleLength * 100));

      const hexInput = rootEl.querySelector('[data-input="tint-hex"]');
      if (hexInput && (typeof document === "undefined" || document.activeElement !== hexInput)) {
        hexInput.value = app.tintHex;
      }

      for (const btn of rootEl.querySelectorAll('[data-action="set-material"]')) {
        btn.setAttribute("aria-pressed", btn.dataset.material === app.material ? "true" : "false");
      }
      for (const btn of rootEl.querySelectorAll('[data-action="set-swatch"]')) {
        btn.setAttribute(
          "aria-pressed",
          btn.dataset.hex.toUpperCase() === app.tintHex.toUpperCase() ? "true" : "false",
        );
      }
      for (const btn of rootEl.querySelectorAll('[data-action="set-language"]')) {
        btn.setAttribute(
          "aria-pressed",
          btn.dataset.lang === snapshot.config.ui.language ? "true" : "false",
        );
      }
      const startSw = rootEl.querySelector('[data-action="toggle-startup"]');
      if (startSw) startSw.setAttribute("aria-checked", snapshot.startupEnabled ? "true" : "false");
      return;
    }

    if (sec === "notif") {
      const next = buildNotifCandidatesListMarkup(snapshot, notifSearchQuery);
      if (next !== cachedSlots.notifPicker) {
        cachedSlots.notifPicker = next;
        const listEl = rootEl.querySelector("#island-notif-picker-list");
        if (listEl) listEl.innerHTML = next;
      }
      return;
    }

    if (sec === "running") {
      const cats = snapshot.config.runningApps.categories;
      for (const btn of rootEl.querySelectorAll('[data-action="toggle-running-cat"]')) {
        btn.setAttribute("aria-pressed", cats[btn.dataset.category] ? "true" : "false");
      }
      const next = buildSettingsRunningListMarkup(snapshot);
      if (next !== cachedSlots.runningPicker) {
        cachedSlots.runningPicker = next;
        const listEl = rootEl.querySelector("#island-running-picker-list");
        if (listEl) listEl.innerHTML = next;
      }
      return;
    }

    if (sec === "modules") {
      const desktopMat = snapshot.config.appearance.desktopMaterial || "pearl";
      for (const btn of rootEl.querySelectorAll('[data-action="set-desktop-material"]')) {
        btn.setAttribute("aria-pressed", btn.dataset.material === desktopMat ? "true" : "false");
      }
      for (const sw of rootEl.querySelectorAll('[data-action="toggle-module"]')) {
        sw.setAttribute("aria-checked", snapshot.config.modules?.[sw.dataset.key] ? "true" : "false");
      }
      for (const sw of rootEl.querySelectorAll('[data-action="toggle-desktop-widget"]')) {
        sw.setAttribute("aria-checked", snapshot.config.desktop?.[sw.dataset.key] ? "true" : "false");
      }
    }
  }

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

    patchSlot("media", "#island-media-slot", buildMediaStripMarkup(snapshot.activeMedia, locale));
    patchSlot("apps", "#island-apps-list", buildCuratedAppsMarkup(running.curated, locale));
    patchSlot(
      "extra",
      "#island-extra-apps-slot",
      buildExtraAppsMarkup(running.otherRunning, Boolean(snapshot.extraAppsOpen), locale),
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
        const viewKey = snapshot.settingsOpen
          ? `drawer:settings:${snapshot.settingsSection}:${snapshot.locale}`
          : `drawer:main:${snapshot.locale}`;
        if (renderedViewKey === viewKey) {
          if (snapshot.settingsOpen) patchSettingsInPlace(snapshot);
          else patchMainDrawerInPlace(snapshot);
        } else {
          renderedViewKey = viewKey;
          renderedAlertId = null;
          cachedSlots = {};
          rootEl.innerHTML = buildDrawerMarkup(snapshot, { searchQuery: notifSearchQuery });
        }
        return;
      }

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

      renderedViewKey = "idle";
      renderedAlertId = null;
      rootEl.innerHTML = buildIdleMarkup(snapshot);
    },
  };
}
