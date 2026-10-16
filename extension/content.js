(() => {
  if (window.__baTraduction) return;

  const JAPANESE = /[぀-ヿ一-鿿]/;
  const SKIPPED = new Set(["SCRIPT", "STYLE", "NOSCRIPT", "TEXTAREA", "CODE", "SVG", "MATH"]);
  const ATTRIBUTES = ["placeholder", "title", "alt", "aria-label"];
  const t = (key, ...subs) => chrome.i18n.getMessage(key, subs.map(String));

  const originals = new Map();
  const originalAttributes = new Map();
  const translations = new Map();
  const writtenByUs = new WeakSet();
  let active = false;
  let total = 0;
  let done = 0;
  let observer = null;
  let badge = null;

  function showBadge(text, error = false) {
    if (!badge) {
      badge = document.createElement("div");
      badge.style.cssText =
        "position:fixed;right:16px;bottom:16px;z-index:2147483647;padding:8px 14px;border-radius:999px;" +
        "font:600 13px 'Segoe UI',system-ui,sans-serif;color:#fff;box-shadow:0 4px 14px rgba(0,0,0,.35);" +
        "cursor:pointer;user-select:none;transition:opacity .4s";
      badge.title = t("badgeHint");
      badge.addEventListener("click", () => toggle());
      writtenByUs.add(badge);
      document.documentElement.appendChild(badge);
    }
    badge.textContent = text;
    badge.style.background = error ? "#ff5c6c" : "#2d9cff";
    badge.style.opacity = "1";
    clearTimeout(badge._timer);
    if (!error && done >= total) badge._timer = setTimeout(() => (badge.style.opacity = "0.25"), 2500);
  }

  function updateBadge() {
    if (!active) return;
    showBadge(done >= total ? t("badgeDone", total) : t("badgeProgress", done, total));
  }

  function inBadge(node) {
    return badge && (node === badge || badge.contains(node));
  }

  function accepted(node) {
    const parent = node.parentElement;
    if (!parent || SKIPPED.has(parent.tagName) || parent.isContentEditable || inBadge(parent)) return false;
    return JAPANESE.test(node.nodeValue);
  }

  function collect(root) {
    const nodes = [];
    if (root.nodeType === Node.TEXT_NODE) {
      if (accepted(root)) nodes.push(root);
      return nodes;
    }
    if (root.nodeType !== Node.ELEMENT_NODE || SKIPPED.has(root.tagName) || inBadge(root)) return nodes;
    const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT, {
      acceptNode: n => (accepted(n) ? NodeFilter.FILTER_ACCEPT : NodeFilter.FILTER_REJECT),
    });
    while (walker.nextNode()) nodes.push(walker.currentNode);
    return nodes;
  }

  function collectAttributes(root) {
    const list = [];
    if (root.nodeType !== Node.ELEMENT_NODE) return list;
    const elements = [root, ...root.querySelectorAll(ATTRIBUTES.map(a => `[${a}]`).join(","))];
    for (const el of elements)
      for (const a of ATTRIBUTES) {
        const v = el.getAttribute && el.getAttribute(a);
        if (v && JAPANESE.test(v)) list.push({ el, a });
      }
    return list;
  }

  function screenDistance(el) {
    if (!el || !el.getBoundingClientRect) return 1e9;
    const r = el.getBoundingClientRect();
    if (r.width === 0 && r.height === 0) return 1e8;
    if (r.bottom >= 0 && r.top <= innerHeight) return 0;
    return r.top > innerHeight ? r.top - innerHeight : -r.bottom;
  }

  function request(text) {
    const key = text.trim();
    if (!translations.has(key)) {
      translations.set(
        key,
        chrome.runtime.sendMessage({ type: "translate", text: key }).then(r => {
          if (!r || !r.ok) {
            translations.delete(key);
            throw new Error(r && r.error === "offline" ? "offline" : (r && r.error) || "error");
          }
          return r.text;
        })
      );
    }
    return translations.get(key);
  }

  function withSpacing(text, translation) {
    return text.match(/^\s*/)[0] + translation + text.match(/\s*$/)[0];
  }

  async function handleNode(node) {
    const original = originals.has(node) ? originals.get(node) : node.nodeValue;
    try {
      const translation = await request(original);
      if (!active || !node.isConnected) return;
      if (originals.has(node) && node.nodeValue !== original && node.nodeValue !== withSpacing(original, translation)) return;
      originals.set(node, original);
      const value = withSpacing(original, translation);
      if (node.nodeValue !== value) {
        writtenByUs.add(node);
        node.nodeValue = value;
      }
      const parent = node.parentElement;
      if (parent && !parent.hasAttribute("title")) {
        parent.setAttribute("title", original.trim());
        parent.dataset.baTitle = "1";
      }
    } catch (e) {
      if (e.message === "offline") showBadge(t("badgeOffline"), true);
    } finally {
      done++;
      updateBadge();
    }
  }

  async function handleAttribute({ el, a }) {
    const saved = originalAttributes.get(el) || {};
    const original = saved[a] ?? el.getAttribute(a);
    try {
      const translation = await request(original);
      if (!active) return;
      saved[a] = original;
      originalAttributes.set(el, saved);
      el.setAttribute(a, translation);
    } catch (e) {
    } finally {
      done++;
      updateBadge();
    }
  }

  function translateArea(root) {
    const nodes = collect(root).filter(n => !(writtenByUs.has(n) && originals.has(n)));
    const attributes = collectAttributes(root);
    if (!nodes.length && !attributes.length) return;
    nodes.sort((x, y) => screenDistance(x.parentElement) - screenDistance(y.parentElement));
    total += nodes.length + attributes.length;
    updateBadge();
    nodes.forEach(handleNode);
    attributes.forEach(handleAttribute);
  }

  async function translateTitle() {
    if (!JAPANESE.test(document.title)) return;
    try {
      const translation = await request(document.title);
      if (active) {
        document.documentElement.dataset.baOriginalTitle = document.documentElement.dataset.baOriginalTitle || document.title;
        document.title = translation;
      }
    } catch (e) {}
  }

  function observe() {
    observer = new MutationObserver(mutations => {
      if (!active) return;
      for (const m of mutations) {
        if (m.type === "characterData") {
          const n = m.target;
          if (writtenByUs.has(n) && originals.has(n) && translations.get(originals.get(n).trim())) continue;
          if (accepted(n)) {
            originals.delete(n);
            translateArea(n);
          }
        } else {
          m.addedNodes.forEach(n => translateArea(n));
        }
      }
    });
    observer.observe(document.body, { childList: true, subtree: true, characterData: true });
  }

  function start() {
    if (active) return;
    active = true;
    total = 0;
    done = 0;
    translateArea(document.body);
    translateTitle();
    if (!observer) observe();
    if (total === 0) showBadge(t("badgeNone"));
  }

  function stop() {
    active = false;
    for (const [node, original] of originals) {
      if (node.isConnected) {
        writtenByUs.add(node);
        node.nodeValue = original;
        const p = node.parentElement;
        if (p && p.dataset.baTitle) {
          p.removeAttribute("title");
          delete p.dataset.baTitle;
        }
      }
    }
    originals.clear();
    for (const [el, saved] of originalAttributes) for (const [a, v] of Object.entries(saved)) el.setAttribute(a, v);
    originalAttributes.clear();
    const title = document.documentElement.dataset.baOriginalTitle;
    if (title) document.title = title;
    showBadge(t("badgeOriginal"));
  }

  function toggle() {
    active ? stop() : start();
    return { active };
  }

  chrome.runtime.onMessage.addListener((msg, _sender, reply) => {
    if (msg.type === "translate-page") { start(); reply({ active }); }
    else if (msg.type === "original") { stop(); reply({ active }); }
    else if (msg.type === "toggle") reply(toggle());
    else if (msg.type === "page-status") reply({ active, total, done });
    return false;
  });

  window.__baTraduction = { start, stop, toggle };

  chrome.storage.local.get({ autoSites: ["eplus.jp"], sitesAuto: null }).then(({ autoSites, sitesAuto }) => {
    const list = sitesAuto || autoSites;
    const host = location.hostname;
    if (list.some(s => host === s || host.endsWith("." + s))) start();
  });
})();
