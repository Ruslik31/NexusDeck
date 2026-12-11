using System.Diagnostics;
using System.Text.Json;

sealed partial class Deck
{
    async Task VerifySectionSpeed()
    {
        var core = main.CoreWebView2;
        var inventory = new Entry("7318624451073", "Show Player In Inventory", "skyrimspecialedition", 178689);
        library.Add(inventory);
        var samples = new List<object>();
        var checks = new Dictionary<string, bool>();
        async Task Sample(string label, Entry mod, string tab, string expected, int minimum = 0)
        {
            var elapsed = Stopwatch.StartNew();
            await core.ExecuteScriptAsync(
                "showModFromLibrary(" + JsonSerializer.Serialize(mod, json) + "," + JsonSerializer.Serialize(tab) + ")"
            );
            JsonElement data = default;
            for (var i = 0; i < 270; i++)
            {
                data = JsonSerializer.Deserialize<JsonElement>(
                    await core.ExecuteScriptAsync(
                        "(()=>{const s=document.querySelector('.mod-relations,.nd-section');return {state:s?.dataset.state||'',rows:s?.querySelectorAll('.mod-rel-title').length||0,langs:s?.querySelectorAll('.mod-rel-language > span').length||0,fallback:!!s?.textContent.includes(t('Showing the public API list. The Nexus page may have more results.'))}})()"
                    )
                );
                if (S(data, "state") is not ("" or "loading"))
                    break;
                await Task.Delay(100);
            }
            var state = S(data, "state");
            var count = CatNumber(data, tab == "translations" ? "langs" : "rows");
            var fallback = Child(data, "fallback").ValueKind == JsonValueKind.True;
            checks[label] = state == expected && count >= minimum && !fallback && elapsed.ElapsedMilliseconds < 8000;
            samples.Add(
                new
                {
                    label,
                    tab,
                    mod = mod.modId,
                    ms = elapsed.ElapsedMilliseconds,
                    data,
                }
            );
            File.WriteAllText(
                Path.Combine(AppContext.BaseDirectory, "qa-section-speed.json"),
                JsonSerializer.Serialize(new { checks, samples })
            );
        }
        if (args.Contains("--translations-first"))
            await Sample("coldTranslations", inventory, "translations", "ok", 6);
        await Sample("dependents", inventory, "dependents", "ok", 10);
        await Sample("translations", inventory, "translations", "ok", 6);
        await Sample("reopenDependents", inventory, "dependents", "ok", 10);
        var empty = new Entry("greakmemoriesofazur:1", "Greak Co-op Local and Parsec", "greakmemoriesofazur", 1);
        library.Add(empty);
        await Sample("emptyTranslations", empty, "translations", "empty");
        await Sample("emptyVideos", empty, "videos", "empty");
        await Sample("emptyDocs", empty, "docs", "empty");
    }
}
