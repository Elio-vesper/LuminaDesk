import test from "node:test";
import assert from "node:assert/strict";
import {
  BUILTIN_NOTIF_PRESETS,
  classifyAndParseNotification,
  createFlashFallbackTracker,
  pickAccentColor,
} from "../src/message-parser.mjs";

test("parses Phone Link WeChat toast and strips trailing Phone Link attribution", () => {
  const msg = classifyAndParseNotification(
    {
      id: 101,
      appUmid: "Microsoft.YourPhone_8wekyb3d8bbwe!YourPhoneNotifications_com.tencent.mm",
      appName: "Phone Link",
      headerTitle: "WeChat",
      lines: ["Design Group", "Alice: Slide 4 updated", "通过 手机连接"],
      timestamp: 1000,
    },
    BUILTIN_NOTIF_PRESETS,
    { locale: "zh-CN" },
  );
  assert.equal(msg.sourceId, "wechat");
  assert.equal(msg.appLabel, "微信");
  assert.equal(msg.sender, "Design Group");
  assert.equal(msg.body, "Alice: Slide 4 updated");
  assert.equal(msg.origin, "phonelink");
});

test("parses Phone Link QQ sub-channel toast and strips English Phone Link attribution", () => {
  const msg = classifyAndParseNotification(
    {
      id: 102,
      appUmid: "Microsoft.YourPhone_8wekyb3d8bbwe!YourPhoneNotifications_com.tencent.mobileqq",
      appName: "Phone Link",
      lines: ["QQ", "Lin", "Ready at 8pm?", "via Phone Link"],
      timestamp: 1500,
    },
    BUILTIN_NOTIF_PRESETS,
    { locale: "en-US" },
  );
  assert.equal(msg.sourceId, "qq");
  assert.equal(msg.sender, "Lin");
  assert.equal(msg.body, "Ready at 8pm?");
  assert.equal(msg.origin, "phonelink");
});

test("matches built-in ChatGPT and Antigravity presets and ignores disabled presets", () => {
  const antigravity = classifyAndParseNotification(
    {
      id: 103,
      appUmid: "electron.app.Antigravity",
      appName: "Antigravity",
      lines: ["Antigravity", "Build completed"],
      timestamp: 2000,
    },
    BUILTIN_NOTIF_PRESETS,
    { locale: "en-US" },
  );
  assert.equal(antigravity.sourceId, "antigravity");
  assert.equal(antigravity.body, "Build completed");

  const disabled = BUILTIN_NOTIF_PRESETS.map((p) =>
    p.id === "chatgpt" ? { ...p, enabled: false } : p,
  );
  const gpt = classifyAndParseNotification(
    {
      id: 104,
      appUmid: "OpenAI.Codex_2p2nqsd0c76g0!App",
      appName: "ChatGPT",
      lines: ["ChatGPT", "Draft ready"],
      timestamp: 2100,
    },
    disabled,
    { locale: "en-US", allowOtherApps: false },
  );
  assert.equal(gpt, null);
});

test("matches user-added dynamic UMID notification app and falls back to other only when allowed", () => {
  const customApps = [
    ...BUILTIN_NOTIF_PRESETS,
    {
      id: "umid:com.squirrel.discord.discord",
      label: "Discord",
      matchType: "umid",
      umidPattern: "com.squirrel.Discord.Discord",
      color: "#5865F2",
      enabled: true,
    },
  ];
  const discord = classifyAndParseNotification(
    {
      id: 105,
      appUmid: "com.squirrel.Discord.Discord",
      appName: "Discord",
      lines: ["#general", "Deploy succeeded"],
      timestamp: 2500,
    },
    customApps,
    { locale: "en-US", allowOtherApps: false },
  );
  assert.equal(discord.sourceId, "umid:com.squirrel.discord.discord");
  assert.equal(discord.appLabel, "Discord");
  assert.equal(discord.color, "#5865F2");

  const unknownBlocked = classifyAndParseNotification(
    { id: 106, appUmid: "Random.App", appName: "Random", lines: ["Ping"], timestamp: 2600 },
    customApps,
    { locale: "en-US", allowOtherApps: false },
  );
  assert.equal(unknownBlocked, null);

  const unknownAllowed = classifyAndParseNotification(
    { id: 107, appUmid: "Random.App", appName: "Random", lines: ["Ping"], timestamp: 2600 },
    customApps,
    { locale: "en-US", allowOtherApps: true },
  );
  assert.equal(unknownAllowed.sourceId, "other");
  assert.equal(unknownAllowed.appLabel, "Random");
  assert.match(pickAccentColor("Random.App"), /^#[0-9A-F]{6}$/);
});

test("flash fallback suppresses WeChat while Phone Link is active and deduplicates against recent toast", () => {
  const received = [];
  const timers = [];
  const tracker = createFlashFallbackTracker({
    delayAfterMs: 1500,
    dedupBeforeMs: 2500,
    onFallback: (m) => received.push(m),
    setTimer: (fn) => {
      timers.push(fn);
      return timers.length;
    },
    clearTimer: () => {},
  });

  tracker.setPhoneLinkActive(true);
  tracker.processFlashEvent({ exePath: "C:\\Apps\\Weixin\\Weixin.exe", title: "WeChat" }, 1000, "en-US");
  assert.equal(timers.length, 0);

  tracker.setPhoneLinkActive(false);
  tracker.processFlashEvent({ exePath: "C:\\Apps\\Weixin\\Weixin.exe", title: "WeChat" }, 2000, "en-US");
  assert.equal(timers.length, 1);
  timers[0]();
  assert.equal(received.length, 1);
  assert.equal(received[0].sourceId, "wechat");
  assert.equal(received[0].origin, "flash");

  tracker.recordToast({ sourceId: "qq", timestamp: 5000 });
  tracker.processFlashEvent({ exePath: "C:\\Apps\\QQ\\QQ.exe", title: "QQ" }, 6000, "en-US");
  assert.equal(timers.length, 1);
});
