using System.Text.Json;

sealed partial class Deck {
 async Task VerifyNlaMedia(){
  var core=main.CoreWebView2;
  var sample=new Entry((((ulong)1704<<32)|117908).ToString(),"NPCs Learn to Aim","skyrimspecialedition",117908);
  library.Add(sample);
  async Task<JsonElement> Js(string js)=>JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(js));
  async Task<bool> Is(string js)=>(await Js(js)).ValueKind==JsonValueKind.True;
  var checks=new Dictionary<string,bool>();
  await Js("showModFromLibrary("+JsonSerializer.Serialize(sample,json)+")");
  for(int i=0;i<100&&!await Is("!!modSheet?.detail?.description");i++)await Task.Delay(130);
  checks["widthTagsBecomeImages"]=await Is("""
   (()=>{const panel=document.querySelector('.mod-tab-panel');
    panel.querySelectorAll('details').forEach(x=>x.open=true);
    const exact=[...panel.querySelectorAll('img')].filter(x=>x.src.includes('1795636331-1987366186')||x.src.includes('1795636361-1941424704')||x.src.includes('1795636446-957652675'));
    exact.forEach(img=>img.loading='eager');
    return exact.length===3&&exact[0].width>0&&exact.every(i=>i.hasAttribute('width'))&&!panel.textContent.includes('[img width=');})()
   """);
  for(int i=0;i<70&&!await Is("[...document.querySelectorAll('.mod-tab-panel img[width]')].filter(x=>x.naturalWidth>0).length>=3");i++)await Task.Delay(120);
  checks["actualImagesLoad"]=await Is("""
   (()=>{return ['1795636331-1987366186','1795636361-1941424704','1795636446-957652675'].every(endpoint=>
    [...document.querySelectorAll('.mod-tab-panel img')].some(i=>i.src.includes(endpoint)&&i.naturalWidth>0));})()
   """);
  checks["chartOpensGallery"]=await Is("""
   (()=>{const img=[...document.querySelectorAll('.mod-tab-panel img')].find(x=>x.src.includes('1795636331-1987366186'));
    img?.closest('button')?.click();const ok=!!document.querySelector('.media-viewer img[src*="1795636331-1987366186"]');
    closeGalleryViewer();return ok;})()
   """);
  await Js("switchModTab('posts')");
  for(int i=0;i<190&&!await Is("document.querySelector('.nd-section')?.dataset.state==='ok'");i++)await Task.Delay(130);
  checks["actualBannerKeepsPatreon"]=await Is("""
   (()=>{const pinned=[...document.querySelectorAll('.nd-comment')].find(e=>e.textContent.includes('check out my latest post'));
    return !!pinned?.querySelector('a.nd-description-banner[href^="https://www.patreon.com/"] img');})()
   """);
  for(int i=0;i<36&&!await Is("!!document.querySelector('.nd-body .nd-emoticon')?.naturalWidth");i++)await Task.Delay(100);
  checks["actualEmojiInline"]=await Is("""
   (()=>{const pinned=[...document.querySelectorAll('.nd-comment')].find(e=>e.textContent.includes('check out my latest post'));
    const gif=pinned?.querySelector('img.nd-emoticon');return !!gif&&gif.naturalWidth>0&&gif.src.startsWith('data:image/gif;base64,')&&!gif.closest('button')&&getComputedStyle(gif).display==='inline-block';})()
   """);
  checks["bannerClickNotGallery"]=await Is("""
   (()=>{let opened='',image=false;const root=document.createElement('div');
    root.append(NexusDescription.render('<a href="https://www.patreon.com/Arkhlus"><img src="https://staticdelivery.nexusmods.com/mods/1704/images/117908/117908-1796475372-655424636.png"></a>',url=>opened=url,{openImage:()=>image=true}));
    root.querySelector('img')?.click();return opened==='https://www.patreon.com/Arkhlus'&&!image;})()
   """);
  File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"qa-nla-media.json"),JsonSerializer.Serialize(checks));
 }
}
