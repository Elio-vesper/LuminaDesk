import test from "node:test";
import assert from "node:assert/strict";
import {
  DEFAULT_CONFIG,
  normalizeConfig,
  calcWindowGeometry,
  createIslandStore,
  createWindowSyncScheduler,
} from "../src/state-machine.mjs";

test("normalizeConfig clamps out-of-range dual sliders, invalid hex, and malformed payloads", () => {
  const cfg = normalizeConfig({
    appearance: {
      material: "invalid",
      tintHex: "#zzz",
      opacity: 999,
      scale: 3.5,
      idleLength: 0.1,
    },
    notifications: { primaryApps: "bad", alertDurationMs: 10 },
    runningApps: { pinnedExes: ["Code.EXE", "", "code.exe"], excludedKeys: ["QQ"] },
    ui: { language: "fr-FR", activeTab: "bogus" },
  });

  assert.equal(cfg.appearance.material, "obsidian");
  assert.equal(cfg.appearance.tintHex, "#000000");
  assert.equal(cfg.appearance.opacity, 100);
  assert.equal(cfg.appearance.scale, 1.4);
  assert.equal(cfg.appearance.idleLength, 0.8);
  assert.equal(cfg.notifications.primaryApps.length, DEFAULT_CONFIG.notifications.primaryApps.length);
  assert.equal(cfg.notifications.alertDurationMs, 5000);
  assert.deepEqual(cfg.runningApps.pinnedExes, ["code.exe"]);
  assert.deepEqual(cfg.runningApps.excludedKeys, ["qq"]);
  assert.equal(cfg.ui.language, "auto");
  assert.equal(cfg.ui.activeTab, "apps");
});

test("dual sliders proportionally scale alert banner while idleLength only stretches idle capsule", () => {
  const mon = { left: 0, top: 0, width: 2560, height: 1600 };
  const baseApp = { material: "obsidian", tintHex: "#000000", opacity: 96, scale: 1.0, idleLength: 1.0 };
  const bigApp = { ...baseApp, scale: 1.3 };
  const longApp = { ...baseApp, idleLength: 1.6 };

  const baseIdle = calcWindowGeometry("idle", baseApp, mon, 1.5, true);
  const longIdle = calcWindowGeometry("idle", longApp, mon, 1.5, true);
  const baseAlert = calcWindowGeometry("alert", baseApp, mon, 1.5, true);
  const bigAlert = calcWindowGeometry("alert", bigApp, mon, 1.5, true);
  const longAlert = calcWindowGeometry("alert", longApp, mon, 1.5, true);

  assert.ok(bigAlert.width > baseAlert.width && bigAlert.height > baseAlert.height);
  assert.ok(longIdle.width > baseIdle.width);
  assert.equal(longAlert.width, baseAlert.width);
  assert.equal(longAlert.height, baseAlert.height);
  assert.equal(bigAlert.interactiveFocus, false);
  assert.equal(baseIdle.interactiveFocus, false);
  assert.equal(baseIdle.backdropMode, "transparent");

  const fsAlert = calcWindowGeometry(
    "fullscreen-alert",
    { material: "pearl", tintHex: "#F4F7FC", opacity: 80, scale: 1.2, idleLength: 1.45 },
    mon,
    1.5,
    true,
  );
  assert.equal(fsAlert.visible, true);
  assert.equal(fsAlert.interactiveFocus, false);
  assert.equal(fsAlert.ignoreCursor, true);
  assert.equal(fsAlert.backdropMode, "transparent");
});

test("drawer height clamps to short displays and centers on negative multi-monitor coordinates", () => {
  const shortLeftMon = { left: -1920, top: 0, width: 1920, height: 720 };
  const geo = calcWindowGeometry(
    "drawer",
    { material: "pearl", tintHex: "#F4F7FC", opacity: 80, scale: 1.4, idleLength: 1.0 },
    shortLeftMon,
    1.0,
    true,
  );
  assert.ok(geo.height <= 720 - 64);
  assert.equal(geo.left + Math.round(geo.width / 2), -960);
  assert.equal(geo.interactiveFocus, true);
  assert.equal(geo.backdropMode, "acrylic");
  assert.ok(geo.cornerRadiusPx >= 24);
});

test("open drawer silently queues unread messages without closing settings and caps recentMessages at 5", () => {
  const saved = [];
  const store = createIslandStore({
    initialConfig: DEFAULT_CONFIG,
    osLocale: "zh-CN",
    onConfigSave: (cfg) => saved.push(cfg),
    setTimer: () => 1,
    clearTimer: () => {},
  });

  store.openDrawer();
  store.setSettingsOpen(true);
  store.setSettingsSection("appearance");
  for (let i = 1; i <= 7; i++) {
    store.pushMessage({
      id: `m${i}`,
      sourceId: "wechat",
      appLabel: "微信",
      sender: "User",
      body: `Hi ${i}`,
      timestamp: i * 1000,
    });
  }
  const snap = store.getSnapshot();
  assert.equal(snap.mode, "drawer");
  assert.equal(snap.settingsOpen, true);
  assert.equal(snap.unreadCount, 7);
  assert.equal(snap.recentMessages.length, 5);
  assert.equal(snap.recentMessages[0].id, "m7");
});

test("presentation mode suppresses pop-out alerts while fullscreenPopout pops alerts over games", () => {
  const store = createIslandStore({
    initialConfig: DEFAULT_CONFIG,
    setTimer: () => 1,
    clearTimer: () => {},
  });
  store.setFullscreen(true, false);
  assert.equal(store.getSnapshot().mode, "fullscreen-hidden");

  store.pushMessage({ id: "g1", sourceId: "wechat", appLabel: "WeChat", sender: "A", body: "Hello", timestamp: 1000 });
  assert.equal(store.getSnapshot().mode, "fullscreen-alert");

  store.dismissAlert();
  store.setFullscreen(true, true); // Presentation mode active
  store.pushMessage({ id: "g2", sourceId: "wechat", appLabel: "WeChat", sender: "A", body: "Private", timestamp: 2000 });
  assert.equal(store.getSnapshot().mode, "fullscreen-hidden");
  assert.equal(store.getSnapshot().unreadCount, 1);
});

test("custom primary notification app add/remove, running app pin/unpin, and language switch persist config", () => {
  let latestSaved = null;
  const store = createIslandStore({
    initialConfig: DEFAULT_CONFIG,
    osLocale: "en-US",
    onConfigSave: (cfg) => { latestSaved = cfg; },
    setTimer: () => 1,
    clearTimer: () => {},
  });

  store.addPrimaryNotifApp({ appUmid: "com.squirrel.Discord.Discord", displayName: "Discord" });
  assert.ok(store.getSnapshot().config.notifications.primaryApps.some((a) => a.label === "Discord"));

  store.togglePinRunningApp({ exeKey: "code.exe", ruleKey: "code.exe", isFeatured: false });
  assert.ok(store.getSnapshot().config.runningApps.pinnedExes.includes("code.exe"));

  store.togglePinRunningApp({ exeKey: "qq.exe", ruleKey: "qq", isFeatured: true, isPinnedExplicit: false });
  assert.ok(store.getSnapshot().config.runningApps.excludedKeys.includes("qq"));

  store.setLanguage("zh-CN");
  assert.equal(store.getSnapshot().locale, "zh-CN");
  assert.equal(latestSaved.ui.language, "zh-CN");
});

test("createWindowSyncScheduler coalesces overlapping updates in strict FIFO order", async () => {
  const seen = [];
  let releaseFirst;
  const scheduler = createWindowSyncScheduler(async (item) => {
    seen.push(item);
    if (item === "first") {
      await new Promise((r) => { releaseFirst = r; });
    }
  });
  const p = scheduler.schedule("first");
  scheduler.schedule("dropped");
  scheduler.schedule("latest");
  releaseFirst();
  await p;
  assert.deepEqual(seen, ["first", "latest"]);
});
