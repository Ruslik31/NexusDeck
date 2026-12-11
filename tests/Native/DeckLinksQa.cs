using System.Text.Json;

sealed partial class Deck
{
    async Task VerifyDeckLinks()
    {
        var core = main.CoreWebView2;
        var checks = new Dictionary<string, bool>();
        async Task<bool> Is(string expression) => await core.ExecuteScriptAsync(expression) == "true";
        var publicBase = "https://www.nexusmods.com/skyrimspecialedition/mods/189092";
        checks["strictHost"] =
            !TryDeckModLink(
                "https://www.nexusmods.com.evil.example/skyrimspecialedition/mods/189092",
                out _,
                out _,
                out _
            )
            && !TryDeckModLink(
                "https://www.nexusmods.com@evil.example/skyrimspecialedition/mods/189092",
                out _,
                out _,
                out _
            )
            && !TryDeckModLink("https://nexusmods.com:444/skyrimspecialedition/mods/189092", out _, out _, out _);
        checks["noExactDownloadRoutes"] =
            !TryDeckModLink(publicBase + "?tab=files&file_id=1234", out _, out _, out _)
            && !TryDeckModLink(publicBase + "?tab=forum&thread=1234", out _, out _, out _)
            && !TryDeckModLink(publicBase + "?tab=posts#comment-1234", out _, out _, out _);
        checks["trackingAndGamesAlias"] =
            TryDeckModLink(
                "https://www.nexusmods.com/games/skyrimspecialedition/mods/189092?utm_source=abc&tab=files&source_placement=modpage",
                out _,
                out _,
                out var alias
            )
            && alias == "files"
            && !TryDeckModLink(publicBase + "?utm_source=abc&tab=files&file_id=1234", out _, out _, out _);
        checks["exactTabs"] =
            TryDeckModLink(publicBase + "?tab=logs", out var domain, out var mid, out var nativeTab)
            && (domain, mid, nativeTab) == ("skyrimspecialedition", 189092, "activity")
            && TryDeckModLink(publicBase + "#requirements", out _, out _, out nativeTab)
            && nativeTab == "req";
        await core.ExecuteScriptAsync("offerDeckLink('https://example.com/public')");
        checks["outsideBrowserOnly"] = await Is(
            "document.querySelector('.deck-link-actions').children.length===2&&document.querySelector('.deck-link-state').textContent===t('This link can only open in a browser.')"
        );
        await core.ExecuteScriptAsync("dismissDeckLink(false);offerDeckLink('javascript:alert(1)')");
        checks["unsafeNoChoice"] = await Is("!document.querySelector('.deck-link-panel')");
        await core.ExecuteScriptAsync("offerDeckLink(" + JsonSerializer.Serialize(publicBase + "?tab=files") + ")");
        checks["offeredBoth"] = await Is("document.querySelector('.deck-link-actions').children.length===3");
        await core.ExecuteScriptAsync("document.querySelector('.deck-link-actions button').click()");
        for (var i = 0; i < 60; i++)
        {
            await Task.Delay(250);
            if (await Is("document.querySelector('#mod-tab-files')?.getAttribute('aria-selected')==='true'"))
            {
                checks["realPublicModFilesTab"] = true;
                break;
            }
        }
        checks.TryAdd("realPublicModFilesTab", false);
        async Task Paste(string value, bool enter = false)
        {
            await core.ExecuteScriptAsync(
                "(()=>{const input=$('catQuery');input.value="
                    + JsonSerializer.Serialize(value)
                    + ";input.dispatchEvent(new Event('input',{bubbles:true}));"
                    + (
                        enter
                            ? "input.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true}));"
                            : ""
                    )
                    + "})()"
            );
        }
        async Task<bool> WaitFor(string expression)
        {
            for (var i = 0; i < 60; i++)
            {
                if (await Is(expression))
                    return true;
                await Task.Delay(250);
            }
            return false;
        }
        await core.ExecuteScriptAsync("$('dialog').close();selectView('catalog',true)");
        await Paste("SkyUI", true);
        checks["searchBoxOrdinaryText"] = await WaitFor(
            "!catBusy&&!catHasError&&catRows.some(row=>row.mod.name==='SkyUI')"
        );
        await Paste(publicBase + "?unrelated=" + new string('a', 120) + "&tab=files&file_id=1234#anything");
        checks["searchBoxPastedMod"] = await WaitFor(
            "modSheet?.c.mod.modId===189092&&modSheet?.tab==='files'&&$('catQuery').value==='SkyUI'"
        );
        await core.ExecuteScriptAsync("$('dialog').close()");
        await Paste("https://www.nexusmods.com/users/4613231?tab=user+files&utm_source=copy#mods", true);
        checks["searchBoxPastedAuthor"] = await WaitFor(
            "authorContext?.profile.memberId===4613231&&authorContext?.scope==='published'"
        );
        await core.ExecuteScriptAsync("leaveDeckAuthor()");
        await Paste("nexusmods.com/games/skyrimspecialedition/mods/?utm_source=copy");
        checks["searchBoxPastedGame"] = await WaitFor(
            "catGame==='skyrimspecialedition'&&$('catQuery').value===''&&!catBusy&&!catHasError&&catRows.length>0"
        );
        await Paste("189092", true);
        checks["searchBoxSelectedGameModId"] = await WaitFor(
            "modSheet?.c.mod.modId===189092&&modSheet?.tab==='desc'&&catGame==='skyrimspecialedition'"
        );
        await core.ExecuteScriptAsync("$('dialog').close()");
        await core.ExecuteScriptAsync(
            "(()=>{const input=$('catQuery');const enter=value=>{input.value=value;input.dispatchEvent(new Event('input',{bubbles:true}));input.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true}));};enter("
                + JsonSerializer.Serialize(publicBase + "?tab=files")
                + ");enter('SkyUI');})()"
        );
        checks["searchBoxStaleLinkIgnored"] = await WaitFor(
            "!catBusy&&!catHasError&&$('catQuery').value==='SkyUI'&&!$('dialog').open"
        );
        await Task.Delay(500);
        checks["searchBoxStaleLinkIgnored"] &= await Is("!$('dialog').open");

        checks["preservedOneWindow"] = Application.OpenForms.Count == 1;
        File.WriteAllText(
            Path.Combine(AppContext.BaseDirectory, "qa-deck-links.json"),
            JsonSerializer.Serialize(checks)
        );
    }
}
