import { t } from "./i18n.mjs";
import { pickAccentColor } from "./message-parser.mjs";

export const CURATED_APP_RULES = Object.freeze([
  // Category: chat
  { key: "wechat", labelZh: "微信", labelEn: "WeChat", iconKey: "wechat", category: "chat", priority: 10, dotColor: "#07C160", exeRe: /(?:^|[\\/])(?:weixin|wechat)\.exe$/i },
  { key: "qq", labelZh: "QQ", labelEn: "QQ", iconKey: "qq", category: "chat", priority: 20, dotColor: "#12B7F5", exeRe: /(?:^|[\\/])(?:qq|qqex)\.exe$/i },
  { key: "chatgpt", labelZh: "ChatGPT", labelEn: "ChatGPT", iconKey: "chatgpt", category: "chat", priority: 30, dotColor: "#10A37F", exeRe: /(?:^|[\\/])chatgpt\.exe$|openai\.codex/i },
  { key: "antigravity", labelZh: "Antigravity", labelEn: "Antigravity", iconKey: "antigravity", category: "chat", priority: 40, dotColor: "#818CF8", exeRe: /(?:^|[\\/])antigravity\.exe$/i },
  { key: "discord", labelZh: "Discord", labelEn: "Discord", iconKey: "chat", category: "chat", priority: 50, dotColor: "#5865F2", exeRe: /(?:^|[\\/])discord\.exe$/i },
  { key: "telegram", labelZh: "Telegram", labelEn: "Telegram", iconKey: "chat", category: "chat", priority: 55, dotColor: "#26A5E4", exeRe: /(?:^|[\\/])telegram\.exe$/i },
  { key: "slack", labelZh: "Slack", labelEn: "Slack", iconKey: "chat", category: "chat", priority: 60, dotColor: "#E01E5A", exeRe: /(?:^|[\\/])slack\.exe$/i },
  { key: "feishu", labelZh: "飞书", labelEn: "Lark / Feishu", iconKey: "chat", category: "chat", priority: 65, dotColor: "#00D6B9", exeRe: /(?:^|[\\/])(?:feishu|lark)\.exe$/i },
  { key: "dingtalk", labelZh: "钉钉", labelEn: "DingTalk", iconKey: "chat", category: "chat", priority: 70, dotColor: "#0089FF", exeRe: /(?:^|[\\/])dingtalk\.exe$/i },

  // Category: media
  { key: "netease", labelZh: "网易云音乐", labelEn: "NetEase Music", iconKey: "netease", category: "media", priority: 110, dotColor: "#E60026", exeRe: /(?:^|[\\/])cloudmusic\.exe$/i },
  { key: "bilibili", labelZh: "哔哩哔哩", labelEn: "Bilibili", iconKey: "bilibili", category: "media", priority: 120, dotColor: "#FB7299", exeRe: /(?:^|[\\/])(?:哔哩哔哩|bilibili|app_bilibili)[^\\/]*\.exe$/i },
  { key: "qqmusic", labelZh: "QQ音乐", labelEn: "QQ Music", iconKey: "media", category: "media", priority: 130, dotColor: "#31C27C", exeRe: /(?:^|[\\/])qqmusic\.exe$/i },
  { key: "spotify", labelZh: "Spotify", labelEn: "Spotify", iconKey: "media", category: "media", priority: 140, dotColor: "#1DB954", exeRe: /(?:^|[\\/])spotify\.exe$/i },
  { key: "applemusic", labelZh: "Apple Music", labelEn: "Apple Music", iconKey: "media", category: "media", priority: 145, dotColor: "#FA243C", exeRe: /(?:^|[\\/])applemusic\.exe$/i },
  { key: "potplayer", labelZh: "PotPlayer", labelEn: "PotPlayer", iconKey: "media", category: "media", priority: 150, dotColor: "#F59E0B", exeRe: /(?:^|[\\/])potplayer[^\\/]*\.exe$/i },
  { key: "vlc", labelZh: "VLC", labelEn: "VLC", iconKey: "media", category: "media", priority: 160, dotColor: "#F97316", exeRe: /(?:^|[\\/])vlc\.exe$/i },
  { key: "obs", labelZh: "OBS Studio", labelEn: "OBS Studio", iconKey: "media", category: "media", priority: 170, dotColor: "#94A3B8", exeRe: /(?:^|[\\/])obs64\.exe$/i },

  // Category: game
  { key: "steam", labelZh: "Steam", labelEn: "Steam", iconKey: "steam", category: "game", priority: 210, dotColor: "#66C0F4", exeRe: /(?:^|[\\/])steam\.exe$/i },
  { key: "battlenet", labelZh: "暴雪战网", labelEn: "Battle.net", iconKey: "game", category: "game", priority: 220, dotColor: "#00AEFF", exeRe: /(?:^|[\\/])battle\.net[^\\/]*\.exe$/i },
  { key: "epic", labelZh: "Epic Games", labelEn: "Epic Games", iconKey: "game", category: "game", priority: 230, dotColor: "#E2E8F0", exeRe: /(?:^|[\\/])epicgameslauncher\.exe$/i },
  { key: "wegame", labelZh: "WeGame", labelEn: "WeGame", iconKey: "game", category: "game", priority: 240, dotColor: "#FBBF24", exeRe: /(?:^|[\\/])(?:wegame|tgp_daemon)\.exe$/i },
  { key: "5e", labelZh: "5E对战平台", labelEn: "5E Arena", iconKey: "game", category: "game", priority: 250, dotColor: "#F59E0B", exeRe: /(?:^|[\\/])5eclient\.exe$/i },
  { key: "perfectworld", labelZh: "完美世界竞技平台", labelEn: "Perfect World Arena", iconKey: "game", category: "game", priority: 260, dotColor: "#38BDF8", exeRe: /(?:^|[\\/])(?:完美世界竞技平台|pwa[^\\/]*)\.exe$/i },
  { key: "leigod", labelZh: "雷神加速器", labelEn: "Leigod Booster", iconKey: "game", category: "game", priority: 270, dotColor: "#FACC15", exeRe: /(?:^|[\\/])leigod[^\\/]*\.exe$/i },
]);

const STEAMAPPS_GAME_RE = /[\\/]steamapps[\\/]common[\\/]([^\\/]+)[\\/]/i;

export function normalizeExeKey(exePath) {
  const raw = String(exePath || "").trim();
  if (!raw) return "";
  const parts = raw.split(/[\\/]/);
  return parts[parts.length - 1].toLowerCase();
}

function stripExeExt(exeKey) {
  return String(exeKey || "").replace(/\.exe$/i, "");
}

function matchPresetRule(exePath, appName, title, locale) {
  const pathStr = String(exePath || "");
  for (const rule of CURATED_APP_RULES) {
    if (rule.exeRe.test(pathStr)) {
      return {
        ruleKey: rule.key,
        label: locale === "zh-CN" ? rule.labelZh : rule.labelEn,
        iconKey: rule.iconKey,
        category: rule.category,
        priority: rule.priority,
        dotColor: rule.dotColor,
      };
    }
  }

  const steamMatch = pathStr.match(STEAMAPPS_GAME_RE);
  if (steamMatch) {
    const folder = steamMatch[1].trim();
    const display = String(appName || title || folder).trim() || folder;
    return {
      ruleKey: `steamgame:${folder.toLowerCase()}`,
      label: display,
      iconKey: "game",
      category: "game",
      priority: 300,
      dotColor: "#66C0F4",
    };
  }
  return null;
}

export function selectActiveMedia(players) {
  if (!Array.isArray(players) || players.length === 0) return null;
  const valid = players.filter((p) => p && typeof p.title === "string" && p.title.trim().length > 0);
  if (valid.length === 0) return null;

  const chosen =
    valid.find((p) => p.playing && p.default) ||
    valid.find((p) => p.playing) ||
    valid.find((p) => p.default) ||
    valid[0];

  const ctrl = chosen.controls || chosen.availableControls || {};
  return {
    id: String(chosen.id || chosen.umid || ""),
    title: chosen.title.trim(),
    author: String(chosen.author || "").trim(),
    ownerName: String(chosen.ownerName || chosen.owner?.name || "").trim(),
    playing: Boolean(chosen.playing),
    controls: {
      previous: Boolean(ctrl.previous ?? true),
      next: Boolean(ctrl.next ?? true),
      togglePlayPause: Boolean(ctrl.togglePlayPause ?? ctrl.play ?? ctrl.pause ?? true),
    },
  };
}

export function buildRunningAppsView(
  windows = [],
  trayProcesses = [],
  runningConfig = {},
  locale = "en-US",
) {
  const pinnedSet = new Set(
    Array.isArray(runningConfig?.pinnedExes)
      ? runningConfig.pinnedExes.map((k) => String(k || "").trim().toLowerCase()).filter(Boolean)
      : [],
  );
  const excludedSet = new Set(
    Array.isArray(runningConfig?.excludedKeys)
      ? runningConfig.excludedKeys.map((k) => String(k || "").trim().toLowerCase()).filter(Boolean)
      : [],
  );
  const categories = {
    chat: runningConfig?.categories?.chat !== false,
    media: runningConfig?.categories?.media !== false,
    game: runningConfig?.categories?.game !== false,
  };

  const merged = new Map();

  function upsertEntry({ windowId = null, exePath = "", displayName = "", title = "", hasWindow = false }) {
    const exeKey = normalizeExeKey(exePath);
    if (!exeKey) return;

    const rule = matchPresetRule(exePath, displayName, title, locale);
    const mergeKey = rule ? `rule:${rule.ruleKey}` : exeKey;
    const existing = merged.get(mergeKey);
    const fallbackName = String(displayName || title || stripExeExt(exeKey)).trim();

    if (!existing) {
      const ruleKey = rule?.ruleKey || exeKey;
      const isExcluded = excludedSet.has(ruleKey) || excludedSet.has(exeKey);
      const isPinnedExplicit = pinnedSet.has(exeKey) || pinnedSet.has(ruleKey);
      const isCategoryFeatured = Boolean(rule && categories[rule.category] && !isExcluded);
      const isFeatured = isPinnedExplicit || isCategoryFeatured;

      let statusText;
      if (rule?.category === "game") {
        statusText = hasWindow ? t(locale, "statusGame") : t(locale, "statusLauncher");
      } else {
        statusText = hasWindow ? t(locale, "statusRunning") : t(locale, "statusBackground");
      }

      merged.set(mergeKey, {
        exeKey,
        ruleKey,
        exePath,
        windowId,
        label: rule ? rule.label : fallbackName,
        iconKey: rule ? rule.iconKey : "custom",
        category: rule ? rule.category : "other",
        dotColor: rule ? rule.dotColor : pickAccentColor(exeKey),
        statusText,
        isFeatured,
        isPinnedExplicit,
        priority: isPinnedExplicit ? 5 : rule ? rule.priority : 500,
      });
    } else {
      if (!existing.windowId && windowId) {
        existing.windowId = windowId;
        existing.statusText =
          existing.category === "game" ? t(locale, "statusGame") : t(locale, "statusRunning");
      }
      if (!existing.exePath && exePath) {
        existing.exePath = exePath;
      }
    }
  }

  if (Array.isArray(windows)) {
    for (const win of windows) {
      if (!win) continue;
      upsertEntry({
        windowId: win.windowId ?? win.id ?? null,
        exePath: win.exePath || win.process?.path || "",
        displayName: win.appName || "",
        title: win.title || "",
        hasWindow: true,
      });
    }
  }

  if (Array.isArray(trayProcesses)) {
    for (const proc of trayProcesses) {
      if (!proc) continue;
      upsertEntry({
        windowId: null,
        exePath: proc.exePath || "",
        displayName: proc.displayName || "",
        title: proc.displayName || "",
        hasWindow: false,
      });
    }
  }

  const allRunning = [...merged.values()]
    .sort((a, b) => a.priority - b.priority || a.label.localeCompare(b.label))
    .map(({ priority: _p, ...rest }) => rest);

  const curated = allRunning.filter((item) => item.isFeatured);
  const otherRunning = allRunning.filter((item) => !item.isFeatured);

  return { curated, otherRunning, allRunning };
}
