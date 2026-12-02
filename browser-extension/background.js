// Mohamed Downloader Native Messaging Extension (Manifest V3 - Zero Localhost)
const HOST = "com.mohamed.downloader";
const VIDEO_PAGE = /^https?:\/\/([a-z0-9-]+\.)*(youtube\.com\/(watch|shorts\/|playlist|live\/)|youtu\.be\/|vimeo\.com\/\d|dailymotion\.com\/video|tiktok\.com\/@[^/]+\/video|(twitter|x)\.com\/[^/]+\/status|facebook\.com\/.+\/videos|fb\.watch\/|instagram\.com\/(p|reel|reels|tv)\/|twitch\.tv\/|soundcloud\.com\/[^/]+\/[^/]+|reddit\.com\/r\/[^/]+\/comments|bilibili\.com\/video|rumble\.com\/v|streamable\.com\/|ted\.com\/talks)/i;

let alive = { ok: false, at: 0 };
const bypass = new Set();

async function native(msg) {
  return await chrome.runtime.sendNativeMessage(HOST, msg);
}

async function hostAlive(force) {
  if (!force && alive.ok && Date.now() - alive.at < 30000) return true;
  try {
    const r = await native({ type: "ping" });
    alive = { ok: !!(r && r.ok), at: Date.now(), version: r && r.version };
  } catch (e) {
    alive = { ok: false, at: Date.now(), error: String((e && e.message) || e) };
  }
  return alive.ok;
}

async function cookiesFor(url) {
  try {
    const cs = await chrome.cookies.getAll({ url });
    return cs.map(c => c.name + "=" + c.value).join("; ");
  } catch {
    return "";
  }
}

async function sendToApp(url, o = {}) {
  const msg = {
    type: o.type || "add",
    url,
    urls: o.urls,
    filename: o.filename || "",
    referrer: o.referrer || "",
    cookies: /^https?:/i.test(url) ? await cookiesFor(o.cookieUrl || url) : "",
    userAgent: navigator.userAgent,
    kind: o.kind || ""
  };
  try {
    const r = await native(msg);
    alive = { ok: true, at: Date.now() };
    return !!(r && r.ok);
  } catch {
    alive = { ok: false, at: Date.now() };
    return false;
  }
}

function makeMenus() {
  chrome.contextMenus.removeAll(() => {
    chrome.contextMenus.create({ id: "md-link", title: "Download with Mohamed Downloader", contexts: ["link"] });
    chrome.contextMenus.create({ id: "md-media", title: "Download media with Mohamed Downloader", contexts: ["video", "audio", "image"] });
    chrome.contextMenus.create({ id: "md-page", title: "Download video from this page", contexts: ["page", "frame"] });
    chrome.contextMenus.create({ id: "md-selection", title: "Download all links in selection", contexts: ["selection"] });
  });
}

chrome.runtime.onInstalled.addListener(() => { makeMenus(); hostAlive(true); });
chrome.runtime.onStartup.addListener(() => { makeMenus(); hostAlive(true); });

chrome.contextMenus.onClicked.addListener(async (info, tab) => {
  const page = info.pageUrl || (tab && tab.url) || "";
  if (info.menuItemId === "md-link") {
    await sendToApp(info.linkUrl, { referrer: page, kind: VIDEO_PAGE.test(info.linkUrl) ? "video" : "" });
  } else if (info.menuItemId === "md-media") {
    const src = info.srcUrl || "";
    if (/^https?:/i.test(src) && !/^blob:/i.test(src)) {
      await sendToApp(src, { referrer: page, kind: info.mediaType === "image" ? "file" : "auto" });
    } else {
      await sendToApp(page, { kind: "video", referrer: page });
    }
  } else if (info.menuItemId === "md-page") {
    await sendToApp(page, { kind: "video", referrer: page });
  } else if (info.menuItemId === "md-selection" && tab) {
    try {
      const [res] = await chrome.scripting.executeScript({
        target: { tabId: tab.id, frameIds: [info.frameId || 0] },
        func: () => {
          const sel = getSelection();
          const out = new Set();
          for (let i = 0; i < sel.rangeCount; i++) {
            const frag = sel.getRangeAt(i).cloneContents();
            frag.querySelectorAll("a[href]").forEach(a => {
              try {
                const u = new URL(a.getAttribute("href"), location.href);
                if (/^(https?|magnet):/.test(u.protocol)) out.add(u.href);
              } catch {}
            });
          }
          return [...out];
        }
      });
      const urls = (res && res.result) || [];
      if (urls.length) await sendToApp(urls[0], { type: "addMany", urls, referrer: page });
    } catch {}
  }
});

// IDM-style browser download capture
chrome.downloads.onCreated.addListener(async (item) => {
  const { capture } = await chrome.storage.local.get({ capture: true });
  if (!capture || item.state !== "in_progress" || item.byExtensionId) return;
  const url = item.finalUrl || item.url;
  if (!/^https?:/i.test(url)) return;
  if (bypass.has(url)) { bypass.delete(url); return; }
  if (item.mime && /^text\/(html|plain)/i.test(item.mime)) return;
  if (item.totalBytes > 0 && item.totalBytes < 64 * 1024) return;
  if (!(await hostAlive())) return;
  try {
    await chrome.downloads.cancel(item.id);
    await chrome.downloads.erase({ id: item.id });
  } catch {}
  const ok = await sendToApp(url, {
    type: "capture",
    filename: (item.filename || "").split(/[\\/]/).pop(),
    referrer: item.referrer || ""
  });
  if (!ok) {
    bypass.add(url);
    chrome.downloads.download({ url });
  }
});

// Stream & media detection
chrome.webRequest.onHeadersReceived.addListener((d) => {
  if (d.tabId < 0 || d.statusCode >= 400) return;
  const u = d.url;
  if (/googlevideo\.com|\.m4s(\?|$)|\.ts(\?|$)|\.aac(\?|$)/i.test(u)) return;
  const getH = n => {
    const h = (d.responseHeaders || []).find(x => x.name.toLowerCase() === n);
    return h ? h.value : "";
  };
  const ct = getH("content-type").toLowerCase();
  const len = parseInt(getH("content-length") || "0", 10);
  let type = "";
  if (/mpegurl/.test(ct) || /\.m3u8(\?|$)/i.test(u)) type = "HLS Stream";
  else if (/dash\+xml/.test(ct) || /\.mpd(\?|$)/i.test(u)) type = "DASH Stream";
  else if (/^video\//.test(ct) && len > 1024 * 1024) type = "Video";
  else if (/^audio\//.test(ct) && len > 512 * 1024) type = "Audio";
  if (!type) return;

  const key = "tab_" + d.tabId;
  chrome.storage.session.get(key).then(o => {
    const list = o[key] || [];
    if (list.some(x => x.url === u)) return;
    list.unshift({ url: u, type, size: len });
    chrome.storage.session.set({ [key]: list.slice(0, 30) });
    chrome.action.setBadgeBackgroundColor({ color: "#0067c0", tabId: d.tabId });
    chrome.action.setBadgeText({ text: String(Math.min(list.length, 99)), tabId: d.tabId });
  });
}, { urls: ["<all_urls>"], types: ["media", "xmlhttprequest", "other", "object"] }, ["responseHeaders"]);

chrome.tabs.onUpdated.addListener((tabId, info) => {
  if (info.status === "loading" && info.url) {
    chrome.storage.session.remove("tab_" + tabId);
    chrome.action.setBadgeText({ text: "", tabId });
  }
});

chrome.runtime.onMessage.addListener((m, sender, reply) => {
  (async () => {
    if (m.cmd === "status") reply({ ok: await hostAlive(m.force) });
    else if (m.cmd === "add") reply({ ok: await sendToApp(m.url, { kind: m.kind || "", referrer: m.referrer || "" }) });
    else if (m.cmd === "open") { try { await native({ type: "open" }); reply({ ok: true }); } catch { reply({ ok: false }); } }
    else if (m.cmd === "magnet") reply({ ok: await sendToApp(m.url, { kind: "torrent" }) });
  })();
  return true;
});
