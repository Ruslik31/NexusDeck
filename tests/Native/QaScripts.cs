using Microsoft.Web.WebView2.Core;

sealed partial class Deck
{
    // QA hooks (window.qa, window.qaCatalog, ...) live in ui/qa and are left out of Release builds.
    async Task LoadQaScripts(CoreWebView2 core)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "ui", "qa");
        if (!Directory.Exists(folder))
            return;
        foreach (var path in Directory.GetFiles(folder, "*.js").Order(StringComparer.Ordinal))
            await core.AddScriptToExecuteOnDocumentCreatedAsync(
                "if(location.origin==='https://nexusdeck.local'){\n" + File.ReadAllText(path) + "\n}"
            );
    }
}
