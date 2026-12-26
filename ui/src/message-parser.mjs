import { t } from "./i18n.mjs";

const WECHAT_MARKER_RE = /^(来自\s*)?(微信|wechat)$/i;
const WECHAT_PREFIX_RE = /^(微信|wechat)\s*[:：\-—|]\s*(.+)$/i;
const WECHAT_NAME_RE = /微信|wechat|weixin/i;
const QQ_MARKER_RE = /^(来自\s*)?qq$/i;
const QQ_PREFIX_RE = /^qq\s*[:：\-—|]\s*(.+)$/i;
const PHONE_LINK_ATTR_RE = /^(通过\s*手机连接|via\s+phone\s+link)$/i;
const PHONE_LINK_WX_SUB_RE = /yourphonenotifications_com\.tencent\.mm$/i;
const PHONE_LINK_QQ_SUB_RE = /yourphonenotifications_com\.tencent\.mobileqq$/i;
const PHONE_LINK_UMID_RE = /microsoft\.yourphone|phoneexperiencehost/i;
const ANTIGRAVITY_RE = /antigravity/i;
const CHATGPT_RE = /openai\.codex|chatgpt|openai/i;
const QQ_UMID_RE = /^qq$|tencent.*qq|qq\.exe/i;
const WECHAT_EXE_RE = /(?:^|[\\/])(?:weixin|wechat)\.exe$/i;
const QQ_EXE_RE = /(?:^|[\\/])qq\.exe$/i;

const ACCENT_PALETTE = [
  "#38BDF8",
  "#818CF8",
  "#34D399",
  "#F472B6",
  "#FBBF24",
  "#FB7185",
  "#2DD4BF",
  "#A78BFA",
  "#60A5FA",
  "#F97316",
];

export const BUILTIN_NOTIF_PRESETS = Object.freeze([
  Object.freeze({
    id: "wechat",
    labelKey: "presetWechat",
    subKey: "presetWechatSub",
    connectedSubKey: "presetWechatConnected",
    matchType: "preset",
    color: "#07C160",
    enabled: true,
  }),
  Object.freeze({
    id: "qq",
    labelKey: "presetQq",
    subKey: "presetQqSub",
    matchType: "preset",
    color: "#12B7F5",
    enabled: true,
  }),
  Object.freeze({
    id: "chatgpt",
    labelKey: "presetChatgpt",
    subKey: "presetChatgptSub",
    matchType: "preset",
    color: "#10A37F",
    enabled: true,
  }),
  Object.freeze({
    id: "antigravity",
    labelKey: "presetAntigravity",
    subKey: "presetAntigravitySub",
    matchType: "preset",
    color: "#818CF8",
    enabled: true,
  }),
]);

export function pickAccentColor(seed) {
  const str = String(seed || "app");
  let hash = 2166136261;
  for (let i = 0; i < str.length; i++) {
    hash ^= str.charCodeAt(i);
    hash = Math.imul(hash, 16777619);
  }
  return ACCENT_PALETTE[(hash >>> 0) % ACCENT_PALETTE.length];
}

function normalizeLine(value) {
  if (typeof value !== "string") return "";
  return value.replace(/\r\n/g, "\n").trim();
}

function stripPhoneLinkAttribution(lines) {
  const cleaned = [...lines];
  while (cleaned.length > 0 && PHONE_LINK_ATTR_RE.test(cleaned[cleaned.length - 1])) {
    cleaned.pop();
  }
  return cleaned;
}

function splitTitleAndBody(lines, fallbackTitle, locale = "en-US") {
  if (lines.length === 0) {
    return { sender: fallbackTitle, body: t(locale, "fallbackGenericBody") };
  }
  if (lines.length === 1) {
    return { sender: fallbackTitle, body: lines[0] };
  }
  return {
    sender: lines[0],
    body: lines.slice(1).join("\n"),
  };
}

export function parsePhoneLinkWeChat(headerTitle, rawLines, forceMatch = false, locale = "en-US") {
  const lines = Array.isArray(rawLines) ? rawLines.map(normalizeLine).filter(Boolean) : [];
  let isWeChat = forceMatch || WECHAT_NAME_RE.test(headerTitle || "");
  const cleaned = stripPhoneLinkAttribution(lines);

  if (cleaned.length > 0 && WECHAT_MARKER_RE.test(cleaned[cleaned.length - 1])) {
    isWeChat = true;
    cleaned.pop();
  }
  if (cleaned.length > 0 && WECHAT_MARKER_RE.test(cleaned[0])) {
    isWeChat = true;
    cleaned.shift();
  } else if (cleaned.length > 0 && WECHAT_PREFIX_RE.test(cleaned[0])) {
    isWeChat = true;
    cleaned[0] = cleaned[0].replace(WECHAT_PREFIX_RE, "$2").trim();
  }

  if (!isWeChat) return null;

  const wxLabel = t(locale, "presetWechat");
  if (cleaned.length === 0) {
    return { sender: wxLabel, body: t(locale, "fallbackGenericBody") };
  }
  if (cleaned.length === 1) {
    const colonMatch = cleaned[0].match(/^([^:：]{1,32})\s*[:：]\s*(.+)$/);
    if (colonMatch) {
      return { sender: colonMatch[1].trim(), body: colonMatch[2].trim() };
    }
    return { sender: wxLabel, body: cleaned[0] };
  }
  return {
    sender: cleaned[0],
    body: cleaned.slice(1).join("\n"),
  };
}

function parsePhoneLinkQq(rawLines, locale = "en-US") {
  const lines = Array.isArray(rawLines) ? rawLines.map(normalizeLine).filter(Boolean) : [];
  const cleaned = stripPhoneLinkAttribution(lines);
  if (cleaned.length > 0 && QQ_MARKER_RE.test(cleaned[cleaned.length - 1])) {
    cleaned.pop();
  }
  if (cleaned.length > 0 && QQ_MARKER_RE.test(cleaned[0])) {
    cleaned.shift();
  } else if (cleaned.length > 0 && QQ_PREFIX_RE.test(cleaned[0])) {
    cleaned[0] = cleaned[0].replace(QQ_PREFIX_RE, "$1").trim();
  }
  return splitTitleAndBody(cleaned, "QQ", locale);
}

function resolveAppDisplayLabel(app, locale) {
  if (app?.labelKey) return t(locale, app.labelKey);
  return app?.label || app?.id || t(locale, "fallbackAppLabel");
}

function findPrimaryApp(primaryApps, id) {
  if (!Array.isArray(primaryApps)) return null;
  return primaryApps.find((app) => app && app.id === id) || null;
}

export function classifyAndParseNotification(rawNotif, primaryApps = BUILTIN_NOTIF_PRESETS, options = {}) {
  if (!rawNotif || typeof rawNotif !== "object") return null;

  const locale = options.locale || "en-US";
  const allowOtherApps = Boolean(options.allowOtherApps);
  const now = options.now ?? Date.now();
  const timestamp = typeof rawNotif.timestamp === "number" ? rawNotif.timestamp : now;

  const appUmid = String(rawNotif.appUmid || "").trim();
  const appName = String(rawNotif.appName || "").trim();
  const headerTitle = normalizeLine(rawNotif.headerTitle || "");
  const lines = Array.isArray(rawNotif.lines)
    ? rawNotif.lines.map(normalizeLine).filter(Boolean)
    : [];

  const baseFields = {
    id: `notif:${rawNotif.id ?? timestamp}`,
    timestamp,
    rawNotificationId: rawNotif.id ?? null,
    rawAppUmid: appUmid,
    rawLaunchArgs: String(rawNotif.launchArgs || ""),
    rawActivationType: String(rawNotif.activationType || "Foreground"),
  };

  // 1. Phone Link WeChat / QQ channels
  if (PHONE_LINK_UMID_RE.test(appUmid) || /手机连接|phone link/i.test(appName)) {
    if (PHONE_LINK_QQ_SUB_RE.test(appUmid)) {
      const qqApp = findPrimaryApp(primaryApps, "qq");
      if (!qqApp || !qqApp.enabled) return null;
      const { sender, body } = parsePhoneLinkQq(lines, locale);
      return {
        ...baseFields,
        sourceId: "qq",
        iconKey: "qq",
        color: qqApp.color || "#12B7F5",
        appLabel: resolveAppDisplayLabel(qqApp, locale),
        sender,
        body,
        origin: "phonelink",
      };
    }

    const wxParsed = parsePhoneLinkWeChat(
      headerTitle,
      lines,
      PHONE_LINK_WX_SUB_RE.test(appUmid),
      locale,
    );
    if (wxParsed) {
      const wxApp = findPrimaryApp(primaryApps, "wechat");
      if (!wxApp || !wxApp.enabled) return null;
      return {
        ...baseFields,
        sourceId: "wechat",
        iconKey: "wechat",
        color: wxApp.color || "#07C160",
        appLabel: resolveAppDisplayLabel(wxApp, locale),
        sender: wxParsed.sender,
        body: wxParsed.body,
        origin: "phonelink",
      };
    }

    // Non-WeChat/QQ Phone Link notifications can still match dynamic UMID entries below
  }

  // 2. Built-in desktop presets (WeChat, Antigravity, ChatGPT, QQ)
  let presetId = null;
  if (WECHAT_NAME_RE.test(appUmid) || WECHAT_NAME_RE.test(appName)) {
    presetId = "wechat";
  } else if (ANTIGRAVITY_RE.test(appUmid) || ANTIGRAVITY_RE.test(appName)) {
    presetId = "antigravity";
  } else if (CHATGPT_RE.test(appUmid) || CHATGPT_RE.test(appName)) {
    presetId = "chatgpt";
  } else if (QQ_UMID_RE.test(appUmid) || /^qq$/i.test(appName)) {
    presetId = "qq";
  }

  if (presetId) {
    const presetApp = findPrimaryApp(primaryApps, presetId);
    if (presetApp) {
      if (!presetApp.enabled) return null;
      const appLabel = resolveAppDisplayLabel(presetApp, locale);
      const { sender, body } = splitTitleAndBody(lines, appLabel, locale);
      return {
        ...baseFields,
        sourceId: presetApp.id,
        iconKey: presetApp.id,
        color: presetApp.color || pickAccentColor(presetApp.id),
        appLabel,
        sender,
        body,
        origin: "toast",
      };
    }
  }

  // 3. User-added dynamic UMID primary notification apps
  const umidLower = appUmid.toLowerCase();
  const nameLower = appName.toLowerCase();
  if (Array.isArray(primaryApps)) {
    for (const app of primaryApps) {
      if (!app || app.matchType !== "umid") continue;
      const pattern = String(app.umidPattern || "").trim().toLowerCase();
      if (!pattern) continue;
      const matched =
        (umidLower && (umidLower === pattern || umidLower.includes(pattern))) ||
        (nameLower && nameLower === String(app.label || "").trim().toLowerCase());
      if (!matched) continue;
      if (!app.enabled) return null;

      const appLabel = resolveAppDisplayLabel(app, locale);
      const { sender, body } = splitTitleAndBody(lines, appLabel, locale);
      return {
        ...baseFields,
        sourceId: app.id,
        iconKey: "custom",
        color: app.color || pickAccentColor(app.umidPattern || app.label),
        appLabel,
        sender,
        body,
        origin: "toast",
      };
    }
  }

  // 4. Optional catch-all for other apps
  if (!allowOtherApps) return null;
  const fallbackLabel = appName || appUmid.split("!").pop() || t(locale, "fallbackAppLabel");
  const { sender, body } = splitTitleAndBody(lines, fallbackLabel, locale);
  return {
    ...baseFields,
    sourceId: "other",
    iconKey: "other",
    color: pickAccentColor(appUmid || fallbackLabel),
    appLabel: fallbackLabel,
    sender,
    body,
    origin: "toast",
  };
}

function identifyFlashPreset(exePath, title = "") {
  const pathStr = String(exePath || "");
  if (WECHAT_EXE_RE.test(pathStr) || /^(微信|wechat)$/i.test(String(title).trim())) {
    return "wechat";
  }
  if (QQ_EXE_RE.test(pathStr) || /^qq$/i.test(String(title).trim())) {
    return "qq";
  }
  return null;
}

export function createFlashFallbackTracker(options = {}) {
  const dedupBeforeMs = options.dedupBeforeMs ?? 2500;
  const delayAfterMs = options.delayAfterMs ?? 1500;
  const onFallback = options.onFallback;
  const setTimer = options.setTimer ?? setTimeout;
  const clearTimer = options.clearTimer ?? clearTimeout;

  const lastToastAt = new Map();
  const pendingTimers = new Map();
  let phoneLinkActive = false;

  function cancelPending(sourceId) {
    const handle = pendingTimers.get(sourceId);
    if (handle !== undefined) {
      clearTimer(handle);
      pendingTimers.delete(sourceId);
    }
  }

  return {
    setPhoneLinkActive(active) {
      phoneLinkActive = Boolean(active);
      if (phoneLinkActive) {
        cancelPending("wechat");
      }
    },

    recordToast(msg) {
      if (!msg?.sourceId) return;
      const ts = typeof msg.timestamp === "number" ? msg.timestamp : Date.now();
      lastToastAt.set(msg.sourceId, ts);
      cancelPending(msg.sourceId);
    },

    processFlashEvent(evt, now = Date.now(), locale = "en-US") {
      if (!evt || typeof evt !== "object") return;
      const sourceId = identifyFlashPreset(evt.exePath, evt.title);
      if (!sourceId) return;
      if (sourceId === "wechat" && phoneLinkActive) return;

      const recentToast = lastToastAt.get(sourceId);
      if (typeof recentToast === "number" && now - recentToast <= dedupBeforeMs) {
        return;
      }
      if (pendingTimers.has(sourceId)) return;

      const handle = setTimer(() => {
        pendingTimers.delete(sourceId);
        const latestToast = lastToastAt.get(sourceId);
        if (typeof latestToast === "number" && latestToast >= now - dedupBeforeMs) {
          return;
        }
        if (typeof onFallback === "function") {
          const isWx = sourceId === "wechat";
          onFallback({
            id: `flash:${sourceId}:${now}`,
            sourceId,
            iconKey: sourceId,
            color: isWx ? "#07C160" : "#12B7F5",
            appLabel: isWx ? t(locale, "presetWechat") : "QQ",
            sender: isWx ? t(locale, "presetWechat") : "QQ",
            body: isWx ? t(locale, "fallbackWechatBody") : t(locale, "fallbackQqBody"),
            timestamp: now,
            origin: "flash",
            rawAppUmid: "",
            rawLaunchArgs: "",
            rawActivationType: "Foreground",
          });
        }
      }, delayAfterMs);

      pendingTimers.set(sourceId, handle);
    },

    dispose() {
      for (const sourceId of [...pendingTimers.keys()]) {
        cancelPending(sourceId);
      }
    },
  };
}
