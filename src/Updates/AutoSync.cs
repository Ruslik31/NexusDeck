sealed partial class Deck
{
    const string SyncOptionsFile = "sync-preferences.json",
        SyncTimesFile = "sync-times.json";

    readonly SyncSchedule sync = new();
    bool autoSyncRunning;
    System.Windows.Forms.Timer? autoSyncTimer;

    void LoadSyncPreferences() =>
        sync.Load(Read(SyncOptionsFile, new SyncOptions()), Read(SyncTimesFile, new SyncTimes()));

    void SaveSyncTimes() => Save(SyncTimesFile, sync.Times);

    void ResetSyncState()
    {
        sync.Reset();
        SaveSyncTimes();
    }

    void SetSyncPreference(string name, string value)
    {
        if (sync.SetPreference(name, value) is not bool enabled)
            return;
        Save(SyncOptionsFile, sync.Options);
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
        if (transfers.Any(QueueActive))
            return;
        var now = DateTimeOffset.UtcNow;
        var (import, check) = sync.Due(now, force);
        if (!import && !check)
            return;
        autoSyncRunning = true;
        try
        {
            if (import)
            {
                sync.HistoryStarted(now);
                var history = await ReadSavedNexusHistory();
                if (IsDisposed)
                    return;
                if (history is { entries: not null, message: null })
                {
                    var merged = MergeHistory(history.entries);
                    if (merged.changed > 0)
                    {
                        libraryStore.SaveLibrary(storage);
                        PublishLibraryMarks(library);
                        check |= sync.ModsAuto;
                    }
                    sync.HistoryRead(DateTimeOffset.UtcNow);
                    SaveSyncTimes();
                }
                else
                    sync.HistoryUnavailable();
            }
            if (check)
            {
                sync.CheckStarted(now);
                if (library.Count > 0)
                {
                    await Refresh(quiet: true);
                    sync.CheckFinished(DateTimeOffset.UtcNow);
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
            sync.Failed(import, check, DateTimeOffset.UtcNow);
        }
        finally
        {
            autoSyncRunning = false;
            if (!IsDisposed)
                State();
        }
    }

    (int added, int changed) MergeHistory(IEnumerable<Entry> rows) => libraryStore.MergeHistory(rows);

    static (string? date, bool? changed) ChooseRefreshBaseline(
        Entry current,
        string downloaded,
        string published,
        bool? status
    ) => LibraryStore.ChooseRefreshBaseline(current, downloaded, published, status);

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
            libraryStore.SaveLibrary(storage);
        }
        catch (IOException) { }
        State();
        PublishLibraryMarks([latest]);
    }
}
