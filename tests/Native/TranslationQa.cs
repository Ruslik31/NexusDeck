using System.Text.Json;

sealed partial class Deck
{
    async Task VerifyDeckTranslation()
    {
        var core = main.CoreWebView2;
        async Task<JsonElement> Js(string js) =>
            JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(js));
        async Task<bool> Is(string js) => (await Js(js)).ValueKind == JsonValueKind.True;
        var checks = new Dictionary<string, bool>();
        await Js(
            """
            (()=>{fileView=null;const sample=document.createElement('div');sample.id='qa-translation';
             sample.append(descriptionBlock('<p>This mod improves <strong>archery</strong> for NPCs.</p><p>Works with the latest game version.</p><pre>Test.ini</pre>'));
             modal([sample]);DeckTranslation.setAppLanguage('ru');DeckTranslation.mount(sample,'qa-translate');})()
            """
        );
        checks["autoOffInToolbar"] = await Is(
            "document.querySelector('#qa-translation .nd-translation-check input')?.checked===false"
        );
        checks["defaultsToAppLanguage"] = await Is("document.querySelector('#qa-translation select')?.value==='ru'");
        checks["originalShownUntilClick"] = await Is(
            "document.querySelector('#qa-translation p').textContent==='This mod improves archery for NPCs.'"
        );
        await Js("document.querySelector('#qa-translation .nd-translation-start').click()");
        for (
            int i = 0;
            i < 220 && !await Is("!document.querySelector('#qa-translation .nd-translation-start').disabled");
            i++
        )
            await Task.Delay(100);
        checks["liveGoogleTranslation"] = await Is(
            """
            (()=>{const host=document.querySelector('#qa-translation'),parts=[...host.querySelectorAll('p')];
             return parts.length===2&&parts.every(p=>/[А-Яа-я]/.test(p.textContent))&&!!host.querySelector('p strong')&&host.querySelector('pre').textContent==='Test.ini';})()
            """
        );
        checks["restoreExactOriginal"] = await Is(
            """
            (()=>{const host=document.querySelector('#qa-translation');
             const toggle=host.querySelector('.nd-translation-toggle');if(toggle.hidden)return false;toggle.click();
             return host.querySelector('p').textContent==='This mod improves archery for NPCs.';})()
            """
        );
        await Js("document.getElementById('dialog').close();settings()");
        checks["settingsShowsAutoToggle"] = await Is(
            "document.querySelector('#modal .nd-translation-check input')?.checked===false"
        );
        await Js("document.getElementById('dialog').close()");
        File.WriteAllText(
            Path.Combine(AppContext.BaseDirectory, "qa-deck-translation.json"),
            JsonSerializer.Serialize(checks)
        );
    }
}
