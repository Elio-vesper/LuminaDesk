import test from "node:test";
import assert from "node:assert/strict";
import {
  buildIdleMarkup,
  buildAlertMarkup,
  buildDrawerMarkup,
  createIslandRenderer,
} from "../src/ui-renderer.mjs";
import { DEFAULT_CONFIG } from "../src/state-machine.mjs";
import { computeMaterialTokens } from "../src/theme-engine.mjs";

function makeSnapshot(overrides = {}) {
  const config = overrides.config || DEFAULT_CONFIG;
  return {
    mode: "drawer",
    locale: "zh-CN",
    config,
    themeTokens: computeMaterialTokens(config.appearance, true),
    transparencyEnabled: true,
    startupEnabled: false,
    activeMessage: null,
    recentMessages: [],
    unreadCount: 0,
    hasPhoneLinkWeChat: false,
    settingsOpen: false,
    settingsSection: "appearance",
    extraAppsOpen: false,
    runningApps: { curated: [], otherRunning: [], allRunning: [] },
    discoveredNotifApps: [],
    activeMedia: null,
    ...overrides,
  };
}

test("idle markup shows playing track title when idleLength >= 1.32 and applies scale CSS variable", () => {
  const snap = makeSnapshot({
    mode: "idle",
    locale: "en-US",
    config: {
      ...DEFAULT_CONFIG,
      appearance: { ...DEFAULT_CONFIG.appearance, idleLength: 1.5, scale: 1.2 },
    },
    activeMedia: { id: "m1", title: "Sunny Day", author: "Artist", playing: true },
  });
  const html = buildIdleMarkup(snap);
  assert.match(html, /Sunny Day/);
  assert.match(html, /--island-scale:\s*1\.2/);
  assert.match(html, /--island-idle-length:\s*1\.5/);
});

test("idle capsule renders interactive Wi-Fi and Bluetooth toggle buttons alongside clock and center dot", () => {
  const fixedNow = new Date(2026, 11, 27, 20, 8, 0).getTime();
  const idleHtml = buildIdleMarkup(
    makeSnapshot({
      mode: "idle",
      connectivity: { wifiOn: true, bluetoothOn: false },
    }),
    { now: fixedNow },
  );
  assert.match(idleHtml, /data-clock="time"/);
  assert.match(idleHtml, />20:08</);
  assert.match(idleHtml, /island-lens-dot/);
  assert.match(idleHtml, /data-action="toggle-wifi"/);
  assert.match(idleHtml, /data-action="toggle-bluetooth"/);
  assert.match(idleHtml, /data-indicator="wifi"[^>]*data-on="true"/);
  assert.match(idleHtml, /data-indicator="bluetooth"[^>]*data-on="false"/);
  assert.ok(idleHtml.indexOf('data-clock="time"') < idleHtml.indexOf("island-lens-dot"));
  assert.ok(idleHtml.indexOf("island-lens-dot") < idleHtml.indexOf('data-indicator="wifi"'));
});

test("drawer header displays live clock, interactive Wi-Fi/BT strip, and standalone Settings app trigger", () => {
  const fixedNow = new Date(2026, 11, 27, 20, 8, 0).getTime();
  const drawerHtml = buildDrawerMarkup(makeSnapshot({ settingsOpen: false }), { now: fixedNow });
  assert.match(drawerHtml, /data-clock="time"/);
  assert.match(drawerHtml, />20:08</);
  assert.match(drawerHtml, /data-action="open-settings-app"/);
  assert.match(drawerHtml, /id="island-conn-slot"/);
  assert.match(drawerHtml, /data-action="toggle-wifi"/);
  assert.match(drawerHtml, /data-action="toggle-bluetooth"/);
  assert.match(drawerHtml, /aria-controls="island-panel-apps"/);
  assert.doesNotMatch(drawerHtml, /data-settings-view=/);
});

test("alert markup scales proportionally with --island-scale and escapes untrusted HTML", () => {
  const html = buildAlertMarkup(
    {
      id: "1",
      sourceId: "wechat",
      iconKey: "wechat",
      appLabel: "WeChat",
      sender: "<b>Alice</b>",
      body: "Line 1\nLine 2",
      timestamp: 1000,
      color: "#07C160",
    },
    { scale: 1.3, locale: "en-US", now: 2000 },
  );
  assert.match(html, /--island-scale:\s*1\.3/);
  assert.match(html, /&lt;b&gt;Alice&lt;\/b&gt;/);
  assert.match(html, /Just now/);
});

test("in-place patching preserves live drawer DOM when background runningApps/media events arrive", () => {
  const listeners = new Map();
  let rootInnerHtmlSetCount = 0;
  const appsListEl = { innerHTML: "" };
  const extraSlotEl = { innerHTML: "" };
  const mediaSlotEl = { innerHTML: "" };
  const styleMap = new Map();

  const stageEl = {
    dataset: {},
    style: { setProperty: (k, v) => styleMap.set(k, v) },
  };
  const rootEl = {
    _html: "",
    get innerHTML() {
      return this._html;
    },
    set innerHTML(v) {
      rootInnerHtmlSetCount += 1;
      this._html = v;
    },
    addEventListener(type, fn) {
      listeners.set(type, fn);
    },
    querySelector(sel) {
      if (sel === "#island-apps-list") return appsListEl;
      if (sel === "#island-extra-apps-slot") return extraSlotEl;
      if (sel === "#island-media-slot") return mediaSlotEl;
      return null;
    },
    querySelectorAll() {
      return [];
    },
    contains() {
      return false;
    },
  };
  const liveEl = { textContent: "" };

  const renderer = createIslandRenderer(stageEl, rootEl, liveEl, {});
  const s1 = makeSnapshot({ mode: "drawer", settingsOpen: false });
  renderer.render(s1);
  assert.equal(rootInnerHtmlSetCount, 1);

  const s2 = makeSnapshot({
    mode: "drawer",
    settingsOpen: false,
    activeMedia: { id: "m1", title: "Track", author: "Artist", playing: true },
    runningApps: {
      curated: [{ exeKey: "steam.exe", label: "Steam", statusText: "Running", dotColor: "#66C0F4" }],
      otherRunning: [],
      allRunning: [],
    },
  });
  renderer.render(s2);
  assert.equal(rootInnerHtmlSetCount, 1);
  assert.match(appsListEl.innerHTML, /Steam/);
  assert.equal(styleMap.get("--island-ink-primary"), "#F8FAFC");
});
