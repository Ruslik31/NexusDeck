using System.Text.Json;

sealed partial class Deck
{
    async Task VerifyDependencies()
    {
        var core = main.CoreWebView2;
        var sample = new Entry(
            (((ulong)1704 << 32) | 117908).ToString(),
            "NPCs Learn to Aim",
            "skyrimspecialedition",
            117908
        );
        library.Add(sample);
        async Task<JsonElement> Js(string js) =>
            JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(js));
        async Task<bool> Is(string js) => (await Js(js)).ValueKind == JsonValueKind.True;
        var checks = new Dictionary<string, bool>();
        await Js(
            """
            window.__dependencyEvents=[];
            window.chrome.webview.addEventListener('message',e=>{
             if(e.data?.type==='latestDone')window.__dependencyEvents.push(e.data);
            });
            const request=DeckBridge.request,types={dependencyPlan:'dependencyPlan',dependencyFetch:'dependencyQueued'};
            DeckBridge.request=(action,data,options)=>request(action,data,options).then(reply=>{
             if(types[action])window.__dependencyEvents.push({...(reply.data||{}),type:types[action],status:reply.status});
             return reply;
            });
            """
        );
        await Js("showModFromLibrary(" + JsonSerializer.Serialize(sample, json) + ",'req')");
        for (
            int i = 0;
            i < 80
                && !await Is(
                    "document.querySelector('.mod-tab-panel')?.textContent.includes('Only needed for VR version')"
                );
            i++
        )
            await Task.Delay(130);
        checks["officialAuthorNotes"] = await Is(
            "document.querySelector('.mod-tab-panel').textContent.includes('Only needed for VR version')&&document.querySelector('.mod-tab-panel').textContent.includes('For the in-game menu')"
        );
        checks["publicSchemaField"] =
            UnconditionalRequirement("Needs v1.2 or newer")
            && !UnconditionalRequirement("Only needed for VR version")
            && !UnconditionalRequirement("(Optional) For the in-game menu");
        var mainFile = new NexusFile(1, "Main", "2", "MAIN", 20, 42, true);
        var older = mainFile with { id = 2, category = "OLD_VERSION", date = 10 };
        var alternate = mainFile with { id = 3, primary = false };
        var optional = mainFile with { id = 4, category = "OPTIONAL", primary = false };
        checks["singleCurrentFileIsQuick"] = SingleQuickFile([mainFile, older])?.id == mainFile.id;
        checks["multipleCurrentVersionsNeedChoice"] = SingleQuickFile([mainFile, alternate, older]) is null;
        checks["optionalFileNeedsChoice"] = SingleQuickFile([mainFile, optional]) is null;
        checks["patchNeedsChoice"] = SingleQuickFile([mainFile, optional with { category = "UPDATE" }]) is null;
        checks["noMainNeedsChoice"] = SingleQuickFile([optional, older]) is null;
        checks["knownEmptyRequirements"] = HasConfirmedNoRequirements(
            JsonSerializer.Deserialize<JsonElement>(
                """{"nexusRequirements":{"totalCount":0,"nodes":[]},"dlcRequirements":[]}"""
            )
        );
        checks["unknownRequirementsNotEmpty"] = !HasConfirmedNoRequirements(
            JsonSerializer.Deserialize<JsonElement>("{}")
        );
        checks["unlistedRequirementsNotEmpty"] = !HasConfirmedNoRequirements(
            JsonSerializer.Deserialize<JsonElement>(
                """{"nexusRequirements":{"totalCount":1,"nodes":[]},"dlcRequirements":[]}"""
            )
        );
        checks["dlcRequirementsNotEmpty"] = !HasConfirmedNoRequirements(
            JsonSerializer.Deserialize<JsonElement>(
                """{"nexusRequirements":{"totalCount":0,"nodes":[]},"dlcRequirements":[{"gameExpansion":{"name":"Fixture"}}]}"""
            )
        );
        await Js("document.querySelector('.mod-sheet-footer .mod-quick').click()");
        for (int i = 0; i < 140 && !await Is("window.__dependencyEvents.some(x=>x.type==='latestDone')"); i++)
            await Task.Delay(130);
        checks["quickWaitsForRequirements"] = await Is(
            """
            (()=>{const decision=window.__dependencyEvents.find(x=>x.type==='latestDone');
             return !!(decision?.choose||decision?.requirements)&&!window.__dependencyEvents.some(x=>x.type==='dependencyQueued');})()
            """
        );
        if (await Is("window.__dependencyEvents.some(x=>x.type==='latestDone'&&x.choose)"))
        {
            for (int i = 0; i < 90 && !await Is("!!document.querySelector('.mod-file-section .mod-file button')"); i++)
                await Task.Delay(130);
            await Js("document.querySelector('.mod-file-section .mod-file button')?.click()");
        }
        for (int i = 0; i < 140 && !await Is("window.__dependencyEvents.some(x=>x.type==='dependencyPlan')"); i++)
            await Task.Delay(130);
        checks["popupBeforeDownload"] = await Is(
            "!!document.querySelector('dialog.nd-dep-dialog[open]')&&!window.__dependencyEvents.some(x=>x.type==='dependencyQueued')"
        );
        checks["mainAndRequirements"] = await Is(
            """
            (()=>{const plan=window.__dependencyEvents.find(x=>x.type==='dependencyPlan');
             return !!plan?.main?.fileId&&plan.requirements.length>=4&&plan.requirements.some(r=>r.available);})()
            """
        );
        checks["optionalNotPreselected"] = await Is(
            """
            (()=>{const rows=[...document.querySelectorAll('.nd-dep-dialog .nd-dep-row')].filter(x=>x.textContent.includes('Only needed for VR version')||x.textContent.includes('For the in-game menu'));
             return rows.length===2&&rows.every(row=>!row.querySelector('input')?.checked);})()
            """
        );
        checks["fileTimestampHasClock"] = await Is(
            """
            (()=>{const plan=window.__dependencyEvents.find(x=>x.type==='dependencyPlan');
             return !!plan?.main?.date&&/\d{2}:\d{2}/.test(formatDate(plan.main.date));})()
            """
        );
        await Js(
            """
            (()=>{const row=[...document.querySelectorAll('.nd-dep-dialog li')].find(x=>x.textContent.includes('Address Library for SKSE Plugins')&&x.querySelector('input'));
             const control=[...(row?.querySelectorAll('button')||[])].find(b=>b.textContent.includes('Download separately'));control?.click();})()
            """
        );
        for (
            int i = 0;
            i < 100 && !await Is("window.__dependencyEvents.filter(x=>x.type==='dependencyQueued').length===1");
            i++
        )
            await Task.Delay(140);
        checks["singleDependency"] = await Is(
            "window.__dependencyEvents.filter(x=>x.type==='dependencyQueued')[0]?.count===1&&!!document.querySelector('dialog.nd-dep-dialog[open]')"
        );
        await Js("document.querySelector('.nd-dep-dialog .nd-dep-footer .primary')?.click()");
        for (
            int i = 0;
            i < 110 && !await Is("window.__dependencyEvents.filter(x=>x.type==='dependencyQueued').length>=2");
            i++
        )
            await Task.Delay(140);
        checks["batchIncludesMain"] = await Is(
            """
            (()=>{const last=window.__dependencyEvents.filter(x=>x.type==='dependencyQueued').at(-1);
             return !!last?.queued?.includes(last.mainUid)&&last.count>=1;})()
            """
        );
        checks["didNotDownloadInQa"] = transfers.Count == 0;
        File.WriteAllText(
            Path.Combine(AppContext.BaseDirectory, "qa-dependencies.json"),
            JsonSerializer.Serialize(checks)
        );
    }
}
