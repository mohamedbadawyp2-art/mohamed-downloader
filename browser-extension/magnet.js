(() => {
  let enabled = true;
  try {
    chrome.storage.local.get({ magnets: true }, o => { enabled = o.magnets !== false; });
    chrome.storage.onChanged.addListener(c => { if (c.magnets) enabled = c.magnets.newValue !== false; });
  } catch {}
  document.addEventListener("click", e => {
    if (!enabled || e.defaultPrevented || e.button !== 0) return;
    const a = e.target && e.target.closest ? e.target.closest("a[href]") : null;
    if (!a || !/^magnet:\?/i.test(a.href || "")) return;
    e.preventDefault();
    e.stopImmediatePropagation();
    chrome.runtime.sendMessage({ cmd: "magnet", url: a.href }, r => {
      if (chrome.runtime.lastError || !r || !r.ok) location.href = a.href;
    });
  }, true);
})();
