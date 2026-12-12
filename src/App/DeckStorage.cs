using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

sealed class DeckStorage(string machine, string roaming, string settingsDirectory)
{
    internal const string HistoryFile = "viewing-history.json";
    const string MigrationMarker = ".migrated-local-v1";

    /// <summary>Files moved from the old local profile to roaming data on first start (Initialize).</summary>
    internal static readonly string[] DataFiles =
    [
        "mods.json",
        "stars.json",
        "catalog-favorites.json",
        "catalog-downloads.json",
        "sync-times.json",
        "user.json",
        "key.dat",
    ];
    readonly string[] settingsFiles = ["interface-locale.json", "prefer-firefox.json", "sync-preferences.json"];
    internal static readonly string[] WebKeys =
    [
        "deckLayout",
        "deckCatalogLayout",
        "deckViewPreferences",
        "nexusDeck.gameOrder.v1",
        "nexusDeck.catalog.v1",
        "nexusDeck.translation.target",
        "nexusDeck.translation.auto",
    ];
    readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web);

    sealed record Preferences(Dictionary<string, JsonElement> Native, Dictionary<string, string?> Web);

    Preferences settings = new(new(StringComparer.Ordinal), new(StringComparer.Ordinal));
    string ApplicationSettings => Path.Combine(settingsDirectory, "settings.json");
    string FallbackSettings => Path.Combine(machine, "settings-fallback.json");

    internal string Profile(string name) => Path.Combine(machine, name);

    internal string Data(string name) => Path.Combine(roaming, name);

    internal bool IsSetting(string name) => settingsFiles.Contains(name, StringComparer.Ordinal);

    internal IReadOnlyDictionary<string, string?> Web => settings.Web;
    internal const string PortableMarker = "NexusDeck.portable";

    static string? PortableRoot(string application) =>
        File.Exists(Path.Combine(application, PortableMarker)) ? Path.Combine(application, "portable-data") : null;

    internal static string? PortableDownloads(string application) =>
        PortableRoot(application) is string root ? Path.Combine(root, "downloads") : null;

    internal static DeckStorage ForApplication(string application, string local, string roaming)
    {
        var portable = PortableRoot(application);
        return portable is null
            ? new(local, roaming, application)
            : new(Path.Combine(portable, "profile"), Path.Combine(portable, "data"), portable);
    }

    internal static DeckStorage CreateDefault(bool qa)
    {
        var local = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NexusDeck"
        );
        var roaming = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NexusDeck");
        if (qa)
        {
            var temp = Path.Combine(
                Path.GetTempPath(),
                "NexusDeck-QA",
                Environment.ProcessId + "-" + Guid.NewGuid().ToString("N")
            );
            return new(Path.Combine(temp, "local"), Path.Combine(temp, "roaming"), Path.Combine(temp, "app"));
        }
        return ForApplication(AppContext.BaseDirectory, local, roaming);
    }

    internal void Initialize()
    {
        Directory.CreateDirectory(machine);
        Directory.CreateDirectory(roaming);
        var marker = Data(MigrationMarker);
        if (!File.Exists(marker))
        {
            foreach (var name in DataFiles)
            {
                var source = Profile(name);
                var destination = Data(name);
                if (!File.Exists(source) || File.Exists(destination))
                    continue;
                AtomicWrite(destination, File.ReadAllBytes(source), false);
            }
            AtomicWrite(marker, Encoding.ASCII.GetBytes("1"));
        }
        settings = new[] { ApplicationSettings, FallbackSettings }
            .Where(File.Exists)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .Select(ReadSettings)
            .FirstOrDefault(x => x != null)
            ?? new(new(StringComparer.Ordinal), new(StringComparer.Ordinal));
        var changed = false;
        foreach (var name in settingsFiles)
        {
            if (settings.Native.ContainsKey(name))
                continue;
            try
            {
                var source = Profile(name);
                if (!File.Exists(source))
                    continue;
                settings.Native[name] = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(source));
                changed = true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        }
        if (changed || !File.Exists(ApplicationSettings) && !File.Exists(FallbackSettings))
            WriteSettings();
    }

    Preferences? ReadSettings(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.Length > 262144)
                return null;
            var result = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path), json);
            if (result?.Native is null || result.Web is null)
                return null;
            result.Native.Keys.Where(k => !IsSetting(k)).ToList().ForEach(k => result.Native.Remove(k));
            result
                .Web.Keys.Where(k => !WebKeys.Contains(k, StringComparer.Ordinal) || !ValidWebValue(result.Web[k]))
                .ToList()
                .ForEach(k => result.Web.Remove(k));
            return result;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    internal T Read<T>(string name, T fallback)
    {
        try
        {
            if (IsSetting(name))
                return settings.Native.TryGetValue(name, out var value)
                    ? value.Deserialize<T>(json) ?? fallback
                    : fallback;
            return JsonSerializer.Deserialize<T>(File.ReadAllText(Data(name)), json) ?? fallback;
        }
        catch (Exception e)
            when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return fallback;
        }
    }

    internal void Save<T>(string name, T value)
    {
        if (!IsSetting(name))
        {
            AtomicWrite(Data(name), JsonSerializer.SerializeToUtf8Bytes(value, json));
            return;
        }
        bool had = settings.Native.TryGetValue(name, out var previous);
        settings.Native[name] = JsonSerializer.SerializeToElement(value, json);
        try
        {
            WriteSettings();
        }
        catch
        {
            if (had)
                settings.Native[name] = previous;
            else
                settings.Native.Remove(name);
            throw;
        }
    }

    static bool ValidWebValue(string? value) => value is null || value.Length <= 16000;

    internal void SaveWeb(JsonElement entries, bool onlyMissing)
    {
        if (entries.ValueKind != JsonValueKind.Object)
            return;
        var previous = new Dictionary<string, string?>(settings.Web, StringComparer.Ordinal);
        bool changed = false;
        foreach (var item in entries.EnumerateObject())
        {
            if (
                !WebKeys.Contains(item.Name, StringComparer.Ordinal)
                || item.Value.ValueKind is not (JsonValueKind.Null or JsonValueKind.String)
            )
                continue;
            var value = item.Value.GetString();
            if (
                !ValidWebValue(value)
                || settings.Web.TryGetValue(item.Name, out var old) && (onlyMissing || value == old)
            )
                continue;
            settings.Web[item.Name] = value;
            changed = true;
        }
        if (!changed)
            return;
        try
        {
            WriteSettings();
        }
        catch
        {
            settings = settings with { Web = previous };
            throw;
        }
    }

    void WriteSettings()
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(settings, json);
        try
        {
            AtomicWrite(ApplicationSettings, bytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            AtomicWrite(FallbackSettings, bytes);
        }
    }

    internal string? ReadHistory()
    {
        try
        {
            var file = new FileInfo(Data(HistoryFile));
            if (!file.Exists || file.Length > 8_000_000)
                return null;
            var raw = File.ReadAllText(file.FullName);
            using var parsed = JsonDocument.Parse(raw);
            return ValidHistory(parsed.RootElement) ? raw : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    static bool ValidHistory(JsonElement rows) =>
        rows.ValueKind == JsonValueKind.Array
        && rows.GetArrayLength() <= 500
        && rows.EnumerateArray().All(r => r.ValueKind == JsonValueKind.Object);

    internal void SaveHistory(JsonElement rows)
    {
        if (!ValidHistory(rows))
            throw new InvalidDataException();
        var raw = rows.GetRawText();
        if (raw.Length > 2_000_000)
            throw new InvalidDataException();
        AtomicWrite(Data(HistoryFile), Encoding.UTF8.GetBytes(raw));
    }

    internal static void AtomicWrite(string destination, byte[] bytes, bool overwrite = true)
    {
        var folder = Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(folder);
        var temp = Path.Combine(folder, Path.GetFileName(destination) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            try
            {
                File.Move(temp, destination, overwrite);
            }
            catch (IOException) when (!overwrite && File.Exists(destination)) { }
        }
        finally
        {
            try
            {
                File.Delete(temp);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}

sealed partial class Deck
{
    DeckStorage storage = null!;
    Exception? storageStartError;
    string storageScript = "";

    void InitializeStorage()
    {
        storage = DeckStorage.CreateDefault(flags.IsolatedProfile);
        try
        {
            storage.Initialize();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            storageStartError = e;
        }
        DeckLog.Initialize(storage.Profile("logs"));
        if (storageStartError is not null)
            DeckLog.Error("Storage did not start", storageStartError);
    }

    async Task InjectDiskStorage(CoreWebView2 core)
    {
        var payload = JsonSerializer.Serialize(
            new
            {
                web = storage.Web,
                keys = DeckStorage.WebKeys,
                history = storage.ReadHistory(),
            }
        );
        var updated = await core.AddScriptToExecuteOnDocumentCreatedAsync(
            "if(location.origin==='https://nexusdeck.local')Object.defineProperty(window,'__nexusDeckStorage',{value:"
                + payload
                + "});"
        );
        if (storageScript.Length > 0)
            core.RemoveScriptToExecuteOnDocumentCreated(storageScript);
        storageScript = updated;
    }

    // Requests "importWebSettings" and "writeWebSettings" (when disk storage is on): { success } once the entries are on disk.
    object WriteBrowserSettings(WebSettingsRequest p, bool import)
    {
        try
        {
            storage.SaveWeb(p.Entries, import);
            return new { success = true };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            DeckLog.Warn("Saving settings failed", e);
            return new { success = false };
        }
    }

    // Request "writeViewingHistory": { success } once the rows are on disk.
    object WriteViewingHistory(ViewingHistoryWriteRequest p)
    {
        try
        {
            storage.SaveHistory(p.Rows);
            return new { success = true };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            DeckLog.Warn("Saving the viewing history failed", e);
            return new { success = false };
        }
    }
}
