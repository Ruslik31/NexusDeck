"use strict";

const assert = require("node:assert/strict");
const fs = require("node:fs");
const os = require("node:os");
const path = require("node:path");
const { spawnSync } = require("node:child_process");
const { pathToFileURL } = require("node:url");

const exe = [
  process.env.NEXUS_CHROMIUM,
  process.env["ProgramFiles(x86)"] &&
    path.join(process.env["ProgramFiles(x86)"], "Microsoft/Edge/Application/msedge.exe"),
  process.env.ProgramFiles && path.join(process.env.ProgramFiles, "Google/Chrome/Application/chrome.exe"),
  "/usr/bin/chromium",
  "/usr/bin/google-chrome",
].find((p) => p && fs.existsSync(p));
if (!exe) throw Error("Set NEXUS_CHROMIUM to a Chromium browser executable.");

async function main() {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), "nexus-description-test-"));
  const src = require("./ui-script.cjs").uiScript("nexus-description.js", { external: ["deck-locale.js"] });
  const cases = [
    {
      id: "mixed",
      text: "[center]<strong>Intro</strong><br />[line]<br />[left][line][/line][/left][/center][spoiler=List][list][*]One[/*][*]Two[/*][/list][/spoiler]<hr><code>[line]</code><script>window.injected=true</script>[url=javascript:alert(1)]unsafe link[/url]",
    },
  ];
  if (process.argv.includes("--live")) {
    const response = await fetch("https://api.nexusmods.com/v2/graphql", {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify({ query: 'query { mod(modId:"189092",gameId:"1704"){description} }' }),
      signal: AbortSignal.timeout(12000),
    });
    if (!response.ok) throw Error("Nexus responded " + response.status);
    cases.push({ id: "helmet", text: (await response.json()).data.mod.description });
  }
  try {
    const fixture = path.join(tmp, "fixture.html");
    const data = JSON.stringify(cases).replace(/</g, "\\u003c");
    fs.writeFileSync(
      fixture,
      '<!doctype html><meta charset="utf-8"><pre id="result"></pre><script>const t=source=>source;</script><script>' +
        src +
        "</script><script>" +
        "const inputs=" +
        data +
        "; const checks={}; for(const {id,text} of inputs){" +
        'const root=document.createElement("section");root.append(NexusDescription.render(text,()=>{}));const details=root.querySelector("details");const hr=root.querySelectorAll("hr").length;' +
        'if(id==="mixed"){checks.separators=hr===3; checks.spoiler=!!details&&!details.open&&details.querySelector("summary")?.textContent==="List"&&details.querySelectorAll("li").length===2;checks.literalCode=root.querySelector("code")?.textContent==="[line]";checks.safety=!root.querySelector("script,a")&&!window.injected;}' +
        'if(id==="helmet"){checks.helmetSeparators=hr>=2&&!root.textContent.includes("[line]"); checks.helmetSpoilers=root.querySelectorAll("details").length>=2&&details?.textContent.includes("ALL closed helmets");}' +
        'if(id==="mixed"){const open=[], external=[];const media=document.createElement("section");const image="https://staticdelivery.nexusmods.com/mods/1704/images/11/a.jpg";' +
        'const yt="https://www.youtube.com/watch?v=sauGQhuJDOY";const direct="https://cdn.nexusmods.com/demo.webm";' +
        'media.append(NexusDescription.render("<img src=\\""+image+"\\" alt=\\"Cover\\"><a href=\\""+image.replace("a.jpg","full.jpg")+"\\"><img src=\\""+image+"\\" alt=\\"Full\\"></a>[youtube]sauGQhuJDOY[/youtube]<iframe src=\\"https://www.youtube-nocookie.com/embed/sauGQhuJDOY\\" title=\\"Trailer\\" onload=\\"alert(1)\\"></iframe><iframe src=\\"https://evil.example/x\\"></iframe><video src=\\""+direct+"\\"></video><video src=\\"https://evil.nexusmods.com.evil.example/movie.mp4\\"></video>[url=https://www.nexusmods.com/skyrimspecialedition/mods/189092]Mod page[/url]",url=>external.push(url),{openImage:(url,anchor,title)=>open.push([url,anchor.localName,title]),openVideo:(url,anchor,title)=>open.push([url,anchor.localName,title])}));' +
        'for(const node of media.querySelectorAll("button,a"))node.click(); checks.mediaClicks=JSON.stringify(open)===JSON.stringify([[image,"button","Cover"],[image.replace("a.jpg","full.jpg"),"a","Full"],[yt,"a","▶ Watch video"],[yt,"a","Trailer"],[direct,"a","▶ Watch video"]]);' +
        'checks.mediaSafety=!media.querySelector("iframe,video,[onload]")&&external.length===1&&external[0].endsWith("/mods/189092");}' +
        '}document.querySelector("#result").textContent=JSON.stringify(checks);</script>',
    );
    const args = [
      "--headless=new",
      "--disable-gpu",
      "--disable-background-networking",
      "--no-first-run",
      "--no-default-browser-check",
      "--user-data-dir=" + path.join(tmp, "profile"),
      "--dump-dom",
      pathToFileURL(fixture).href,
    ];
    if (process.getuid?.() === 0) args.unshift("--no-sandbox");
    // Keep diagnostics off stdout. Fixture only creates inert nodes, with no external loads.
    const run = spawnSync(exe, args, {
      encoding: "utf8",
      timeout: 25000,
      windowsHide: true,
      maxBuffer: 4 * 1024 * 1024,
    });
    if (run.error) throw run.error;
    const mark = run.stdout.match(/<pre id="result">([^<]+)<\/pre>/);
    assert.ok(mark, run.stderr?.slice(-1000) || "Chromium did not return results.");
    const checks = JSON.parse(mark[1]);
    for (const [name, passed] of Object.entries(checks)) assert.equal(passed, true, name);
    assert.equal(Object.keys(checks).length, cases.length === 2 ? 8 : 6);
    console.log(Object.keys(checks).join(", ") + ": passed");
  } finally {
    try {
      fs.rmSync(tmp, { recursive: true, force: true, maxRetries: 3 });
    } catch {}
  }
}
main().catch((e) => {
  console.error(e);
  process.exitCode = 1;
});
