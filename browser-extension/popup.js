const $ = id => document.getElementById(id);
(async () => {
  const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
  const st = await chrome.runtime.sendMessage({ cmd: "status", force: true });
  $("stTxt").textContent = st && st.ok ? "🟢 Native App Connected" : "🔴 App Not Running";

  const { capture, magnets } = await chrome.storage.local.get({ capture: true, magnets: true });
  $("chkCap").checked = capture;
  $("chkMag").checked = magnets;
  $("chkCap").onchange = e => chrome.storage.local.set({ capture: e.target.checked });
  $("chkMag").onchange = e => chrome.storage.local.set({ magnets: e.target.checked });

  $("btnVid").onclick = async () => {
    const r = await chrome.runtime.sendMessage({ cmd: "add", url: tab.url, kind: "video", referrer: tab.url });
    $("btnVid").textContent = r && r.ok ? "✓ Sent to Mohamed Downloader!" : "Failed";
  };

  const key = "tab_" + tab.id;
  const data = await chrome.storage.session.get(key);
  const list = data[key] || [];
  if (list.length) {
    $("mediaList").innerHTML = list.map((m, i) =>
      `<div class="item"><span style="overflow:hidden;text-overflow:ellipsis;white-space:nowrap">${m.type}</span><button class="btn pri" style="width:auto;height:26px;margin:0;padding:0 10px" data-i="${i}">Download</button></div>`
    ).join("");
    $("mediaList").onclick = async e => {
      const b = e.target.closest("[data-i]");
      if (!b) return;
      const item = list[+b.dataset.i];
      await chrome.runtime.sendMessage({ cmd: "add", url: item.url, kind: "video", referrer: tab.url });
      b.textContent = "✓";
    };
  }
})();
