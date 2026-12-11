using System.Text.Json;
using Microsoft.Web.WebView2.Core;

sealed partial class Deck
{
    // Runs only in the isolated QA WebView profile initialized by --qa-localization.
    async Task VerifyInterfaceLocaleAsync(CoreWebView2 core)
    {
        var checks = new Dictionary<string, bool>();
        async Task<JsonElement> Js(string js) =>
            JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(js));
        async Task<bool> Is(string js) => (await Js(js)).ValueKind == JsonValueKind.True;
        async Task ReloadLocale(string value)
        {
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnDone(object? sender, CoreWebView2NavigationCompletedEventArgs e)
            {
                if (e.IsSuccess)
                    completion.TrySetResult();
            }
            core.NavigationCompleted += OnDone;
            try
            {
                await Js(
                    "window.chrome.webview.postMessage("
                        + JsonSerializer.Serialize(new { action = "setInterfaceLocale", value })
                        + ")"
                );
                await completion.Task.WaitAsync(TimeSpan.FromSeconds(15));
            }
            finally
            {
                core.NavigationCompleted -= OnDone;
            }
        }

        checks["windowsDisplayLanguage"] = await Is(
            "DeckLocale.windowsLanguage===" + JsonSerializer.Serialize(windowsInterfaceLanguage)
        );
        checks["nativeAndWebAgree"] = await Is(
            "document.documentElement.lang===" + JsonSerializer.Serialize(InterfaceLanguage)
        );
        checks["initialAppFollowsWindows"] = await Is(
            "DeckLocale.manualLanguage==='' && DeckLocale.translationDefault()===DeckLocale.windowsLanguage"
        );
        checks["settingsHaveReviewedLocalesOnly"] = await Is(
            "DeckLocale.settings().querySelector('select').options.length===DeckLocale.available.length+1 && DeckLocale.available.length>=15"
        );
        var initial = InterfaceLanguage;
        var manual = new[] { "en", "de", "fr", "ru" }.First(x => InterfaceCatalogs.ContainsKey(x) && x != initial);
        await Js("localStorage.setItem('qa-locale-unrelated-data','preserved')");
        await ReloadLocale(manual);
        checks["manualSurvivesNavigation"] = await Is(
            "DeckLocale.manualLanguage==="
                + JsonSerializer.Serialize(manual)
                + " && DeckLocale.language===DeckLocale.manualLanguage"
        );
        checks["translationFollowsManual"] = await Is(
            "DeckTranslation.targetLanguage()===DeckTranslation.normalizeTarget(DeckLocale.manualLanguage)"
        );
        await Js(
            """
            (()=>{const target=DeckTranslation.settings().querySelector('#translation-target');target.value='es';
             target.dispatchEvent(new Event('change'));})()
            """
        );
        await ReloadLocale("");
        checks["followsOsAgain"] = await Is(
            "DeckLocale.manualLanguage==='' && DeckLocale.language===" + JsonSerializer.Serialize(initial)
        );
        checks["pinnedTranslationPersists"] = await Is("DeckTranslation.targetLanguage()==='es'");
        await Js(
            """
            (()=>{const target=DeckTranslation.settings().querySelector('#translation-target');target.value='';
             target.dispatchEvent(new Event('change'));})()
            """
        );
        checks["translationCanFollowAgain"] = await Is(
            "DeckTranslation.targetLanguage()===(DeckTranslation.normalizeTarget(DeckLocale.windowsLanguage)||DeckTranslation.normalizeTarget(DeckLocale.language))"
        );
        checks["profilePreserved"] = await Is("localStorage.getItem('qa-locale-unrelated-data')==='preserved'");
        if (args.Contains("--all-locales"))
        {
            foreach (var locale in InterfaceLocales.Where(InterfaceCatalogs.ContainsKey))
            {
                await ReloadLocale(locale);
                checks["loaded:" + locale] = await Is(
                    "document.documentElement.lang==="
                        + JsonSerializer.Serialize(locale)
                        + "&&document.documentElement.dir==="
                        + JsonSerializer.Serialize(locale == "ar" ? "rtl" : "ltr")
                );
                checks["renderedLabels:" + locale] = await Is(
                    """
                    (()=>{settings();const field=document.querySelector('#interface-language');
                     const nav=document.querySelector('#nav [data-view="catalog"] [data-i18n]');
                     const current=t('Interface language');
                     const good=field?.value===DeckLocale.language&&field.parentElement.firstChild.textContent===current&&nav?.textContent===t('Catalog');
                     $('dialog').close();return good;})()
                    """
                );
                checks["apiKeyHelp:" + locale] = await Is(
                    """
                    (()=>{document.getElementById('settings').click();const help=document.getElementById('nexus-api-key-help');
                     const field=help?.nextElementSibling,buttons=field?.nextElementSibling;
                     const instruction="Use the button below to open API Access. Create or copy your Personal API Key in your Nexus Mods account, paste it here, and select “Connect API key”.";
                     const purpose="The key is needed to check for updates, view tracked mods, and download files. To import your history, sign in to the same account on the Nexus Mods website. The key is stored encrypted on this PC.";
                     const pack=window.__nexusDeckLocale.catalogs?.[DeckLocale.language];
                     const exact=source=>pack?.[source];
                     const good=help?.textContent===exact(instruction)&&field?.type==='password'&&
                      field?.getAttribute('aria-describedby')===help?.id&&buttons?.nextElementSibling?.textContent===exact(purpose)&&
                      buttons?.querySelector('button.secondary')?.textContent===t('Open API access ↗')&&
                      buttons?.querySelector('button.primary')?.textContent===t('Connect API key');
                     $('dialog').close();return good;})()
                    """
                );
                SetSectionTitle("catalog");
                checks["nativeTitle:" + locale] = Text.EndsWith(L("Catalog"), StringComparison.Ordinal);
                checks["formatting:" + locale] = await Is(
                    "typeof catNum.format(1200)==='string'&&formatDate('2026-03-10T12:30:00Z').length>0"
                );
            }
        }

        checks["appUpdateSettingsEntry"] = await Is(
            "(()=>{settings();const exists=[...$('modal').querySelectorAll('button')].some(b=>b.textContent===t('Check for app updates'));$('dialog').close();return exists;})()"
        );
        checks["settingsShowsVersionBadge"] = await Is(
            """
            (()=>{settings();const badge=document.querySelector(".settings-update-version"),button=document.querySelector(".settings-update-action");
             const good=badge?.textContent==="v"+state.programVersion&&badge?.closest(".settings-update")&&button?.classList.contains("secondary");
             $("dialog").close();return !!good;})()
            """
        );
        Send(new { type = "appUpdate", version = "9.8.7" });
        await Task.Delay(150);
        checks["appUpdateNotifiesSeparately"] = await Is(
            "!$('appUpgrade').hidden&&$('appUpgrade').textContent===t('Update Nexus Deck to {0}','9.8.7')"
        );
        checks["settingsHighlightsAvailableUpdate"] = await Is(
            """
            (()=>{settings();const button=document.querySelector(".settings-update-action");
             return button?.classList.contains("primary")&&button.textContent===t("Update Nexus Deck to {0}","9.8.7");})()
            """
        );
        Send(new { type = "appUpdate", version = (string?)null });
        await Task.Delay(150);
        checks["settingsRestoresCheckButton"] = await Is(
            """
            (()=>{const button=document.querySelector(".settings-update-action");
             const good=button?.classList.contains("secondary")&&button.textContent===t("Check for app updates");
             $("dialog").close();return good;})()
            """
        );
        checks["appUpdateHidesWithoutOffer"] = await Is("$('appUpgrade').hidden");
        File.WriteAllText(
            Path.Combine(AppContext.BaseDirectory, "qa-localization.json"),
            JsonSerializer.Serialize(checks)
        );
    }
}
