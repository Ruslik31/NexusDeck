sealed partial class Deck
{
    const string SyncOptionsFile = "sync-preferences.json",
        SyncTimesFile = "sync-times.json";

    sealed record SyncOptions(bool history = true, bool mods = true);

    sealed record SyncTimes(DateTimeOffset? history = null, DateTimeOffset? mods = null);

    bool syncHistoryAuto = true,
        syncModsAuto = true,
        autoSyncRunning;
    DateTimeOffset? lastImportedAt,
        lastCheckedAt;
    DateTimeOffset nextHistory,
        nextCheck;
    string historySyncState = "idle";
    System.Windows.Forms.Timer? autoSyncTimer;

    void LoadSyncPreferences()
    {
        var options = Read(SyncOptionsFile, new SyncOptions());
        syncHistoryAuto = options.history;
        syncModsAuto = options.mods;
        var times = Read(SyncTimesFile, new SyncTimes());
        lastImportedAt = times.history;
        lastCheckedAt = times.mods;
        nextHistory = lastImportedAt?.AddMinutes(20) ?? DateTimeOffset.MinValue;
        nextCheck = lastCheckedAt?.AddMinutes(30) ?? DateTimeOffset.MinValue;
    }

    void SaveSyncTimes() => Save(SyncTimesFile, new SyncTimes(lastImportedAt, lastCheckedAt));

    void ResetSyncState()
    {
        nextHistory = nextCheck = DateTimeOffset.MinValue;
        lastImportedAt = lastCheckedAt = null;
        historySyncState = "idle";
        SaveSyncTimes();
    }

    void SetSyncPreference(string name, string value)
    {
        if (name != "history" && name != "mods" || !bool.TryParse(value, out bool enabled))
            return;
        if (name == "history")
        {
            syncHistoryAuto = enabled;
            if (enabled)
                nextHistory = DateTimeOffset.MinValue;
        }
        else
        {
            syncModsAuto = enabled;
            if (enabled)
                nextCheck = DateTimeOffset.MinValue;
        }
        Save(SyncOptionsFile, new SyncOptions(syncHistoryAuto, syncModsAuto));
        State();
        if (enabled)
            _ = RunAutoSync();
    }

    void StartAutoSync()
    {
        if (autoSyncTimer != null)
            return;
        autoSyncTimer = new System.Windows.Forms.Timer { Interval = 60_000 };
        autoSyncTimer.Tick += async (_, _) => await RunAutoSync();
        Activated += async (_, _) => await RunAutoSync();
        FormClosed += (_, _) => autoSyncTimer.Dispose();
        autoSyncTimer.Start();
        _ = RunAutoSync();
    }

    async Task RunAutoSync(bool force = false)
    {
        if (
            IsDisposed
            || appUpdateShuttingDown
            || busy
            || autoSyncRunning
            || session != null
            || demo
            || key.Length == 0
        )
            return;
        if (transfers.Any(t => t.Status is "queued" or "link" or "active"))
            return;
        var now = DateTimeOffset.UtcNow;
        bool import = syncHistoryAuto && (force || nextHistory <= now);
        bool check = syncModsAuto && (force || nextCheck <= now);
        if (!import && !check)
            return;
        autoSyncRunning = true;
        try
        {
            if (import)
            {
                nextHistory = now.AddMinutes(20);
                var history = await ReadSavedNexusHistory();
                if (IsDisposed)
                    return;
                if (history is { entries: not null, message: null })
                {
                    var merged = MergeHistory(history.entries);
                    if (merged.changed > 0)
                    {
                        Save("mods.json", library);
                        PublishLibraryMarks(library);
                        check |= syncModsAuto;
                    }
                    historySyncState = "ready";
                    lastImportedAt = DateTimeOffset.UtcNow;
                    SaveSyncTimes();
                }
                else
                    historySyncState = "unavailable";
            }
            if (check)
            {
                nextCheck = now.AddMinutes(30);
                if (library.Count > 0)
                {
                    await Refresh(quiet: true);
                    lastCheckedAt = DateTimeOffset.UtcNow;
                    SaveSyncTimes();
                }
            }
            Send(new { type = "refreshVisible" });
        }
        catch (Exception ex)
            when (ex
                    is HttpRequestException
                        or InvalidOperationException
                        or IOException
                        or TaskCanceledException
                        or System.Text.Json.JsonException
            )
        {
            if (import && historySyncState == "idle")
                historySyncState = "unavailable";
            if (check)
                nextCheck = DateTimeOffset.UtcNow.AddMinutes(10);
        }
        finally
        {
            autoSyncRunning = false;
            if (!IsDisposed)
                State();
        }
    }

    (int added, int changed) MergeHistory(IEnumerable<Entry> rows)
    {
        var positions = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < library.Count; i++)
            positions.TryAdd(library[i].uid, i);
        int added = 0,
            changed = 0;
        foreach (var row in rows.Where(row => row is not null))
        {
            if (!IsCatalogId(row.uid ?? "") || row.game is null || !ValidGame(row.game))
                continue;
            var hasDownload = DateTimeOffset.TryParse(row.downloaded, out var downloaded);
            if (positions.TryGetValue(row.uid!, out var position))
            {
                var before = library[position];
                if (hasDownload && (!DateTimeOffset.TryParse(before.downloaded, out var saved) || downloaded > saved))
                {
                    bool? stale = before.changed == true ? true : null; // Import knows the mod and date, not which archive was downloaded.
                    library[position] = before with { downloaded = row.downloaded, changed = stale };
                    changed++;
                }
                continue;
            }
            var name = string.IsNullOrWhiteSpace(row.name)
                ? L("Mod {0}", row.uid)
                : row.name[..Math.Min(row.name.Length, 180)];
            var hasUpdate = DateTimeOffset.TryParse(row.updated, out _);
            positions[row.uid!] = library.Count;
            library.Add(
                new Entry(
                    row.uid!,
                    name,
                    row.game,
                    Math.Max(0, row.modId),
                    downloaded: hasDownload ? row.downloaded : null,
                    updated: hasUpdate ? row.updated : null,
                    changed: null
                )
            );
            added++;
            changed++;
        }
        return (added, changed);
    }

    static (string? date, bool? changed) ChooseRefreshBaseline(
        Entry current,
        string downloaded,
        string published,
        bool? status
    )
    {
        if (
            DateTimeOffset.TryParse(downloaded, out var reported)
            && (!DateTimeOffset.TryParse(current.downloaded, out var saved) || reported >= saved)
        )
            return (downloaded, status);
        // Publishing or downloading a different file cannot prove that the selected version is current.
        var samePublication =
            DateTimeOffset.TryParse(current.updated, out var prior)
            && DateTimeOffset.TryParse(published, out var now)
            && prior == now;
        bool? fallback =
            current.changed == true ? true
            : samePublication ? current.changed
            : null;
        return (current.downloaded, fallback);
    }

    void PublishLibraryMarks(IEnumerable<Entry> rows)
    {
        var marks = new Dictionary<string, ModDownloadMark>();
        foreach (var mod in rows)
        {
            // A concurrent catalog lookup may have returned a stale "not downloaded".
            viewerMarks.Remove(mod.uid);
            marks[mod.uid] = MarkFor(mod);
        }
        if (marks.Count > 0)
            Send(new { type = "catalogMarks", rows = marks });
    }

    void AttachCompletedDownload(Entry mod, NexusFile file, LocalModReceipt receipt)
    {
        if (!IsCatalogId(mod.uid))
            return;
        int i = library.FindIndex(x => x.uid == mod.uid);
        var current = i >= 0 ? library[i] : mod;
        if (
            !TryReceiptFiles(current, out _)
            && current.updated == mod.updated
            && fileCache.TryGetValue(mod.uid, out var pick)
            && pick.until > DateTime.UtcNow
        )
            latestReceiptFiles[mod.uid] = (current.updated, DateTime.UtcNow.AddHours(24), pick.data.files);
        var exact = TryReceiptFiles(current, out var known) ? CompareDownloadedMain(known, receipt) : null;
        var latest = current with
        {
            downloaded = receipt.downloaded,
            changed = exact ?? (current.changed == true ? true : null),
        };
        if (i >= 0)
            library[i] = latest;
        else
            library.Add(latest);
        demo = false;
        try
        {
            Save("mods.json", library);
        }
        catch (IOException) { }
        State();
        PublishLibraryMarks([latest]);
    }
}
