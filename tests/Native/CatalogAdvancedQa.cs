using System.Text.Json;

sealed partial class Deck
{
    async Task VerifyCatalogAdvanced()
    {
        var core = main.CoreWebView2;
        async Task<JsonElement> Js(string js) =>
            JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(js));
        async Task<bool> Is(string js) => (await Js(js)).ValueKind == JsonValueKind.True;
        async Task<bool> Until(string js)
        {
            for (int i = 0; i < 80; i++)
            {
                if (await Is(js))
                    return true;
                await Task.Delay(130);
            }
            return false;
        }
        var checks = new Dictionary<string, bool>();
        await Js("selectView('catalog',true);pickCatalogGame('skyrimspecialedition','Skyrim Special Edition');");
        checks["serverFacets"] = await Until(
            "!advancedFacetLoading&&!advancedFacetError&&advancedFacets.categories?.some(x=>x.value==='User Interface')&&advancedFacets.languages?.some(x=>x.value==='English')&&advancedFacets.tags?.some(x=>x.value==='Translation')"
        );
        await Js(
            """
            (()=>{ $('catAdvanced').click();
             for(const [k,v] of [['categories','User Interface'],['categories','NPC'],['languages','English'],['languages','Russian'],['excludeTags','Translation']]){
              [...document.querySelectorAll('#filterChoice-'+k+' input[type=checkbox]')].find(x=>x.dataset.value===v)?.click();
             }
             const min=document.querySelector('[name=downloadsMin]');min.value='1000';min.dispatchEvent(new Event('input'));
             const max=document.querySelector('[name=downloadsMax]');max.value='100000';max.dispatchEvent(new Event('input'));
             document.querySelector('[name=updated]').click();$('catFilterApply').click();
            })()
            """
        );
        checks["multipleCheckboxesApplied"] = await Is(
            "advancedFilters.categories?.length===2&&advancedFilters.languages?.length===2&&advancedFilters.excludeTags?.[0]==='Translation'&&advancedFilters.updated&&advancedFilters.downloadsMin===1000&&advancedFilters.downloadsMax===100000"
        );
        checks["liveFilteredResults"] = await Until(
            "!catBusy&&!catHasError&&catRows.length>0&&catRows.every(x=>['NPC','User Interface'].includes(x.category)&&!x.tags.includes('Translation')&&x.downloads>=1000&&x.downloads<=100000)"
        );
        checks["filterChips"] = await Is(
            "$('catAdvancedSummary').children.length===7&&!$('catFilterDialog').open&&catPage===0"
        );
        checks["persisted"] = await Is(
            "JSON.parse(localStorage.getItem(catalogPrefsKey)).advanced.categories.length===2"
        );
        await Js(
            """
            (()=>{ $('catAdvanced').click();
             const max=document.querySelector('[name=downloadsMax]');max.value='10';max.dispatchEvent(new Event('input'));$('catFilterApply').click();
            })()
            """
        );
        checks["invalidRangeStaysOpen"] = await Is(
            "$('catFilterDialog').open&&!$('catFilterError').hidden&&advancedFilters.downloadsMax===100000"
        );
        await Js("$('catFilterClose').click();");
        checks["cancelDoesNotApply"] = await Is("!$('catFilterDialog').open&&advancedFilters.downloadsMax===100000");
        await Js(
            """
            (()=>{$('catAdvanced').click();$('catFilterReset').click();
             for(const [k,text] of [['title','SkyUI'],['author','SkyUI'],['uploader','SkyUI'],['description','inventory']]){
              const input=document.querySelector('#catFilterInputs [name='+k+']');input.value=text;input.dispatchEvent(new Event('input'));
             }
             const ck=document.querySelector('[name=vortex]');ck.click();$('catFilterApply').click();
            })()
            """
        );
        checks["fieldsUseServer"] = await Until(
            "!catBusy&&!catHasError&&lastCatalogQuery.advanced.title==='SkyUI'&&lastCatalogQuery.advanced.uploader==='SkyUI'"
        );
        await Js("$('catAdvancedSummary').querySelector('button').click();");
        checks["removeIndividual"] = await Is(
            "!advancedFilters.title&&advancedFilters.description==='inventory'&&advancedFilters.vortex"
        );
        await Js(
            """
            (()=>{$('catAdvanced').click();$('catFilterReset').click();
             for(const [k,v] of [['sizeMin',100],['sizeMax',150]]){
              const x=document.querySelector('[name='+k+']');x.value=v;x.dispatchEvent(new Event('input'));
             }
             $('catFilterApply').click();
            })()
            """
        );
        checks["livePrimaryFileSize"] = await Until(
            "!catBusy&&!catHasError&&catRows.length>0&&catRows.every(x=>x.fileSizeKb>=100000&&x.fileSizeKb<=150000)"
        );
        await Js(
            """
            (()=>{$('catAdvanced').click();
             $('catFilterLink').value='https://outside.test/mods?title=unsafe';
             $('catFilterImport').click();
            })()
            """
        );
        checks["rejectsExternalFilterLinks"] = await Is(
            "$('catFilterImportStatus').dataset.error==='true'&&advancedImport===null&&advancedDraft.sizeMin===100"
        );
        await Js(
            """
            (()=>{const input=$('catFilterLink');
             input.value='https://www.nexusmods.com/games/fallout4/mods?categoryName=Weapons&categoryName=Armour&languageName=English&tag=Lore-Friendly&excludedTag=Translation&minFileSize=1&maxFileSize=512000&minDownloads=1000&sort=downloads&sortDirection=ASC&timeRange=365&unknown=demo';
             input.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true}));
            })()
            """
        );
        checks["siteLinkPreviewsMultipleFilters"] = await Is(
            """
            $('catFilterDialog').open&&catGame==='skyrimspecialedition'&&advancedImport.game==='fallout4'
            &&advancedDraft.categories.join('|')==='Weapons|Armour'&&advancedDraft.languages[0]==='English'
            &&advancedDraft.includeTags[0]==='Lore-Friendly'&&advancedDraft.excludeTags[0]==='Translation'
            &&document.querySelector('[name=sizeMin]').value==='0.001'&&document.querySelector('[name=sizeMax]').value==='512'
            &&document.querySelector('[name=downloadsMin]').value==='1000'&&document.querySelector('[name=timeDays]').value==='365'
            &&$('catFilterImportStatus').textContent.includes('unknown')
            """
        );
        await Js("$('catFilterClose').click()");
        checks["cancelImportLeavesCurrentFilters"] = await Is(
            "catGame==='skyrimspecialedition'&&advancedFilters.sizeMin===100"
        );
        await Js(
            """
            (()=>{$('catAdvanced').click();
             $('catFilterLink').value='https://www.nexusmods.com/games/fallout4/mods?categoryName=Weapons&sort=downloads&sortDirection=ASC&minDownloads=1000&timeRange=365';
             $('catFilterImport').click();$('catFilterApply').click();
            })()
            """
        );
        checks["importUpdatesGameAndSendsFilteredRequest"] = await Is(
            """
            !$('catFilterDialog').open&&lastCatalogQuery.game==='fallout4'&&lastCatalogQuery.sort==='downloads'&&lastCatalogQuery.advanced.sortDirection==='ASC'
            &&lastCatalogQuery.advanced.timeDays===365&&lastCatalogQuery.advanced.categories[0]==='Weapons'
            """
        );
        checks["importedFiltersReturnLiveSortedMods"] = await Until(
            """
            !catBusy&&!catHasError&&catRows.length>0&&catRows.every((x,i)=>x.mod.game==='fallout4'&&x.category==='Weapons'&&x.downloads>=1000&&(!i||x.downloads>=catRows[i-1].downloads))
            """
        );
        Width = 900;
        await Js("$('catAdvanced').click();");
        checks["narrowDialogFits"] = await Is(
            "(()=>{const r=$('catFilterDialog').getBoundingClientRect();return r.left>=0&&r.right<=innerWidth&&r.top>=0&&r.bottom<=innerHeight;})()"
        );
        await Js("$('catFilterClose').click();$('catReset').click();");
        checks["globalReset"] = await Is("$('catAdvancedSummary').hidden&&Object.keys(advancedFilters).length===0");
        File.WriteAllText(
            Path.Combine(AppContext.BaseDirectory, "qa-catalog-filters.json"),
            JsonSerializer.Serialize(checks)
        );
    }
}
