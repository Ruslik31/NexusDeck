using System.Text.Json;

sealed partial class Deck
{
    async Task VerifyModRelations()
    {
        var core = main.CoreWebView2;
        var checks = new Dictionary<string, bool>();
        var diag = new Dictionary<string, object>();
        async Task<JsonElement> Wait(string script)
        {
            JsonElement value = default;
            for (var i = 0; i < 120; i++)
            {
                value = JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(script));
                if (value.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.False))
                    return value;
                await Task.Delay(250);
            }
            return value;
        }
        async Task<string> Status() =>
            await core.ExecuteScriptAsync("document.querySelector('.mod-relations')?.dataset.state||''");
        var sample = new Entry("7318624284988", "SkyUI", "skyrimspecialedition", 12604);
        library.Add(sample);
        await core.ExecuteScriptAsync("showModFromLibrary(" + JsonSerializer.Serialize(sample, json) + ")");
        // Exercise rapidly switching tabs before the network response then returning.
        await core.ExecuteScriptAsync(
            "document.getElementById('mod-tab-translations').click();document.getElementById('mod-tab-dependents').click();document.getElementById('mod-tab-translations').click();"
        );
        checks["translationSource"] =
            (await Wait("document.querySelector('.mod-rel-action button')!==null")).ValueKind == JsonValueKind.True;
        diag["translationState"] = await Status();
        diag["translations"] = await core.ExecuteScriptAsync(
            "[...document.querySelectorAll('.mod-rel-row.translation:not(.mod-rel-headers)')].slice(0,3).map(x=>x.innerText.replace(/\\s+/g,' '))"
        );
        checks["translationLanguageAndAuthor"] =
            (
                await core.ExecuteScriptAsync(
                    "[...document.querySelectorAll('.mod-rel-language')].some(x=>x.textContent.includes('French')&&!!x.querySelector('small')?.textContent)"
                )
            ) == "true";
        checks["collectionTabWired"] =
            (await core.ExecuteScriptAsync("!!document.getElementById('mod-tab-collections')")) == "true";
        // A real click must resolve the translation, not the parent, and reach the existing picker or queue.
        if (checks["translationSource"])
        {
            await core.ExecuteScriptAsync("document.querySelector('.mod-rel-action button').click()");
            var quick = await Wait("window.qaCatalogQuick||null");
            checks["translationQuickReusesPicker"] =
                quick.ValueKind == JsonValueKind.Object
                && S(quick, "uid") != sample.uid
                && (Child(quick, "choose").ValueKind == JsonValueKind.True || CatNumber(quick, "fileId") > 0);
            checks["quickRespondsFromOpenSheet"] =
                (
                    await core.ExecuteScriptAsync(
                        "modSheet?.tab==='files'&&modSheet?.c.mod.uid!=='7318624284988'||!!document.querySelector('.nd-dep-dialog[open]')||window.qaCatalogQuick?.fileId>0&&!window.qaCatalogQuick?.choose&&!window.qaCatalogQuick?.requirements"
                    )
                ) == "true";
            diag["quickChoice"] =
                quick.ValueKind == JsonValueKind.Object
                    ? new
                    {
                        uid = S(quick, "uid"),
                        choose = Child(quick, "choose").ValueKind == JsonValueKind.True,
                        requirements = Child(quick, "requirements").ValueKind == JsonValueKind.True,
                        error = S(quick, "error"),
                    }
                    : new
                    {
                        uid = "",
                        choose = false,
                        requirements = false,
                        error = "",
                    };
        }
        else
        {
            checks["translationQuickReusesPicker"] = false;
            checks["quickRespondsFromOpenSheet"] = false;
        }
        await core.ExecuteScriptAsync(
            "window.qaCatalogQuick=null;document.querySelector('.nd-dep-dialog[open]')?.close();showModFromLibrary("
                + JsonSerializer.Serialize(sample, json)
                + ",'translations')"
        );
        var french = await Wait(
            "[...document.querySelectorAll('.mod-rel-row.translation:not(.mod-rel-headers)')].find(x=>x.querySelector('.mod-rel-language')?.firstElementChild?.textContent==='French')?.querySelector('button.secondary')?.click() ?? !!document.querySelector('.mod-rel-action button:disabled')"
        );
        var variant = await Wait("window.qaCatalogQuick||null");
        checks["translationAlternativesOpenFiles"] =
            french.ValueKind == JsonValueKind.True
            && variant.ValueKind == JsonValueKind.Object
            && Child(variant, "choose").ValueKind == JsonValueKind.True
            && await core.ExecuteScriptAsync(
                "modSheet?.tab==='files'&&modSheet?.c.mod.modId===95367&&document.querySelectorAll('#mod-tab-panel .mod-file').length>=2"
            ) == "true";
        await core.ExecuteScriptAsync(
            "document.querySelector('.nd-dep-dialog[open]')?.close();showModFromLibrary("
                + JsonSerializer.Serialize(sample, json)
                + ",'dependents')"
        );
        checks["dependentsSource"] =
            (await Wait("document.querySelector('.mod-rel-row.dependent:not(.mod-rel-headers)')!==null")).ValueKind
            == JsonValueKind.True;
        diag["dependentsState"] = await Status();
        if (checks["dependentsSource"])
        {
            string data =
                "document.querySelector('.mod-rel-row.dependent:not(.mod-rel-headers) .mod-rel-title')?.textContent||null";
            var first = await core.ExecuteScriptAsync(data);
            await core.ExecuteScriptAsync("document.querySelector('.mod-rel-pager button:last-child').click()");
            checks["secondPage"] =
                (
                    await Wait("document.querySelector('.mod-rel-pagenumber')?.textContent.startsWith('2 /')||false")
                ).ValueKind == JsonValueKind.True
                && await core.ExecuteScriptAsync(data) != first;
            await core.ExecuteScriptAsync(
                "(()=>{const form=document.querySelector('.mod-rel-search');form.querySelector('input').value='mcm';form.dispatchEvent(new Event('submit',{cancelable:true,bubbles:true}));})()"
            );
            checks["searchByName"] =
                (
                    await Wait(
                        "document.querySelector('.mod-relations')?.dataset.state==='ok'&&[...document.querySelectorAll('.mod-rel-title')].every(x=>x.textContent.toLowerCase().includes('mcm'))"
                    )
                ).ValueKind == JsonValueKind.True;
            diag["filteredCount"] = await core.ExecuteScriptAsync(
                "document.querySelector('.mod-rel-count')?.textContent||''"
            );
        }
        else
        {
            checks["secondPage"] = false;
            checks["searchByName"] = false;
        }
        var inventory = new Entry("7318624451073", "Show Player In Inventory", "skyrimspecialedition", 178689);
        library.Add(inventory);
        await core.ExecuteScriptAsync(
            "showModFromLibrary(" + JsonSerializer.Serialize(inventory, json) + ",'translations')"
        );
        checks["inventoryTranslations"] =
            (
                await Wait(
                    "[...document.querySelectorAll('.mod-rel-language > span')].some(e=>e.textContent==='Russian')"
                )
            ).ValueKind == JsonValueKind.True;
        diag["inventoryLanguages"] = await core.ExecuteScriptAsync(
            "[...document.querySelectorAll('.mod-rel-language > span')].map(e=>e.textContent)"
        );
        await core.ExecuteScriptAsync(
            "showModFromLibrary(" + JsonSerializer.Serialize(inventory, json) + ",'dependents')"
        );
        checks["inventoryFullDependents"] =
            (
                await Wait(
                    "[...document.querySelectorAll('.mod-rel-title')].some(e=>e.textContent==='Apparel Preview')"
                )
            ).ValueKind == JsonValueKind.True;
        diag["inventoryDependencyCount"] = await core.ExecuteScriptAsync(
            "document.querySelectorAll('.mod-rel-title').length"
        );
        if (checks["inventoryFullDependents"])
        {
            await core.ExecuteScriptAsync(
                "(()=>{const form=document.querySelector('.mod-rel-search');form.querySelector('input').value='Apparel';form.requestSubmit();})()"
            );
            checks["inventorySearchOnWebsiteList"] =
                (
                    await Wait(
                        "document.querySelector('.mod-relations')?.dataset.state==='ok'&&document.querySelectorAll('.mod-rel-title').length===1&&document.querySelector('.mod-rel-title')?.textContent==='Apparel Preview'"
                    )
                ).ValueKind == JsonValueKind.True;
        }
        checks["noDownloadOrBrowser"] =
            transfers.Count == 0 && Application.OpenForms.Count == 1 && sectionSource?.Control.Visible != true;
        File.WriteAllText(
            Path.Combine(AppContext.BaseDirectory, "qa-mod-relations.json"),
            JsonSerializer.Serialize(new { checks, diag })
        );
    }
}
