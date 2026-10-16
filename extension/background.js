const SERVER = "http://127.0.0.1:5050";
const MAX_PARALLEL = 3;
let running = 0;
const waiting = [];

function pump() {
  while (running < MAX_PARALLEL && waiting.length) {
    const { text, resolve } = waiting.shift();
    running++;
    const url = `${SERVER}/translate?from=ja&domain=web&text=${encodeURIComponent(text)}`;
    fetch(url)
      .then(async r => resolve(r.ok ? { ok: true, text: await r.text() } : { ok: false, error: `Error ${r.status}` }))
      .catch(() => resolve({ ok: false, error: "offline" }))
      .finally(() => { running--; pump(); });
  }
}

function translate(text) {
  return new Promise(resolve => {
    waiting.push({ text, resolve });
    pump();
  });
}

async function serverReady() {
  try {
    const r = await fetch(`${SERVER}/changes?from=ja&since=0`, { signal: AbortSignal.timeout(2000) });
    return r.ok;
  } catch {
    return false;
  }
}

async function inject(tabId) {
  await chrome.scripting.executeScript({ target: { tabId }, files: ["content.js"] });
}

chrome.runtime.onMessage.addListener((msg, _sender, reply) => {
  if (msg.type === "translate") {
    translate(msg.text).then(reply);
    return true;
  }
  if (msg.type === "status") {
    serverReady().then(ok => reply({ ok }));
    return true;
  }
  if (msg.type === "command") {
    inject(msg.tabId)
      .then(() => chrome.tabs.sendMessage(msg.tabId, { type: msg.action }))
      .then(r => reply(r ?? { ok: true }))
      .catch(e => reply({ ok: false, error: String(e) }));
    return true;
  }
  return false;
});

chrome.commands.onCommand.addListener(async command => {
  if (command !== "toggle") return;
  const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
  if (!tab?.id) return;
  await inject(tab.id);
  chrome.tabs.sendMessage(tab.id, { type: "toggle" });
});
