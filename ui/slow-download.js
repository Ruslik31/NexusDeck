(() => {
  if (
    document.querySelector("#challenge-form,#cf-challenge-running") ||
    /just a moment|attention required|access denied/i.test(document.title)
  )
    return "challenge";
  if (document.querySelector('input[type="password"]')) return "login";
  if (window.__nexusDeckSlowClicked) return "already";
  const norm = (s) => (s || "").replace(/\s+/g, " ").trim().toLowerCase();
  const roots = [document];
  const mayHost = "mod-file-download,mod-download-modal";
  const descend = (r, depth) => {
    if (!r || depth > 5) return;
    roots.push(r);
    for (const n of r.querySelectorAll("*")) if (n.shadowRoot) descend(n.shadowRoot, depth + 1);
  };
  for (const n of document.querySelectorAll(mayHost)) descend(n.shadowRoot, 0);
  const candidates = roots
    .flatMap((r) => [...r.querySelectorAll('button,a,input[type="button"],input[type="submit"],[role="button"]')])
    .filter((el) => {
      const title = norm(el.innerText || el.value || el.getAttribute("aria-label"));
      return (
        title === "slow download" &&
        !el.disabled &&
        el.getAttribute("aria-disabled") !== "true" &&
        el.getClientRects().length > 0 &&
        getComputedStyle(el).visibility === "visible" &&
        !el.closest('[hidden],[inert],[aria-hidden="true"]')
      );
    });
  if (candidates.length !== 1) return "wait";
  window.__nexusDeckSlowClicked = true;
  candidates[0].click();
  return "clicked";
})();
