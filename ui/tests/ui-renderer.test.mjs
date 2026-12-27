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

test("idle capsule and drawer header display formatted HH:MM live clock and settings omit TopBar toggles", () => {
  const fixedNow = new Date(2026, 11, 27, 19, 45, 0).getTime();
  const idleHtml = buildIdleMarkup(makeSnapshot({ mode: "idle" }), { now: fixedNow });
  assert.match(idleHtml, /data-clock="time"/);
  assert.match(idleHtml, />19:45</);

  const drawerHtml = buildDrawerMarkup(makeSnapshot({ settingsOpen: false }), { now: fixedNow });
  assert.match(drawerHtml, /data-clock="time"/);
  assert.match(drawerHtml, />19:45</);

  const modulesHtml = buildDrawerMarkup(
    makeSnapshot({ settingsOpen: true, settingsSection: "modules" }),
    { now: fixedNow },
  );
  assert.doesNotMatch(modulesHtml, /data-key="topBar"/);
  assert.doesNotMatch(modulesHtml, /data-key="autoHideTopBar"/);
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

test("drawer markup includes top-right settings gear and inline HSL/Hex controls without native type=color", () => {
  const drawerHtml = buildDrawerMarkup(makeSnapshot({ settingsOpen: false }));
  assert.match(drawerHtml, /data-action="toggle-settings"/);
  assert.match(drawerHtml, /aria-controls="island-panel-apps"/);

  const settingsHtml = buildDrawerMarkup(
    makeSnapshot({ settingsOpen: true, settingsSection: "appearance" }),
  );
  assert.doesNotMatch(settingsHtml, /type="color"/);
  assert.match(settingsHtml, /data-slider="scale"/);
  assert.match(settingsHtml, /data-slider="idleLength"/);
  assert.match(settingsHtml, /data-slider="hue"/);
  assert.match(settingsHtml, /data-input="tint-hex"/);
  assert.match(settingsHtml, /data-action="set-language"/);
});

test("in-place patching preserves live Settings appearance inputs when background runningApps/media events arrive", () => {
  const listeners = new Map();
  let rootInnerHtmlSetCount = 0;
  const mockInput = { value: "100", dataset: { slider: "scale" } };
  const mockReadout = { textContent: "100%" };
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
      if (sel === '[data-slider="scale"]') return mockInput;
      if (sel === '[data-readout="scale"]') return mockReadout;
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
  const s1 = makeSnapshot({ settingsOpen: true, settingsSection: "appearance" });
  renderer.render(s1);
  assert.equal(rootInnerHtmlSetCount, 1);

  // Incoming background running-apps and media updates while Settings -> Appearance is open
  const s2 = makeSnapshot({
    settingsOpen: true,
    settingsSection: "appearance",
    activeMedia: { id: "m1", title: "Track", author: "Artist", playing: true },
    runningApps: {
      curated: [{ exeKey: "steam.exe", label: "Steam", statusText: "Running", dotColor: "#66C0F4" }],
      otherRunning: [],
      allRunning: [],
    },
  });
  renderer.render(s2);
  // Must NOT blow away rootEl.innerHTML while user is dragging sliders or typing hex!
  assert.equal(rootInnerHtmlSetCount, 1);
  assert.equal(styleMap.get("--island-ink-primary"), "#F8FAFC");
});
