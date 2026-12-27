import test from "node:test";
import assert from "node:assert/strict";
import {
  normalizeExeKey,
  buildRunningAppsView,
  selectActiveMedia,
} from "../src/running-apps.mjs";

test("normalizeExeKey extracts lowercase filename from Windows paths", () => {
  assert.equal(normalizeExeKey("C:\\Program Files\\WeChat\\Weixin.exe"), "weixin.exe");
  assert.equal(normalizeExeKey("D:/Games/Steam/steam.exe"), "steam.exe");
  assert.equal(normalizeExeKey(""), "");
});

test("merges pinned custom exe, respects excludedKeys and category toggles, and detects Steam games", () => {
  const windows = [
    { windowId: 10, exePath: "C:\\Program Files\\Microsoft VS Code\\Code.exe", appName: "VS Code", title: "index.mjs", isMinimized: false },
    { windowId: 11, exePath: "D:\\SteamLibrary\\steamapps\\common\\Hades\\Hades.exe", appName: "Hades", title: "Hades", isMinimized: false },
  ];
  const trayProcesses = [
    { exePath: "C:\\Apps\\Weixin\\Weixin.exe", displayName: "WeChat", processId: 200 },
    { exePath: "C:\\Apps\\QQ\\QQ.exe", displayName: "QQ", processId: 201 },
    { exePath: "C:\\Apps\\Netease\\cloudmusic.exe", displayName: "NetEase", processId: 202 },
  ];
  const view = buildRunningAppsView(
    windows,
    trayProcesses,
    {
      pinnedExes: ["code.exe"],
      excludedKeys: ["qq"],
      categories: { chat: true, media: false, game: true },
    },
    "en-US",
  );

  const curatedKeys = view.curated.map((x) => x.exeKey);
  assert.ok(curatedKeys.includes("code.exe"));
  assert.ok(curatedKeys.includes("weixin.exe"));
  assert.ok(curatedKeys.includes("hades.exe"));
  assert.ok(!curatedKeys.includes("qq.exe"));
  assert.ok(!curatedKeys.includes("cloudmusic.exe"));
  assert.ok(view.otherRunning.some((x) => x.exeKey === "qq.exe"));
  assert.ok(view.otherRunning.some((x) => x.exeKey === "cloudmusic.exe"));
  assert.equal(view.allRunning.length, 5);
});

test("deduplicates multiple helper executables belonging to the same preset rule (e.g. OpenAI.Codex)", () => {
  const windows = [
    { windowId: 1, exePath: "C:\\Program Files\\WindowsApps\\OpenAI.Codex_1.0\\ChatGPT.exe", appName: "ChatGPT", title: "ChatGPT" },
  ];
  const trayProcesses = [
    { exePath: "C:\\Program Files\\WindowsApps\\OpenAI.Codex_1.0\\CodexChromeNativeHost.exe", displayName: "ChatGPT" },
    { exePath: "C:\\Program Files\\WindowsApps\\OpenAI.Codex_1.0\\CodexCore.exe", displayName: "ChatGPT" },
  ];
  const view = buildRunningAppsView(windows, trayProcesses, { categories: { chat: true, media: true, game: true } }, "en-US");
  assert.equal(view.curated.filter((x) => x.ruleKey === "chatgpt").length, 1);
});

test("selectActiveMedia prefers default playing session and maps controls cleanly", () => {
  const media = selectActiveMedia([
    { id: "a", title: "Paused Track", author: "X", ownerName: "Edge", playing: false, default: false },
    {
      id: "b",
      title: "Sunny Day",
      author: "Artist",
      ownerName: "NetEase",
      playing: true,
      default: true,
      controls: { previous: true, next: false, togglePlayPause: true },
    },
  ]);
  assert.equal(media.id, "b");
  assert.equal(media.playing, true);
  assert.equal(media.controls.next, false);
  assert.equal(selectActiveMedia([]), null);
});
