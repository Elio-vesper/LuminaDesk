import test from "node:test";
import assert from "node:assert/strict";
import { bootDock, createDockLaunchController } from "../src/dock-main.mjs";

test("Dock coalesces repeated clicks on the same target; another target still starts", async () => {
  const sent = [], releases = [], timers = [];
  const dock = createDockLaunchController((cmd, data) => {
    sent.push([cmd, data]); return new Promise(resolve => releases.push(resolve));
  }, () => {}, fn => timers.push(fn));
  const a = dock.launch("A.exe", 12);
  await dock.launch("a.EXE", 12);
  const b = dock.launch("B.exe", null);
  assert.equal(sent.length, 2);
  assert.equal(sent[0][0], "app.activate");
  assert.equal(sent[0][1].windowId, 12);
  assert.equal(dock.state("a.exe", 12), "pending");
  releases[0](true); releases[1](false); await Promise.all([a, b]);
  assert.equal(dock.state("a.exe", 12), "sent");
  assert.equal(dock.state("b.exe", null), "unconfirmed");
  await dock.launch("a.exe", 12);
  assert.equal(sent.length, 2);
  timers.forEach(fn => fn());
  assert.equal(dock.state("A.exe", 12), "");
});

test("Dock reports unconfirmed responses and never retries automatically", async () => {
  for (const send of [async () => null, async () => { throw Error("timeout"); }]) {
    let calls = 0; const timers = [];
    const dock = createDockLaunchController((...args) => { calls++; return send(...args); }, () => {}, fn => timers.push(fn));
    await dock.launch("slow.lnk", null);
    assert.equal(dock.state("slow.lnk", null), "timeout");
    assert.equal(calls, 1);
    timers.forEach(fn => fn());
    assert.equal(calls, 1);
  }
});

test("actual Dock entry point forwards icon clicks once and renders host acknowledgment", async () => {
  const keys = ["window", "document", "navigator"];
  const original = keys.map(k => Object.getOwnPropertyDescriptor(globalThis, k));
  const listeners = new Map(), messages = [];
  const root = { innerHTML: "", addEventListener(name, fn) { listeners.set(name, fn); } };
  let onMessage;
  const bridge = {
    addEventListener(_name, fn) { onMessage = fn; },
    postMessage(message) {
      messages.push(message);
      if (message.cmd === "dock.init") queueMicrotask(() => onMessage({ data: {
        type: "response", id: message.id,
        result: { osLocale: "en-US", items: [{ targetPath: "A.exe", name: "Test", pinned: true }] },
      } }));
    },
  };
  const world = [
    { chrome: { webview: bridge }, addEventListener() {} },
    { getElementById() { return root; }, documentElement: { style: { setProperty() {} } } },
    { language: "en-US" },
  ];
  try {
    keys.forEach((k, i) => Object.defineProperty(globalThis, k, { configurable: true, value: world[i] }));
    await bootDock();
    const icon = { dataset: { act: "launch", path: "A.exe", win: "" } };
    const event = { target: { closest: () => icon } };
    listeners.get("click")(event);
    listeners.get("click")(event);
    const requests = messages.filter(m => m.cmd === "app.activate");
    assert.equal(requests.length, 1);
    assert.match(root.innerHTML, /data-launch-status="pending"/);
    assert.match(root.innerHTML, /class="dock-tooltip">Test<\/span>/);
    assert.match(root.innerHTML, /aria-label="Test"/);
    onMessage({ data: { type: "response", id: requests[0].id, result: true } });
    await new Promise(resolve => setImmediate(resolve));
    assert.match(root.innerHTML, /data-launch-status="sent"/);
    assert.match(root.innerHTML, /class="dock-tooltip">Test<\/span>/);
    assert.match(root.innerHTML, /aria-label="Test"/);
    assert.doesNotMatch(root.innerHTML, /class="dock-tooltip"[^>]*>Request sent/);
    // Let the actual entry point's brief feedback timer elapse before removing the DOM.
    await new Promise(resolve => setTimeout(resolve, 950));
    assert.doesNotMatch(root.innerHTML, /data-launch-status="sent"/);
  } finally {
    keys.forEach((k, i) => {
      if (original[i]) Object.defineProperty(globalThis, k, original[i]);
      else delete globalThis[k];
    });
  }
});
