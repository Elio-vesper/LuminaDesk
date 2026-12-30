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
  let html = "", renders = 0;
  const icon = {
    dataset: { act: "launch", path: "A.exe", win: "" },
    attrs: {}, setAttribute(name, value) { this.attrs[name] = value; },
  };
  const otherIcons = ["B.exe", "C.exe"].map(path => ({
    dataset: { act: "launch", path, win: "123" },
    attrs: {}, setAttribute(name, value) { this.attrs[name] = value; },
  }));
  const item = { targetPath: "A.exe", name: "Test", pinned: true };
  const items = [item, ...otherIcons.map(icon => ({ targetPath: icon.dataset.path, name: icon.dataset.path, pinned: true, windowId: 123 }))];
  const root = {
    get innerHTML() { return html; },
    set innerHTML(value) { html = value; renders++; },
    querySelectorAll() { return [icon, ...otherIcons]; },
    addEventListener(name, fn) { listeners.set(name, fn); },
  };
  let onMessage;
  const bridge = {
    addEventListener(_name, fn) { onMessage = fn; },
    postMessage(message) {
      messages.push(message);
      if (message.cmd === "dock.init") queueMicrotask(() => onMessage({ data: {
        type: "response", id: message.id,
        result: { osLocale: "en-US", items },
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
    const initialRenders = renders;
    for (let i = 0; i < 50; i++) {
      for (const target of [icon, ...otherIcons]) {
        listeners.get("click")({ target: { closest: () => target } });
      }
    }
    const requests = messages.filter(m => m.cmd === "app.activate");
    assert.equal(requests.length, 3, "three apps are independent, repeated activations coalesced");
    assert.equal(icon.dataset.launchStatus, "pending");
    assert.equal(icon.attrs["aria-busy"], "true");
    assert.equal(renders, initialRenders, "clicks must not replace the Dock DOM");
    assert.match(root.innerHTML, /class="dock-tooltip">Test<\/span>/);
    assert.match(root.innerHTML, /aria-label="Test"/);
    for (const request of requests) onMessage({ data: { type: "response", id: request.id, result: true } });
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(icon.dataset.launchStatus, "sent");
    assert.equal(icon.attrs["aria-busy"], "false");
    assert.equal(renders, initialRenders, "acknowledgment must not replace DOM");
    for (const event of [
      { event: "dock.closeStart" },
      { event: "dock.closePopover" },
      { event: "dock.itemsChanged", payload: items.map(item => ({ ...item })) },
      { event: "config.changed", payload: { modules: {}, unused: true } },
    ]) onMessage({ data: { type: "event", ...event } });
    assert.equal(renders, initialRenders, "unchanged host events must not replace DOM");
    assert.match(root.innerHTML, /class="dock-tooltip">Test<\/span>/);
    assert.match(root.innerHTML, /aria-label="Test"/);
    assert.doesNotMatch(root.innerHTML, /class="dock-tooltip"[^>]*>Request sent/);
    // Let the actual entry point's brief feedback timer elapse before removing the DOM.
    await new Promise(resolve => setTimeout(resolve, 950));
    assert.equal(icon.dataset.launchStatus, "");
    assert.equal(renders, initialRenders, "cooldown expiration must not replace DOM");
    onMessage({ data: { type: "event", event: "dock.itemsChanged", payload: [{ ...item, name: "Updated" }, ...items.slice(1)] } });
    assert.equal(renders, initialRenders + 1, "real item change still updates DOM");
    assert.match(root.innerHTML, /class="dock-tooltip">Updated<\/span>/);
  } finally {
    keys.forEach((k, i) => {
      if (original[i]) Object.defineProperty(globalThis, k, original[i]);
      else delete globalThis[k];
    });
  }
});

test("existing-window acknowledgment has a short cooldown but cold launch keeps its guard", async () => {
  const waits = [];
  const dock = createDockLaunchController(async () => true, () => {}, (_fn, ms) => waits.push(ms));
  await dock.launch("existing.exe", 123);
  await dock.launch("cold.exe", null);
  assert.deepEqual(waits, [250, 850]);
});
