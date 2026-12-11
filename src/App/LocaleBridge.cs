using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;

sealed partial class Deck
{
    const string InterfaceLocaleFile = "interface-locale.json";
    static readonly string[] InterfaceLocales =
    [
        "ru",
        "en",
        "uk",
        "de",
        "fr",
        "es",
        "it",
        "pt-BR",
        "pl",
        "tr",
        "cs",
        "nl",
        "ja",
        "ko",
        "zh-CN",
        "zh-TW",
        "ar",
        "vi",
    ];
    static readonly Dictionary<string, Dictionary<string, string>> InterfaceCatalogs = new(StringComparer.Ordinal);
    static string InterfaceLanguage = "en";
    internal static CultureInfo InterfaceCulture => CultureInfo.GetCultureInfo(InterfaceLanguage);
    string windowsInterfaceLanguage = "",
        manualInterfaceLanguage = "",
        localeScript = "";
    bool localeChanging;

    void LoadInterfaceLocale()
    {
        windowsInterfaceLanguage = CultureInfo.CurrentUICulture.Name;
        bool testing = args.Any(x =>
            x.StartsWith("--qa", StringComparison.Ordinal) || x.StartsWith("--verify-", StringComparison.Ordinal)
        );
        if (testing && !args.Contains("--qa-localization"))
            windowsInterfaceLanguage = "ru-RU";
        if (
            testing
            && args.FirstOrDefault(x => x.StartsWith("--windows-ui=", StringComparison.Ordinal)) is string simulated
        )
            windowsInterfaceLanguage = simulated["--windows-ui=".Length..];
        var root = Path.Combine(AppContext.BaseDirectory, "ui", "locales");
        string[] reviewed = [];
        try
        {
            reviewed = JsonSerializer.Deserialize<string[]>(File.ReadAllText(Path.Combine(root, "available.json")))
                ?? [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        InterfaceCatalogs.Clear();
        InterfaceCatalogs["en"] = new(StringComparer.Ordinal);
        foreach (var language in InterfaceLocales.Where(l => reviewed.Contains(l, StringComparer.Ordinal)))
        {
            try
            {
                var path = Path.Combine(root, language + ".json");
                // Portable releases keep the new Russian catalog outside the legacy updater’s fixed locales list.
                string text;
                if (language == "ru" && !File.Exists(path))
                {
                    const string prefix = "const nexusDeckRussianCatalog = ";
                    text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ui", "i18n", "ru.js")).TrimEnd();
                    if (!text.StartsWith(prefix, StringComparison.Ordinal) || !text.EndsWith(';'))
                        continue;
                    text = text[prefix.Length..^1]; // Treat the resource as JSON, never execute it.
                }
                else
                    text = File.ReadAllText(path);
                var entries = JsonSerializer.Deserialize<Dictionary<string, string>>(text);
                if (
                    entries is { Count: > 0 }
                    && entries.All(kv => kv.Key.Length > 0 && !string.IsNullOrWhiteSpace(kv.Value))
                )
                    InterfaceCatalogs[language] = entries;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        }
        var saved = testing ? "" : Read(InterfaceLocaleFile, "");
        manualInterfaceLanguage = InterfaceCatalogs.ContainsKey(saved) ? saved : "";
        ResolveInterfaceLanguage();
    }

    void ResolveInterfaceLanguage()
    {
        var automatic = NormalizeInterfaceLocale(windowsInterfaceLanguage);
        const string fallback = "en";
        InterfaceLanguage =
            manualInterfaceLanguage.Length > 0 ? manualInterfaceLanguage
            : InterfaceCatalogs.ContainsKey(automatic) ? automatic
            : fallback;
    }

    static string NormalizeInterfaceLocale(string? raw)
    {
        var parts = (raw ?? "").Trim().Replace('_', '-').ToLowerInvariant().Split('-');
        return parts[0] switch
        {
            "zh" => parts.Contains("hant") || parts.Any(x => x is "tw" or "hk" or "mo") ? "zh-TW" : "zh-CN",
            "pt" => "pt-BR",
            var language => language,
        };
    }

    internal static string L(string source, params object?[] parameters)
    {
        string? translated = null;
        if (InterfaceCatalogs.TryGetValue(InterfaceLanguage, out var current))
            current.TryGetValue(source, out translated);
        if (translated is null && InterfaceCatalogs.TryGetValue("en", out var english))
            english.TryGetValue(source, out translated);
        string text = translated ?? source;
        if (parameters.Length == 0)
            return text;
        return Regex.Replace(
            text,
            @"\{([0-9]+)\}",
            m =>
                int.TryParse(m.Groups[1].Value, out int i) && i < parameters.Length
                    ? Convert.ToString(parameters[i], CultureInfo.InvariantCulture) ?? ""
                    : m.Value,
            RegexOptions.CultureInvariant
        );
    }

    async Task InjectWindowsLocale(CoreWebView2 core)
    {
        var catalogs = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var candidate in new[] { InterfaceLanguage, "en" }.Distinct())
            if (InterfaceCatalogs.TryGetValue(candidate, out var messages))
                catalogs[candidate] = messages;
        var payload = JsonSerializer.Serialize(
            new
            {
                windowsLanguage = windowsInterfaceLanguage,
                manualLanguage = manualInterfaceLanguage,
                language = InterfaceLanguage,
                available = InterfaceLocales.Where(InterfaceCatalogs.ContainsKey),
                catalogs,
                testing = args.Contains("--qa-localization"),
            }
        );
        string updated = await core.AddScriptToExecuteOnDocumentCreatedAsync(
            "if(location.origin==='https://nexusdeck.local')Object.defineProperty(window,'__nexusDeckLocale',{value:"
                + payload
                + "});"
        );
        if (localeScript.Length > 0)
            core.RemoveScriptToExecuteOnDocumentCreated(localeScript);
        localeScript = updated;
    }

    async Task SetInterfaceLocaleAsync(string value, CoreWebView2 core)
    {
        if (
            localeChanging
            || value == manualInterfaceLanguage
            || value.Length > 0 && !InterfaceCatalogs.ContainsKey(value)
        )
            return;
        localeChanging = true;
        var previous = manualInterfaceLanguage;
        try
        {
            manualInterfaceLanguage = value;
            ResolveInterfaceLanguage();
            if (!args.Contains("--qa-localization"))
                Save(InterfaceLocaleFile, value);
            if (!args.Contains("--qa-localization"))
                await InjectDiskStorage(core);
            await InjectWindowsLocale(core);
            RefreshNativeSectionTitle();
            core.Reload();
        }
        catch
        {
            manualInterfaceLanguage = previous;
            ResolveInterfaceLanguage();
            try
            {
                if (!args.Contains("--qa-localization"))
                    Save(InterfaceLocaleFile, previous);
                await InjectWindowsLocale(core);
            }
            catch
            { /* Keep the current window usable if WebView is closing or settings are read-only. */
            }
            Send(new { type = "localeError" });
        }
        finally
        {
            localeChanging = false;
        }
    }
}
