using System.Text.Json;

sealed partial class Deck
{
    async Task VerifyLayout()
    {
        var core = main.CoreWebView2;
        var checks = new Dictionary<string, bool>();
        async Task<JsonElement> Js(string js) =>
            JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(js));
        async Task<bool> Is(string js) => (await Js(js)).ValueKind == JsonValueKind.True;
        async Task Wait(double factor)
        {
            for (int i = 0; i < 30 && Math.Abs(main.ZoomFactor - factor) > .005; i++)
                await Task.Delay(50);
            await Task.Delay(120);
        }
        await Js(
            """
            (()=>{setDeckZoom(100,false);showModFromLibrary({uid:'skyrimspecialedition:189092',modId:189092,
             game:'skyrimspecialedition',name:'Helmet Overlays Enhanced Edition',summary:'Демонстрация изменения размеров',
             author:'Nexus',version:'1.0'});
             layoutPrefs.modWidth=720;layoutPrefs.modHeight=460;layoutPrefs.scaleModWindow=false;updateModWindow();})()
            """
        );
        await Wait(1);
        var b = await Js("document.getElementById('dialog').getBoundingClientRect().toJSON()");
        await Js(
            "window.dispatchEvent(new KeyboardEvent('keydown',{key:'+',code:'Equal',ctrlKey:true,cancelable:true}));"
        );
        await Wait(1.1);
        var z = await Js("document.getElementById('dialog').getBoundingClientRect().toJSON()");
        checks["keyboardZoom"] = main.ZoomFactor == 1.1;
        checks["fixedWidthPhysical"] =
            Math.Abs(z.GetProperty("width").GetDouble() * 1.1 - b.GetProperty("width").GetDouble()) < 4;
        checks["fixedHeightPhysical"] =
            Math.Abs(z.GetProperty("height").GetDouble() * 1.1 - b.GetProperty("height").GetDouble()) < 4;
        checks["visibleTip"] = await Is(
            "document.querySelector('#zoom-tip').matches(':popover-open')&&document.querySelector('#zoom-tip output').value==='110%'"
        );
        await Js("document.querySelector('#zoom-tip button').click()");
        await Wait(1);
        checks["buttonReset"] =
            main.ZoomFactor == 1 && await Is("document.querySelector('#zoom-tip output').value==='100%'");
        await Js("hideZoomTip();");
        var edge = await Js("document.querySelector('.mod-resize-se').getBoundingClientRect().toJSON()");
        async Task Mouse(string type, double x, double y, int down)
        {
            await core.CallDevToolsProtocolMethodAsync(
                "Input.dispatchMouseEvent",
                JsonSerializer.Serialize(
                    new
                    {
                        type,
                        x,
                        y,
                        button = "left",
                        buttons = down,
                        clickCount = 1,
                    }
                )
            );
        }
        var x = edge.GetProperty("left").GetDouble() + 6;
        var y = edge.GetProperty("top").GetDouble() + 6;
        await Mouse("mousePressed", x, y, 1);
        await Mouse("mouseMoved", x + 44, y + 33, 1);
        await Mouse("mouseReleased", x + 44, y + 33, 0);
        checks["pointerResize"] = await Is("layoutPrefs.modWidth>740 && layoutPrefs.modHeight>490");
        checks["sizeRemembered"] = await Is(
            "JSON.parse(localStorage.getItem('deckViewPreferences')).modWidth===layoutPrefs.modWidth"
        );
        await Js(
            "document.querySelector('.mod-resize-se').dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowLeft',bubbles:true}));"
        );
        checks["keyboardResize"] = await Is("layoutPrefs.modWidth<809 && layoutPrefs.modWidth>735");
        await Js(
            "document.getElementById('dialog').close();settings();document.querySelector('.layout-setting input').click();"
        );
        checks["scaleToggle"] = await Is("layoutPrefs.scaleModWindow===true");
        await Js(
            """
            (()=>{document.getElementById('dialog').close();showModFromLibrary({uid:'skyrimspecialedition:189092',modId:189092,
             game:'skyrimspecialedition',name:'Helmet Overlays Enhanced Edition',author:'Nexus',version:'1.0'});
             layoutPrefs.modWidth=720;layoutPrefs.modHeight=460;updateModWindow();
             window.dispatchEvent(new WheelEvent('wheel',{deltaY:-100,ctrlKey:true,cancelable:true}));})()
            """
        );
        await Wait(1.1);
        z = await Js("document.getElementById('dialog').getBoundingClientRect().toJSON()");
        checks["wheelZoom"] = main.ZoomFactor == 1.1;
        checks["scaledWidth"] = Math.Abs(z.GetProperty("width").GetDouble() - 720) < 4;
        checks["scaledHeight"] = Math.Abs(z.GetProperty("height").GetDouble() - 460) < 4;
        await Js("setDeckZoom(160,false);");
        Size = new(860, 610);
        await Wait(1.6);
        checks["fitsAtMaximum"] = await Is(
            """
            (()=>{const d=document.getElementById('dialog').getBoundingClientRect();
            const p=document.querySelector('.mod-tab-panel').getBoundingClientRect();
            return d.left>=0 && d.right<=innerWidth+1&&d.top>=0&&d.bottom<=innerHeight+1&&p.height>=65;})()
            """
        );
        await Js(
            "window.dispatchEvent(new KeyboardEvent('keydown',{key:'0',code:'Digit0',ctrlKey:true,cancelable:true}));"
        );
        await Wait(1);
        checks["keyboardReset"] = main.ZoomFactor == 1;
        await Js(
            """
            (()=>{document.getElementById('dialog').close();hideZoomTip();selectView('catalog',true);
             catRows=Array.from({length:6},(_,i)=>({mod:{uid:String(1000+i),name:'Тестовый мод '+i,game:'skyrimspecialedition',
             modId:i+1,author:'Nexus',version:'1.0',summary:i%2?'Несколько строк в описании для проверки одинакового расположения кнопок.':'Краткое описание.'},
             gameName:'Skyrim',tags:i%2?['Gameplay','Новый контент','Проверка оформления тегов']:[],downloads:120}));
             catHasError=false;catBusy=false;drawCatalog();})()
            """
        );
        Size = new(1220, 820);
        await Js("setDeckZoom(125,false);");
        await Wait(1.25);
        checks["cardButtonsAligned"] = await Is(
            """
            (()=>{const groups=new Map();
             for(const c of document.querySelectorAll('#catCards .cat-card')){const row=c.getBoundingClientRect().top;
              if(!groups.has(row))groups.set(row,[]);groups.get(row).push(c.querySelector('.cat-actions').getBoundingClientRect().bottom);}
             return Array.from(groups.values()).some(a=>a.length>1)&&Array.from(groups.values()).every(a=>Math.max(...a)-Math.min(...a)<1.1);})()
            """
        );
        checks["pageFitsAt125"] = await Is("document.documentElement.scrollWidth<=window.innerWidth+1");
        checks["sharedFilterAppearance"] = await Is(
            """
            (()=>{const base=document.querySelector('#catQuery');
             const keys=['backgroundColor','borderTopColor','borderTopWidth','borderTopLeftRadius','minHeight','fontSize','color'];
             return ['ndcQuery','ndcGameWords','ndcGame','ndcSort','viewHistorySearch','viewHistoryFrom','viewHistoryGame','catFilterLink']
              .every(id=>keys.every(key=>getComputedStyle(document.getElementById(id))[key]===getComputedStyle(base)[key]));})()
            """
        );
        checks["collectionFiltersFitAt125"] = await Is(
            """
            (()=>{const catalog=document.querySelector('#catalog'),collections=document.querySelector('#deckCollections');
             catalog.hidden=true;collections.hidden=false;
             try{const fields=[...collections.querySelectorAll('#ndcFilters input:not([type=checkbox]),#ndcFilters select')];
              const bounds=collections.getBoundingClientRect();
              return fields.every(e=>{const r=e.getBoundingClientRect();return r.width>0&&r.left>=bounds.left&&r.right<=bounds.right&&r.height>=39;})
               &&document.documentElement.scrollWidth<=window.innerWidth+1;
             }finally{collections.hidden=true;catalog.hidden=false;}})()
            """
        );
        checks["sidebarNoHorizontalScroll"] = await Is(
            """
            (()=>{const panel=document.querySelector('.rail'),scroll=document.getElementById('railScroll');
             const ids=Array.from({length:14},(_,i)=>'sidebar-qa-'+i);
             for(const id of ids){sidebarRequested.add(id);games[id]='A very long game title for the Nexus Deck sidebar preview '+id;}
             drawSidebarGames(ids);
             scroll.scrollTop=70;
             return scroll.scrollTop>0&&scroll.scrollWidth===scroll.clientWidth&&panel.scrollWidth===panel.clientWidth&&
              getComputedStyle(scroll).scrollbarWidth==='none'&&document.getElementById('settings').getBoundingClientRect().bottom<=innerHeight+1;})()
            """
        );
        checks["sidebarLongNameMovesOnlyOnHover"] = await Is(
            """
            (()=>{const row=document.querySelector('#games button'),name=row.querySelector('.game-name-text');
             const initiallyStill=name.getAnimations().length===0;
             row.dispatchEvent(new PointerEvent('pointerover',{bubbles:true,pointerType:'mouse'}));
             const moves=name.getAnimations().length===1&&row.classList.contains('name-scrolling');
             row.dispatchEvent(new PointerEvent('pointerout',{bubbles:true,pointerType:'mouse'}));
             return initiallyStill&&moves&&name.getAnimations().length===0&&!row.classList.contains('name-scrolling');})()
            """
        );
        checks["sidebarCompactKeepsGameIconsAndNames"] = await Is(
            """
            (()=>{const toggle=document.getElementById('railToggle'),before=document.querySelector('.rail').clientWidth;
             const row=document.querySelector('#games button');toggle.click();
             return toggle.getAttribute('aria-expanded')==='false'&&document.querySelector('.rail').clientWidth<before
               &&row.querySelector('.rail-game-icon').getBoundingClientRect().width>0&&row.getAttribute('aria-label')===row.title
               &&row.getAttribute('aria-label').startsWith('A very long game title')
               &&JSON.parse(DeckDiskStorage.preferences.getItem('deckViewPreferences')).sidebarMode==='compact';})()
            """
        );
        checks["sidebarExpandsAndSaves"] = await Is(
            """
            (()=>{const toggle=document.getElementById('railToggle');toggle.click();
             return toggle.getAttribute('aria-expanded')==='true'&&!document.body.classList.contains('rail-compact')
               &&JSON.parse(DeckDiskStorage.preferences.getItem('deckViewPreferences')).sidebarMode==='expanded';})()
            """
        );
        await core.CallDevToolsProtocolMethodAsync(
            "Emulation.setEmulatedMedia",
            "{\"features\":[{\"name\":\"prefers-reduced-motion\",\"value\":\"reduce\"}]}"
        );
        for (int i = 0; i < 20 && !await Is("matchMedia('(prefers-reduced-motion: reduce)').matches"); i++)
            await Task.Delay(30);
        await Task.Delay(100);
        checks["sidebarReducedMotionShowsFullTitle"] = await Is(
            """
            (()=>{const row=document.querySelector('#games button');row.dispatchEvent(new PointerEvent('pointerover',{bubbles:true,pointerType:'mouse'}));
             return matchMedia('(prefers-reduced-motion: reduce)').matches&&row.title===row.getAttribute('aria-label')&&
              row.querySelector('.game-name-text').getAnimations().length===0;})()
            """
        );
        checks["keyboardBackPreservesTextEditing"] = await Is(
            """
            (()=>{selectView('library',true);document.querySelector('#nav [data-view=history]').click();
             const search=$('viewHistorySearch');search.focus();search.value='typing';
             const e=new KeyboardEvent('keydown',{key:'Backspace',bubbles:true,cancelable:true});search.dispatchEvent(e);
             return !e.defaultPrevented&&view==='history'&&document.activeElement===search;})()
            """
        );
        checks["escapeClosesOnlyTopOverlay"] = await Is(
            """
            (()=>{settings();const d=$('dialog');
             const e=new KeyboardEvent('keydown',{key:'Escape',bubbles:true,cancelable:true});d.dispatchEvent(e);
             return e.defaultPrevented&&!d.open&&view==='history';})()
            """
        );
        checks["backspaceReturnsToPreviousSection"] = await Is(
            """
            (()=>{document.querySelector('#nav [data-view=history]').focus();
             const e=new KeyboardEvent('keydown',{key:'Backspace',bubbles:true,cancelable:true});document.activeElement.dispatchEvent(e);
             return e.defaultPrevented&&view==='library'&&document.querySelector('#nav [data-view=library]').matches(':focus');})()
            """
        );
        await Js(
            "document.querySelector('#nav [data-view=updates]').click();document.querySelector('#nav [data-view=updates]').focus();"
        );
        await core.CallDevToolsProtocolMethodAsync(
            "Input.dispatchKeyEvent",
            JsonSerializer.Serialize(
                new
                {
                    type = "rawKeyDown",
                    modifiers = 1,
                    key = "ArrowLeft",
                    code = "ArrowLeft",
                    windowsVirtualKeyCode = 37,
                }
            )
        );
        await core.CallDevToolsProtocolMethodAsync(
            "Input.dispatchKeyEvent",
            JsonSerializer.Serialize(
                new
                {
                    type = "keyUp",
                    modifiers = 1,
                    key = "ArrowLeft",
                    code = "ArrowLeft",
                    windowsVirtualKeyCode = 37,
                }
            )
        );
        checks["altLeftReturnsToPreviousSection"] = await Is("view==='library'");
        checks["navigationHonorsModalCancelHandler"] = await Is(
            """
            (()=>{const guard=document.createElement('dialog');
             document.body.append(guard);guard.addEventListener('cancel',e=>e.preventDefault());guard.showModal();
             try{guard.dispatchEvent(new KeyboardEvent('keydown',{key:'Backspace',bubbles:true,cancelable:true}));return guard.open;}
             finally{guard.close();guard.remove();}})()
            """
        );
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "qa-layout.json"), JsonSerializer.Serialize(checks));
    }
}
