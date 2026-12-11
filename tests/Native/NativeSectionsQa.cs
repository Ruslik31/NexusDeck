using System.Text.Json;

sealed partial class Deck
{
    async Task VerifyNativeSections()
    {
        var core = main.CoreWebView2;
        var checks = new Dictionary<string, bool>();
        var diag = new Dictionary<string, string>();
        foreach (
            var sample in new[]
            {
                new Entry("greakmemoriesofazur:1", "Greak Co-op Local and Parsec", "greakmemoriesofazur", 1),
                new Entry(
                    "skyrimspecialedition:17004",
                    "Immersive College of Winterhold",
                    "skyrimspecialedition",
                    17004
                ),
            }
        )
        {
            library.Add(sample);
            await core.ExecuteScriptAsync("showModFromLibrary(" + JsonSerializer.Serialize(sample, json) + ")");
            var tabs =
                sample.modId == 1
                    ? new[] { ("activity", ".nd-log-event") }
                    : new[]
                    {
                        ("posts", ".nd-comment"),
                        ("bugs", ".nd-entry-button"),
                        ("images", ".nd-media .media-tile"),
                        ("videos", ".nd-video"),
                        ("docs", ".nd-body"),
                        ("articles", ".nd-entry"),
                        ("forum", ".nd-entry-button"),
                        ("stats", ".nd-stat"),
                    };
            foreach (var (tab, selector) in tabs)
            {
                await core.ExecuteScriptAsync("document.getElementById('mod-tab-" + tab + "').click()");
                string Js(string s) => JsonSerializer.Serialize(s);
                async Task<JsonElement> Result() =>
                    JsonSerializer.Deserialize<JsonElement>(
                        await core.ExecuteScriptAsync(
                            "(() => ({state:document.querySelector('.nd-section')?.dataset.state||'',count:document.querySelectorAll("
                                + Js(selector)
                                + ").length,note:document.querySelector('.nd-section [role=status]')?.innerText||''}))()"
                        )
                    );
                JsonElement result = default;
                for (int i = 0; i < 80; i++)
                {
                    await Task.Delay(250);
                    result = await Result();
                    if (S(result, "state") is not ("" or "loading"))
                        break;
                }
                checks[tab + "NativeData"] = S(result, "state") == "ok" && CatNumber(result, "count") > 0;
                checks[tab + "NoBrowserPane"] =
                    Application.OpenForms.Count == 1 && sectionSource?.Control.Visible != true;
                diag[tab] = result.GetRawText();
                if (tab == "posts" && checks[tab + "NativeData"])
                {
                    await core.ExecuteScriptAsync("document.querySelector('.nd-section .nd-next')?.click()");
                    for (int i = 0; i < 80; i++)
                    {
                        await Task.Delay(250);
                        result = await Result();
                        if (S(result, "state") is not ("" or "loading"))
                            break;
                    }
                    diag["postsPage2"] = result.GetRawText();
                    checks["postsSecondPage"] =
                        S(result, "state") == "ok"
                        && await core.ExecuteScriptAsync(
                            "document.querySelector('.nd-page')?.textContent.includes('2 /')"
                        ) == "true";
                }
                if (tab is "bugs" or "forum" or "articles")
                {
                    await core.ExecuteScriptAsync("document.querySelector('.nd-entry-button')?.click()");
                    for (int i = 0; i < 80; i++)
                    {
                        await Task.Delay(250);
                        result = await Result();
                        if (S(result, "state") is not ("" or "loading"))
                            break;
                    }
                    checks[tab + "Detail"] =
                        S(result, "state") == "ok"
                        && await core.ExecuteScriptAsync("!!document.querySelector('.nd-section .nd-body')") == "true";
                }
                if (tab == "images" && checks[tab + "NativeData"])
                {
                    await core.ExecuteScriptAsync("document.querySelector('.nd-media .media-tile')?.click()");
                    checks["galleryFullSize"] =
                        await core.ExecuteScriptAsync(
                            "!!document.querySelector('.media-viewer img')&&new URL(document.querySelector('.media-viewer img').src).hostname==='staticdelivery.nexusmods.com'"
                        ) == "true";
                    await core.ExecuteScriptAsync("closeGalleryViewer()");
                }
            }
            await core.ExecuteScriptAsync("document.getElementById('dialog').close()");
        }
        File.WriteAllText(
            Path.Combine(AppContext.BaseDirectory, "qa-native-sections.json"),
            JsonSerializer.Serialize(new { checks, diag })
        );
    }
}
