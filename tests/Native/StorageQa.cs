using System.Text;
using System.Text.Json;

sealed partial class Deck
{
    async Task VerifyStorageUi(Microsoft.Web.WebView2.Core.CoreWebView2 core)
    {
        var checks = new Dictionary<string, bool>();
        async Task<string> Js(string js) => await core.ExecuteScriptAsync(js);
        async Task Reload(bool seed)
        {
            if (seed)
                await InjectDiskStorage(core);
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnReady(object? o, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs e)
            {
                if (e.IsSuccess)
                    ready.TrySetResult();
            }
            core.NavigationCompleted += OnReady;
            try
            {
                core.Reload();
                await ready.Task.WaitAsync(TimeSpan.FromSeconds(15));
            }
            finally
            {
                core.NavigationCompleted -= OnReady;
            }
        }
        async Task WaitFor(Func<bool> done)
        {
            for (int i = 0; i < 60 && !done(); i++)
                await Task.Delay(50);
        }
        await Js(
            """
            (()=>{localStorage.setItem('deckLayout','list');localStorage.setItem('deckCatalogLayout','list');
             localStorage.setItem('nexusDeck.translation.target','es');localStorage.setItem('nexusDeck.translation.auto','true');
             localStorage.setItem('nexusDeck.viewingHistory.v1',JSON.stringify([{openedAt:'2026-03-10T12:30:00Z',
              mod:{uid:'skyrimspecialedition:12345',game:'skyrimspecialedition',modId:12345,name:'Synthetic'} }]));
            })()
            """
        );
        await Reload(false);
        await WaitFor(() => storage.Web.ContainsKey("deckLayout") && storage.ReadHistory() != null);
        checks["settingsImportedFromRealWebView"] =
            storage.Web.GetValueOrDefault("deckLayout") == "list"
            && storage.Web.GetValueOrDefault("deckCatalogLayout") == "list";
        checks["translatorChoicesPreserved"] =
            await Js("DeckTranslation.targetLanguage()==='es'") == "true"
            && storage.Web.GetValueOrDefault("nexusDeck.translation.auto") == "true";
        checks["historyMigratedFromRealWebView"] =
            storage.ReadHistory()?.Contains("Synthetic") == true
            && await Js("viewingRows[0]?.mod.name==='Synthetic'") == "true";
        await Js(
            """
            recordViewingHistory({uid:'skyrimspecialedition:23456',game:'skyrimspecialedition',modId:23456,name:'New synthetic'},{kind:'none'},'QA')
            """
        );
        await WaitFor(() => storage.ReadHistory()?.Contains("New synthetic") == true);
        checks["newHistoryDoesNotUpdateLegacyCopy"] =
            await Js("!(localStorage.getItem('nexusDeck.viewingHistory.v1')||'').includes('New synthetic')") == "true";
        await Js(
            "setLayout('grid');DeckDiskStorage.preferences.removeItem('nexusDeck.translation.target');clearViewingHistory()"
        );
        await WaitFor(() => storage.Web.GetValueOrDefault("deckLayout") == "grid" && storage.ReadHistory() == "[]");
        await Js("localStorage.clear()");
        await Reload(true);
        checks["loadsFromDiskWithoutMirror"] =
            await Js(
                "layout==='grid'&&catalogLayout==='list'&&DeckTranslation.targetLanguage()!=='es'&&viewingRows.length===0"
            ) == "true";
        checks["historyClearPersisted"] = storage.ReadHistory() == "[]";
        checks["diskHasTargetTombstone"] =
            storage.Web.ContainsKey("nexusDeck.translation.target")
            && storage.Web["nexusDeck.translation.target"] == null;
        File.WriteAllText(
            Path.Combine(AppContext.BaseDirectory, "qa-storage-ui.json"),
            JsonSerializer.Serialize(checks)
        );
    }
}
