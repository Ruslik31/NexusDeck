using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

sealed partial class Deck
{
    async Task VerifyModMedia()
    {
        var core = main.CoreWebView2;
        const string source = "https://staticdelivery.nexusmods.com/mods/qa-";
        core.AddWebResourceRequestedFilter(source + "*", CoreWebView2WebResourceContext.Image);
        core.WebResourceRequested += (_, e) =>
        {
            var drawing = e.Request.Uri.Contains("portrait")
                ? "<svg xmlns='http://www.w3.org/2000/svg' width='480' height='640'><rect width='100%' height='100%' fill='#426f4b'/></svg>"
                : "<svg xmlns='http://www.w3.org/2000/svg' width='800' height='450'><rect width='100%' height='100%' fill='#527493'/></svg>";
            e.Response = core.Environment.CreateWebResourceResponse(
                new MemoryStream(Encoding.UTF8.GetBytes(drawing)),
                200,
                "OK",
                "Content-Type: image/svg+xml"
            );
        };
        async Task<JsonElement> Js(string js) =>
            JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(js));
        async Task<bool> Is(string js) => (await Js(js)).ValueKind == JsonValueKind.True;
        var checks = new Dictionary<string, bool>();
        await Js(
            """
            (()=>{setDeckZoom(100,false);layoutPrefs.modWidth=1000;layoutPrefs.modHeight=700;updateModWindow();
             showCatalogDetails({mod:{uid:'skyrimspecialedition:999999999',modId:999999999,game:'skyrimspecialedition',name:'Длинное название тестового мода: обложка не заходит на текст',author:'Nexus',version:'1.0'},
              gameName:'Skyrim',category:'Interface',picture:'https://staticdelivery.nexusmods.com/mods/qa-wide.png'});
            })()
            """
        );
        checks["modTabOrder"] = await Is(
            """
            [...modSheet.tabs.querySelectorAll('[role=tab]')].map(tab=>tab.dataset.modTab).join(',')===
             'desc,translations,files,req,posts,bugs,images,videos,logs,activity,dependents,collections,forum,articles,docs,stats'
            """
        );
        checks["modTabKeyboardOrder"] = await Is(
            """
            (()=>{const key=(tab,value)=>document.getElementById('mod-tab-'+tab)
              .dispatchEvent(new KeyboardEvent('keydown',{key:value,bubbles:true,cancelable:true}));
             const selected=tab=>modSheet.tab===tab&&document.activeElement?.id==='mod-tab-'+tab&&
               modSheet.pane.getAttribute('aria-labelledby')==='mod-tab-'+tab;
             key('desc','ArrowRight');const next=selected('translations');
             key(modSheet.tab,'End');const last=selected('stats');
             key(modSheet.tab,'Home');return next&&last&&selected('desc');
            })()
            """
        );
        for (int i = 0; i < 45 && !await Is("!!document.querySelector('.mod-cover img')?.naturalWidth"); i++)
            await Task.Delay(100);
        checks["wideCoverPreservesAspect"] = await Is(
            """
            (()=>{const img=document.querySelector('.mod-cover img'),title=document.querySelector('.mod-sheet-head h2');
             return img?.naturalWidth===800 && getComputedStyle(img).objectFit==='contain' &&
              img.getBoundingClientRect().left>=title.getBoundingClientRect().right-1 &&
              (()=>{const r=img.getBoundingClientRect();return document.elementFromPoint(r.left+r.width/2,r.top+r.height/2)?.closest('.mod-cover')===img.parentElement;})();})()
            """
        );
        checks["coverOpensFullViewer"] = await Is(
            """
            (()=>{document.querySelector('.mod-cover')?.click();const ok=!!document.querySelector('.media-viewer-stage img[src$="qa-wide.png"]');closeGalleryViewer();return ok;})()
            """
        );
        await Js("layoutPrefs.modWidth=530;updateModWindow();");
        checks["smallCardHidesCover"] = await Is(
            "document.querySelector('.mod-cover')!==null&&getComputedStyle(document.querySelector('.mod-cover')).display==='none'"
        );
        await Js(
            "layoutPrefs.modWidth=950;updateModWindow();modSheet.detail={picture:'https://staticdelivery.nexusmods.com/mods/qa-portrait.png'};updateModCover(modSheet);"
        );
        for (int i = 0; i < 45 && !await Is("document.querySelector('.mod-cover img')?.naturalHeight===640"); i++)
            await Task.Delay(100);
        checks["detailUpgradesToPortrait"] = await Is("document.querySelector('.mod-cover img')?.naturalHeight===640");
        var media = await Js(
            """
            (()=>{const pane=modSheet.pane;
             pane.replaceChildren(descriptionBlock('<p><img src="https://staticdelivery.nexusmods.com/mods/qa-wide.png" alt="Test wide"><img src="https://staticdelivery.nexusmods.com/mods/qa-portrait.png" alt="Test portrait"></p>[youtube]M7lc1UVf-VE[/youtube]<a href="https://vimeo.com/76979871">Vimeo</a><a href="https://staticdelivery.nexusmods.com/mods/qa-video.mp4">MP4</a><iframe src="https://unknown.example/x"></iframe>'));
             const controls=[...pane.querySelectorAll('button,a')], imgs=[...pane.querySelectorAll('img')];
             const target=imgs[1]?.closest('button,a')||imgs[1];
             const idle=!document.querySelector('.nd-video-player')&&!pane.querySelector('iframe,video');
             target?.click();
             const images=document.querySelector('.media-viewer-stage img')?.src.endsWith('qa-portrait.png')&&document.querySelector('.media-viewer-actions span')?.textContent==='2 / 2';
             closeGalleryViewer();
             let yt=false,vimeo=false,direct=false;
             for(const node of controls){node.click();const player=document.querySelector('.nd-video-player');
              if(player?.src.includes('youtube-nocookie.com/embed/M7lc1UVf-VE'))yt=true;
              if(player?.src.includes('player.vimeo.com/video/76979871'))vimeo=true;
              if(player?.tagName==='VIDEO'&&player.controls&&player.src.endsWith('qa-video.mp4'))direct=true;
              closeGalleryViewer();
             }
             return {idle,images:!!images,yt,vimeo,direct};
            })()
            """
        );
        foreach (var check in media.EnumerateObject())
            checks[check.Name] = check.Value.ValueKind == JsonValueKind.True;
        File.WriteAllText(
            Path.Combine(AppContext.BaseDirectory, "qa-mod-media.json"),
            JsonSerializer.Serialize(checks)
        );
    }
}
