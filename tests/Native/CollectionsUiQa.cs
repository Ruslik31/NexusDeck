using System.Text.Json;

sealed partial class Deck
{
    async Task VerifyCollectionsUi()
    {
        var core = main.CoreWebView2;
        var checks = await VerifyCollectionData();
        async Task<bool> Wait(string script)
        {
            for (int i = 0; i < 80; i++)
            {
                if (await core.ExecuteScriptAsync(script) == "true")
                    return true;
                await Task.Delay(250);
            }
            return false;
        }
        await core.ExecuteScriptAsync("document.querySelector('#nav [data-view=collections]').click()");
        checks["onlyCollectionsVisible"] = await Wait(
            "!document.querySelector('#deckCollections').hidden && document.querySelector('#catalog').hidden && document.querySelector('.collection').hidden && document.querySelector('.hero').hidden"
        );
        checks["realCatalogCards"] = await Wait("document.querySelectorAll('#ndcList .ndc-card').length>=2");
        if (checks["realCatalogCards"])
        {
            checks["sharedCollectionPager"] = await Wait(
                """
                (()=>{const fields=[...document.querySelectorAll('#ndcTop .catalog-jump input,#ndcBottom .catalog-jump input')];
                 const reference=getComputedStyle(document.querySelector('#catPageInputTop'));
                 return fields.length===2&&fields.every(e=>e.type==='text'&&e.inputMode==='numeric'&&e.value==='1'
                  &&e.closest('form').querySelector('[data-page-total]').textContent.trim().length>0
                  &&['backgroundColor','borderTopLeftRadius','minHeight'].every(k=>getComputedStyle(e)[k]===reference[k]));})()
                """
            );
            checks["collectionPagerRejectsInvalidInput"] = await Wait(
                """
                (()=>{const input=document.querySelector('#ndcTop .catalog-jump input');if(!input)return false;
                 input.value='1e2';input.form.dispatchEvent(new Event('submit',{cancelable:true}));
                 const rejected=input.getAttribute('aria-invalid')==='true';
                 input.value='1';input.dispatchEvent(new Event('input'));
                 return rejected&&!input.hasAttribute('aria-invalid')&&document.querySelectorAll('#ndcList .ndc-card').length>=2;})()
                """
            );
            await core.ExecuteScriptAsync(
                "(()=>{const n=document.querySelector('#ndcTop .catalog-jump input');if(n){n.value='2';n.form.requestSubmit();}})()"
            );
            checks["collectionPagerOpensRequestedPage"] = await Wait(
                "[...document.querySelectorAll('#ndcTop .catalog-jump input,#ndcBottom .catalog-jump input')].filter(e=>e.value==='2').length===2"
            );
            await core.ExecuteScriptAsync("document.querySelector('#ndcTop button')?.click()");
            checks["collectionPagerReturnsToFirstPage"] = await Wait(
                "document.querySelector('#ndcTop .catalog-jump input')?.value==='1' && document.querySelectorAll('#ndcList .ndc-card').length>=2"
            );
            checks["collectionCardsSeparateStats"] = await Wait(
                "!!document.querySelector(\'#ndcList .ndc-identity\') && !!document.querySelector(\'#ndcList .ndc-stats .ndc-chip\') && getComputedStyle(document.querySelector(\'#ndcList .ndc-summary\')).webkitLineClamp===\'5\'"
            );
            checks["collectionCoversUniform"] = await Wait(
                "[...document.querySelectorAll(\'#ndcList .ndc-art\')].every(e=>Math.abs(e.clientWidth/e.clientHeight-16/9)<0.035)"
            );
            await core.ExecuteScriptAsync(
                "(()=>{const card=document.querySelectorAll('#ndcList .ndc-card .ndc-link')[5]||document.querySelector('#ndcList .ndc-card .ndc-link');card.scrollIntoView({block:'center',behavior:'instant'});window.qaOpenedFromList={card,y:scrollY};card.click();})()"
            );
            checks["collectionListOpensDetail"] = await Wait(
                "!document.querySelector('#ndcDetail').hidden&&document.querySelector('#ndcDetail > [data-collection-back]')!==null"
            );
            await core.ExecuteScriptAsync(
                "document.querySelector('#ndcDetail > [data-collection-back]').dispatchEvent(new KeyboardEvent('keydown',{key:'Backspace',bubbles:true,cancelable:true}))"
            );
            checks["collectionListRestoresScrollAndFocus"] = await Wait(
                "document.activeElement===window.qaOpenedFromList.card&&Math.abs(scrollY-window.qaOpenedFromList.y)<2 && document.querySelector('#ndcDetail').hidden"
            );
            await core.ExecuteScriptAsync(
                "document.querySelector('#ndcList .ndc-actions button:last-child').click();document.querySelector('#ndcSaved').click()"
            );
            checks["savedLocally"] = await Wait(
                "document.querySelectorAll('#ndcList .ndc-card').length===1 && document.querySelector('#ndcList .ndc-actions button:last-child').getAttribute('aria-pressed')==='true'"
            );
        }
        await core.ExecuteScriptAsync(
            "window.DeckCollections.openLink({game:'skyrimspecialedition',slug:'qdurkx',name:'Gate To Sovngarde'})"
        );
        checks["realCollectionDetail"] = await Wait(
            "document.querySelector('#ndcDetail h1')?.textContent.includes('Sovngarde')"
        );
        if (checks["realCollectionDetail"])
        {
            checks["collectionDownloadControls"] = await Wait(
                "!!document.querySelector(\'#ndcDetail .ndc-batch button.primary\') && document.querySelector(\'#ndcDetail .ndc-batch input\')?.checked===true"
            );
            var revision = await QueryCollection("skyrimspecialedition", "qdurkx", 119, default);
            await VerifyCollectionArchives(checks, revision);
            var head = await QueryCollection("skyrimspecialedition", "qdurkx", 0, default);
            Send(
                new
                {
                    type = "collectionDownloads",
                    rows = new[]
                    {
                        new
                        {
                            id = "qa",
                            game = "skyrimspecialedition",
                            slug = "qdurkx",
                            name = head.card.name,
                            revision = head.selected.revision,
                            total = 10,
                            success = 3,
                            finished = 3,
                            state = "active",
                            current = "archive.zip",
                            code = "",
                            hasFolder = true,
                            issueCount = 0,
                            issues = Array.Empty<object>(),
                            loaded = 50,
                            expected = 100,
                        },
                    },
                }
            );
            checks["collectionShowsCountAndProgress"] = await Wait(
                "document.querySelector(\'#ndcDetail .ndc-batch progress\')?.value===35 && document.querySelector(\'#ndcDetail .ndc-download-stat\')?.textContent.includes(\'3 / 10\')"
            );
            await core.ExecuteScriptAsync("openDownloads()");
            checks["collectionProgressVisibleInQueue"] = await Wait(
                "document.querySelector(\'#collectionDownloadRows progress\')?.value===35"
            );
            await core.ExecuteScriptAsync("document.querySelector(\'#dialog\').close()");
            checks["revisionChoices"] = await Wait(
                "document.querySelector('#ndcDetail .ndc-detail-tools select')?.options.length>1"
            );
            checks["formattedDescription"] = await Wait(
                "document.querySelector('#ndcDetail .cat-text h3,#ndcDetail .cat-text ul,#ndcDetail .cat-text strong')!==null"
            );
            checks["collectionDescriptionTabDefault"] = await Wait(
                """
                (()=>{const tabs=[...document.querySelectorAll('#ndcDetail [role=tab]')];
                 return tabs.length===3&&tabs.every((tab,i)=>{const panel=document.getElementById(tab.getAttribute('aria-controls'));
                  return panel?.getAttribute('aria-labelledby')===tab.id&&panel.hidden===(i!==0)&&tab.tabIndex===(i===0?0:-1)&&tab.getAttribute('aria-selected')===String(i===0);});})()
                """
            );
            await core.ExecuteScriptAsync(
                "(()=>{const tab=document.querySelector('#ndc-tab-description');tab.focus();tab.dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowRight',bubbles:true}));})()"
            );
            checks["collectionChangelogKeyboardTab"] = await Wait(
                "document.activeElement?.id==='ndc-tab-changelog'&&!document.querySelector('#ndc-panel-changelog').hidden&&document.querySelector('#ndc-panel-changelog').textContent.trim().length>0&&document.querySelector('#ndc-panel-description').hidden"
            );
            await core.ExecuteScriptAsync(
                "document.activeElement.dispatchEvent(new KeyboardEvent('keydown',{key:'End',bubbles:true}))"
            );
            checks["nativeModList"] = await Wait(
                "(()=>{const panel=document.querySelector('#ndc-panel-mods');const item=panel.querySelector('.ndc-native-search + div .ndc-row .ndc-link');return document.activeElement?.id==='ndc-tab-mods'&&!panel.hidden&&item?.getClientRects().length>0&&!item.closest('details');})()"
            );
            checks["detailSearch"] = await Wait(
                "(()=>{const q=document.querySelector('#ndcDetail .ndc-native-search input');if(!q)return false;q.value='nothing-qa-5373429';q.dispatchEvent(new Event('input'));return document.querySelector('#ndcDetail .ndc-native-search + div .ndc-row .ndc-link')===null;})()"
            );
            await core.ExecuteScriptAsync(
                "document.querySelector('#ndc-tab-description').click();document.querySelector('#ndc-tab-mods').click()"
            );
            checks["collectionTabPreservesFilter"] = await Wait(
                "document.querySelector('#ndc-panel-mods input')?.value==='nothing-qa-5373429' && !document.querySelector('#ndc-panel-mods .ndc-native-search + div .ndc-row .ndc-link')"
            );
            await core.ExecuteScriptAsync(
                "(()=>{const rev=document.querySelector('#ndcDetail .ndc-detail-tools select');const target=[...rev.options].find(o=>o.value!==rev.value);window.qaCollectionRevision=target.value;rev.value=target.value;rev.dispatchEvent(new Event('change'));})()"
            );
            checks["collectionRevisionPreservesSelectedTab"] = await Wait(
                "document.querySelector('#ndcDetail .ndc-detail-tools select')?.value===window.qaCollectionRevision && document.querySelector('#ndc-panel-mods')?.hidden===false && document.querySelector('#ndc-panel-mods input')?.value==='nothing-qa-5373429'"
            );
        }
        await core.ExecuteScriptAsync(
            "document.querySelector('#ndcAdult').checked=true;window.DeckCollections.openLink({game:'skyrimspecialedition',slug:'xxsqm4',name:'Immersive & Adult'})"
        );
        checks["markdownLiveCard"] = await Wait(
            "document.querySelector('#ndcDetail h1')?.textContent.includes('Immersive & Adult')===true"
        );
        if (checks["markdownLiveCard"])
        {
            checks["markdownLiveDisclosures"] = await Wait(
                "document.querySelectorAll('#ndcDetail .cat-text details>summary').length>=20"
            );
            checks["markdownNoLiteralDelimiters"] = await Wait(
                "!/<\\/?(?:details|summary)|&#x20;|^#{2,6}\\s*$/im.test([...document.querySelectorAll('#ndcDetail .cat-text')].map(e=>e.textContent).join('\\n'))"
            );
            checks["markdownLinkedBanner"] = await Wait(
                "!!document.querySelector('#ndcDetail .cat-text a[href^=\"https://www.patreon.com/\"] img')"
            );
            checks["markdownEmbeddedImages"] = await Wait(
                "[...document.querySelectorAll('#ndcDetail .cat-text img')].some(x=>new URL(x.src).hostname==='media.discordapp.net')&&!!document.querySelector('#ndcDetail .cat-text .nd-description-image img')"
            );
            await core.ExecuteScriptAsync("document.querySelector('#ndcDetail .cat-text details>summary')?.click()");
            checks["markdownDisclosuresToggle"] = await Wait(
                "document.querySelector('#ndcDetail .cat-text details')?.open===true"
            );
            checks["markdownExternalMediaAllowlist"] = await Wait(
                "NexusDescription.collectionImageUrl('https://cdn.discordapp.com/attachments/1/2/example.gif').length>0&&!NexusDescription.collectionImageUrl('https://cdn.discordapp.com.evil.example/attachments/1/2/example.gif')&&!NexusDescription.collectionImageUrl('https://cdn.discordapp.com/elsewhere/example.gif')"
            );
        }
        if (checks["markdownLiveCard"])
        {
            await core.ExecuteScriptAsync(
                "scrollBy(0,document.querySelector('.ndc-tabs-anchor').getBoundingClientRect().top+600)"
            );
            checks["collectionTabsStayVisibleWhileReading"] = await Wait(
                "document.querySelector('.ndc-tabs-anchor').getBoundingClientRect().top < -200 && Math.abs(document.querySelector('.ndc-tabs').getBoundingClientRect().top)<3"
            );
            await core.ExecuteScriptAsync("document.querySelector('#ndc-tab-mods').click()");
            checks["collectionModsOpenAtTopAfterReading"] = await Wait(
                "!document.querySelector('#ndc-panel-mods').hidden&&document.querySelector('#ndc-panel-mods .ndc-native-search').getBoundingClientRect().top>0&&document.querySelector('#ndc-panel-mods .ndc-native-search').getBoundingClientRect().top<innerHeight"
            );
            checks["collectionBackspaceDoesNotLeaveSearch"] = await Wait(
                "(()=>{const q=document.querySelector('#ndc-panel-mods input');q.focus();return q.dispatchEvent(new KeyboardEvent('keydown',{key:'Backspace',bubbles:true,cancelable:true}))&&!document.querySelector('#ndcDetail').hidden;})()"
            );
            await core.ExecuteScriptAsync(
                "(()=>{const tab=document.querySelector('#ndc-tab-mods');tab.focus();tab.dispatchEvent(new KeyboardEvent('keydown',{key:'Backspace',bubbles:true,cancelable:true}));})()"
            );
            checks["collectionBackspaceReturnsToPreviousCollection"] = await Wait(
                "document.querySelector('#ndcDetail h1')?.textContent.includes('Sovngarde')"
            );
            await core.ExecuteScriptAsync(
                "document.querySelector('#ndc-tab-mods')?.dispatchEvent(new KeyboardEvent('keydown',{key:'Backspace',bubbles:true,cancelable:true}))"
            );
            checks["collectionBackspaceReturnsToCollectionList"] = await Wait(
                "document.querySelector('#ndcDetail').hidden&&!document.querySelector('#ndcCatalog').hidden"
            );
        }
        await core.ExecuteScriptAsync("document.querySelector('#ndcAdult').checked=false");
        var mod = await FindLinkedCard("skyrimspecialedition", 178689, default);
        var allForMod = await QueryCollections("skyrimspecialedition", "", "likes", 0, mod.mod.uid, default, "any");
        await core.ExecuteScriptAsync("showCatalogDetails(" + JsonSerializer.Serialize(mod, json) + ",'collections')");
        checks["collectionsInModCard"] = await Wait("document.querySelectorAll('#mod-tab-panel .ndc-card').length>0");
        if (checks["collectionsInModCard"])
        {
            checks["modCollectionsIncludeAdultWithoutCatalogOptIn"] = await Wait(
                "!document.querySelector('#ndcAdult').checked&&!!document.querySelector('#mod-tab-panel .ndc-card .ndc-adult')"
            );
            var count = allForMod.total.ToString(System.Globalization.CultureInfo.InvariantCulture);
            checks["modCollectionsShowUnfilteredApiCount"] = await Wait(
                "document.querySelector('#mod-tab-panel [role=status]')?.textContent.includes(new Intl.NumberFormat(DeckLocale.language).format("
                    + count
                    + "))"
            );
            checks["modCollectionsPaginateAllResults"] = await Wait(
                "document.querySelector('#mod-tab-panel .catalog-jump input')?.value==='1'&&!document.querySelector('#mod-tab-panel nav.catalog-pages').hidden"
            );
            await core.ExecuteScriptAsync(
                "document.querySelector('#mod-tab-panel .ndc-card:has(.ndc-adult) .ndc-link')?.click()"
            );
            checks["collectionOpenedFromMod"] = await Wait(
                "!document.querySelector('#ndcDetail').hidden && !document.querySelector('#dialog').open && document.querySelector('#ndcDetail h1')!==null && !!document.querySelector('#ndcDetail .ndc-hero .ndc-adult') && !document.querySelector('#ndcAdult').checked"
            );
            if (checks["collectionOpenedFromMod"])
            {
                await core.ExecuteScriptAsync(
                    "(()=>{const rev=document.querySelector('#ndcDetail .ndc-detail-tools select');const target=[...rev.options].find(o=>o.value!==rev.value);if(!target)return;window.qaScopedRevision=target.value;rev.value=target.value;rev.dispatchEvent(new Event('change'));})()"
                );
                checks["modCollectionRevisionKeepsScopedAccess"] = await Wait(
                    "window.qaScopedRevision&&document.querySelector('#ndcDetail .ndc-detail-tools select')?.value===window.qaScopedRevision&&!document.querySelector('#ndcAdult').checked"
                );
                await core.ExecuteScriptAsync(
                    "document.querySelector('#ndc-tab-description')?.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',bubbles:true,cancelable:true}))"
                );
                checks["backToMod"] = await Wait(
                    "document.querySelector('#dialog').open && document.querySelector('#mod-tab-collections')?.getAttribute('aria-selected')==='true' && !document.querySelector('#ndcAdult').checked"
                );
            }
        }
        await core.ExecuteScriptAsync(
            "if(document.querySelector('#dialog').open)document.querySelector('#dialog').close()"
        );
        checks["unsafeCollectionLinksRejected"] = await Wait(
            "!window.DeckCollections.collectionLink('https://www.nexusmods.com.evil.example/games/skyrimspecialedition/collections/qdurkx')"
        );
        await core.ExecuteScriptAsync("document.querySelector('#nav [data-view=library]').click()");
        checks["canReturnToLibrary"] = await Wait(
            "document.querySelector('#deckCollections').hidden && !document.querySelector('.collection').hidden"
        );
        File.WriteAllText(
            Path.Combine(AppContext.BaseDirectory, "qa-collections-ui.json"),
            JsonSerializer.Serialize(checks, json)
        );
    }
}
