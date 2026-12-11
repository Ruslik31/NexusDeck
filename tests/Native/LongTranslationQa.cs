using System.Text.Json;

sealed partial class Deck
{
    async Task VerifyLongTranslation()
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
        await Js("showModFromLibrary(" + JsonSerializer.Serialize(sample, json) + ")");
        for (int i = 0; i < 100 && !await Is("!!modSheet?.detail?.description"); i++)
            await Task.Delay(130);
        var ready = await Is("!!document.querySelector('.nd-translation-start')");
        if (!ready)
            throw new InvalidOperationException("Description did not load");
        await Js("document.querySelector('.nd-translation-start').click()");
        for (int i = 0; i < 400 && !await Is("!document.querySelector('.nd-translation-start').disabled"); i++)
            await Task.Delay(120);
        var result = await Js(
            """
            (()=>{const panel=document.querySelector('.cat-text');return {
             status:document.querySelector('.nd-translation-note').textContent,
             finished:!document.querySelector('.nd-translation-start').disabled,
             importantTranslated:!panel.textContent.includes('This mod also works for the Player'),
             bottomTranslated:!panel.textContent.includes('Thank you for using my mods!'),
             tipsTranslated:!panel.textContent.includes('Most menu elements have tooltips'),
             compatibilityTranslated:!panel.textContent.includes('should be compatible with pretty much everything.'),
             restored:!document.querySelector('.nd-translation-toggle').hidden&&
              (document.querySelector('.nd-translation-toggle').click(),panel.textContent.includes('Thank you for using my mods!')&&panel.textContent.includes('This mod also works for the Player'))
            };})()
            """
        );
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "qa-translation-long.json"), result.GetRawText());
    }
}
