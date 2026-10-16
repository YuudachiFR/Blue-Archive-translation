const $ = id => document.getElementById(id);
const t = (key, ...subs) => chrome.i18n.getMessage(key, subs.map(String));

document.documentElement.lang = chrome.i18n.getUILanguage();
document.querySelectorAll("[data-i18n]").forEach(el => (el.textContent = t(el.dataset.i18n)));

async function activeTab() {
  const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
  return tab;
}

function domain(url) {
  try {
    const h = new URL(url).hostname.replace(/^www\./, "");
    const parts = h.split(".");
    return parts.length > 2 && parts.at(-2).length <= 3 ? parts.slice(-3).join(".") : parts.slice(-2).join(".");
  } catch {
    return null;
  }
}

async function getAutoSites() {
  const { autoSites, sitesAuto } = await chrome.storage.local.get({ autoSites: ["eplus.jp"], sitesAuto: null });
  return sitesAuto || autoSites;
}

async function command(action) {
  const tab = await activeTab();
  if (!tab?.id) return;
  const r = await chrome.runtime.sendMessage({ type: "command", tabId: tab.id, action });
  if (r && r.ok === false) $("statusText").textContent = t("popupUnavailable");
  else window.close();
}

(async () => {
  const { ok } = await chrome.runtime.sendMessage({ type: "status" });
  $("status").className = "status " + (ok ? "ok" : "ko");
  $("statusText").textContent = t(ok ? "popupReady" : "popupOffline");

  const tab = await activeTab();
  const site = tab?.url ? domain(tab.url) : null;
  $("site").textContent = site ? t("popupOn", site) : "";
  $("auto").checked = !!site && (await getAutoSites()).includes(site);
  $("auto").disabled = !site;
  $("auto").addEventListener("change", async e => {
    const list = new Set(await getAutoSites());
    e.target.checked ? list.add(site) : list.delete(site);
    await chrome.storage.local.set({ autoSites: [...list], sitesAuto: null });
  });

  $("translate").addEventListener("click", () => command("translate-page"));
  $("original").addEventListener("click", () => command("original"));
})();
