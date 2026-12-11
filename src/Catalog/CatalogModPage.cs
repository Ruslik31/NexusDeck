using System.Text.Json;

sealed record ModDownloadMark(string kind, string? downloaded = null);

sealed record ConfirmedFile(int id, string downloaded, bool main, string version);

sealed record LocalModReceipt(
    string downloaded,
    int fileId,
    bool main,
    string version,
    List<ConfirmedFile>? files = null
);

sealed partial class Deck
{
    const string ReceiptFile = "catalog-downloads.json";
    Dictionary<string, LocalModReceipt> catalogReceipts = new();
    readonly Dictionary<string, ModDownloadMark> viewerMarks = new();
    readonly Dictionary<
        string,
        (string? revision, DateTime until, IReadOnlyCollection<NexusFile> files)
    > latestReceiptFiles = new();
    readonly HashSet<string> latestPending = new();
    bool CatalogQa => args.Contains("--qa-catalog") || args.Contains("--qa-mod-relations");

    static bool IsCatalogId(string id) => id.Length is > 0 and <= 22 && id.All(char.IsAsciiDigit);

    static bool HasDate(string? value) => DateTimeOffset.TryParse(value, out _);

    // The server exposes an author-selected primary flag, but not account-level data on an individual file.
    static NexusFile? PrimaryMain(IEnumerable<NexusFile> files)
    {
        var mains = files
            .Where(f => f.category == "MAIN")
            .OrderByDescending(f => f.date)
            .ThenByDescending(f => f.id)
            .ToArray();
        var primary = mains.Where(f => f.primary).Take(2).ToArray();
        return primary.Length == 1 ? primary[0] : mains.FirstOrDefault();
    }

    static IEnumerable<ConfirmedFile> ConfirmedFiles(LocalModReceipt receipt)
    {
        // Read legacy single-file receipts without guessing any other downloaded archive.
        if (receipt.files is { Count: > 0 })
            return receipt.files;
        return receipt.fileId > 0 && HasDate(receipt.downloaded)
            ? [new(receipt.fileId, receipt.downloaded, receipt.main, receipt.version)]
            : [];
    }

    static bool? CompareDownloadedMain(IReadOnlyCollection<NexusFile> files, LocalModReceipt receipt)
    {
        var latest = PrimaryMain(files);
        if (latest is null)
            return null;
        var mains = files.Where(f => f.category == "MAIN").ToArray();
        var ids = ConfirmedFiles(receipt).Where(f => f.id > 0).ToArray();
        if (ids.Any(f => f.id == latest.id))
            return false;
        // Parallel main files may be mutually exclusive game builds rather than versions of each other.
        if (mains.Length > 1 && (mains.Count(f => f.primary) != 1 || ids.Any(f => mains.Any(m => m.id == f.id))))
            return null;
        return ids.Any(f => f.main) ? true : null;
    }

    FilePicker DecorateDownloadedFiles(FilePicker raw)
    {
        if (!catalogReceipts.TryGetValue(raw.uid, out var receipt))
            return raw;
        var perFile = ConfirmedFiles(receipt)
            .Where(f => f.id > 0 && HasDate(f.downloaded))
            .GroupBy(f => f.id)
            .ToDictionary(g => g.Key, g => g.First().downloaded);
        return raw with
        {
            files = raw
                .files.Select(f => perFile.TryGetValue(f.id, out var date) ? f with { downloaded = date } : f)
                .ToList(),
        };
    }

    bool TryReceiptFiles(Entry mod, out IReadOnlyCollection<NexusFile> files)
    {
        if (
            latestReceiptFiles.TryGetValue(mod.uid, out var match)
            && match.revision == mod.updated
            && match.until > DateTime.UtcNow
        )
        {
            files = match.files;
            return true;
        }
        files = [];
        return false;
    }

    bool? ResolveLocalFileStatus(Entry mod, LocalModReceipt receipt)
    {
        if (TryReceiptFiles(mod, out var files))
            return CompareDownloadedMain(files, receipt);
        return fileCache.TryGetValue(mod.uid, out var pick) && pick.until > DateTime.UtcNow
            ? CompareDownloadedMain(pick.data.files, receipt)
            : null;
    }

    static bool? ReconcileReceiptRefreshStatus(
        bool? exact,
        bool? previous,
        LocalModReceipt receipt,
        string viewerDate,
        bool? viewerStatus
    )
    {
        if (exact.HasValue)
            return exact;
        // Nexus may round its download event differently from our saved receipt.
        // An optional file or an unrelated older download must not supply this fallback.
        if (
            viewerStatus == true
            && receipt.main
            && receipt.fileId > 0
            && DateTimeOffset.TryParse(viewerDate, out var reported)
            && DateTimeOffset.TryParse(receipt.downloaded, out var local)
            && (reported - local).Duration() <= TimeSpan.FromMinutes(2)
        )
            return true;
        return previous == true ? true : null;
    }

    static bool? CompareLinkedMainUpdates(
        IReadOnlyCollection<NexusFile> files,
        LocalModReceipt receipt,
        JsonElement manifest
    )
    {
        var mains = ConfirmedFiles(receipt).Where(f => f.id > 0 && f.main).Select(f => f.id).ToHashSet();
        var links = ArrayOf(Child(manifest, "file_updates")).ToArray();
        if (mains.Count == 0 || links.Length == 0)
            return null;
        foreach (var id in mains)
        {
            // An empty name disables CollectionNextFile's same-name fallback. Only explicit edges count here.
            var target = CollectionNextFile(id, "", manifest);
            if (target <= 0 || target == id || mains.Contains(target))
                continue;
            var candidate = files.FirstOrDefault(f => f.id == target && f.category is "MAIN" or "UPDATE");
            if (candidate is null)
                continue;
            var prior = files.FirstOrDefault(f => f.id == id);
            if (prior?.date > 0 && candidate.date <= prior.date)
                continue;
            return true;
        }
        return null;
    }

    readonly Dictionary<string, DateTime> receiptFileAttempts = new();
    readonly Dictionary<string, (string? revision, DateTime until)> receiptChainAttempts = new();

    async Task VerifyPendingReceiptStatuses(IEnumerable<Entry> pending)
    {
        // A bulk update may include many mods. Request a bounded number of small metadata batches
        // (without changelogs) and give still-unchecked files priority on the next sync.
        var candidates = pending
            .Where(m => IsCatalogId(m.uid) && m.modId > 0 && ValidGame(m.game))
            .DistinctBy(m => m.uid)
            .OrderBy(m => receiptFileAttempts.GetValueOrDefault(m.uid))
            .Take(32)
            .ToArray();
        int chainBudget = 8;
        foreach (var batch in candidates.Chunk(8))
        {
            var fields = new List<string>();
            var vars = new Dictionary<string, string>();
            var ready = new List<(string alias, Entry mod)>();
            for (int i = 0; i < batch.Length; i++)
            {
                var mod = batch[i];
                receiptFileAttempts[mod.uid] = DateTime.UtcNow;
                string gid = "";
                if (
                    ulong.TryParse(mod.uid, out ulong packed)
                    && (packed & uint.MaxValue) == (uint)mod.modId
                    && (packed >> 32) > 0
                )
                    gid = (packed >> 32).ToString(System.Globalization.CultureInfo.InvariantCulture);
                else if (gameIds.TryGetValue(mod.game, out var cached) && uint.TryParse(cached, out uint g) && g > 0)
                    gid = cached;
                if (gid == "")
                    continue;
                var alias = $"f{i}";
                ready.Add((alias, mod));
                fields.Add($"{alias}:modFiles(modId:$m{i},gameId:$g{i}){{fileId category primary date modUid}}");
                vars[$"m{i}"] = mod.modId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                vars[$"g{i}"] = gid;
            }
            if (ready.Count == 0)
                continue;
            try
            {
                string query =
                    "query DeckReceiptFiles("
                    + string.Join(",", vars.Keys.Select(v => "$" + v + ":ID!"))
                    + "){"
                    + string.Join(" ", fields)
                    + "}";
                var res = await Request(CatalogApi, key, new { query, variables = vars });
                var data = Child(res, "data");
                foreach (var (alias, mod) in ready)
                {
                    var nodes = Child(data, alias);
                    if (nodes.ValueKind != JsonValueKind.Array)
                        continue;
                    var files = ParseOfficialFiles(mod, nodes);
                    int idx = library.FindIndex(m => m.uid == mod.uid && m.updated == mod.updated);
                    if (idx < 0 || !catalogReceipts.TryGetValue(mod.uid, out var receipt))
                        continue;
                    latestReceiptFiles[mod.uid] = (mod.updated, DateTime.UtcNow.AddHours(24), files);
                    var current = library[idx];
                    var exact = CompareDownloadedMain(files, receipt);
                    if (
                        !exact.HasValue
                        && current.changed != true
                        && chainBudget > 0
                        && key.Length > 0
                        && ConfirmedFiles(receipt).Any(f => f.main && f.id > 0)
                        && (
                            !receiptChainAttempts.TryGetValue(mod.uid, out var attempted)
                            || attempted.revision != mod.updated
                            || attempted.until <= DateTime.UtcNow
                        )
                    )
                    {
                        chainBudget--;
                        var manifest = await Request(
                            $"https://api.nexusmods.com/v1/games/{mod.game}/mods/{mod.modId}/files.json",
                            key
                        );
                        if (receiptChainAttempts.Count >= 2500 && !receiptChainAttempts.ContainsKey(mod.uid))
                            receiptChainAttempts.Remove(receiptChainAttempts.Keys.First());
                        receiptChainAttempts[mod.uid] = (mod.updated, DateTime.UtcNow.AddHours(6));
                        exact = CompareLinkedMainUpdates(files, receipt, manifest);
                    }
                    if (exact.HasValue)
                        library[idx] = current with { changed = exact };
                }
            }
            catch (Exception e)
                when (e is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
            {
                // Leave uncertain statuses intact and allow manual retry rather than piling on more failing calls.
                break;
            }
        }
    }

    static bool HasNewerExternalDownload(LocalModReceipt receipt, string? observed) =>
        DateTimeOffset.TryParse(observed, out var when)
        && DateTimeOffset.TryParse(receipt.downloaded, out var local)
        && when - local > TimeSpan.FromMinutes(2);

    ModDownloadMark MarkFor(Entry mod)
    {
        var fromLibrary = library.FirstOrDefault(x => x.uid == mod.uid);
        if (catalogReceipts.TryGetValue(mod.uid, out var proof))
        {
            if (
                viewerMarks.TryGetValue(mod.uid, out var external)
                && HasNewerExternalDownload(proof, external.downloaded)
            )
                return external;
            var exact = ResolveLocalFileStatus(mod, proof);
            var reported = fromLibrary?.downloaded ?? mod.downloaded;
            bool newer = HasNewerExternalDownload(proof, reported);
            var shown = newer ? reported : proof.downloaded;
            var changed = newer ? fromLibrary?.changed ?? mod.changed : exact ?? fromLibrary?.changed ?? mod.changed;
            return new(changed == true ? "update" : "downloaded", shown);
        }
        if (viewerMarks.TryGetValue(mod.uid, out var account))
        {
            var baseline = fromLibrary?.downloaded ?? mod.downloaded;
            if (
                DateTimeOffset.TryParse(account.downloaded, out var server)
                && (!DateTimeOffset.TryParse(baseline, out var known) || server >= known)
                && (
                    !catalogReceipts.TryGetValue(mod.uid, out var cached)
                    || !DateTimeOffset.TryParse(cached.downloaded, out var receiptDate)
                    || server >= receiptDate
                )
            )
                return account;
            if (
                account.kind == "none"
                && fromLibrary is null
                && !HasDate(baseline)
                && !catalogReceipts.ContainsKey(mod.uid)
            )
                return account;
        }
        var date = fromLibrary?.downloaded ?? mod.downloaded;
        if (fromLibrary is not null || HasDate(date))
            return new(
                (fromLibrary?.changed ?? mod.changed) == true ? "update" : "downloaded",
                HasDate(date) ? date : null
            );
        return new("unknown");
    }

    async Task ReadViewerMarks(IEnumerable<string> all, CancellationToken cancel = default, bool broadcast = true)
    {
        var account = key;
        var uids = all.Where(IsCatalogId).Distinct().Take(48).ToArray();
        if (account.Length == 0 || uids.Length == 0)
            return;
        try
        {
            const string q =
                "query DeckViewer($uids:[ID!]!,$count:Int){modsByUid(uids:$uids,count:$count){nodes{uid viewerDownloaded viewerUpdateAvailable}}}";
            var res = await Request(
                CatalogApi,
                account,
                new { query = q, variables = new { uids, count = uids.Length } },
                cancel
            );
            if (
                cancel.IsCancellationRequested
                || account != key
                || Child(res, "errors").ValueKind == JsonValueKind.Array
            )
                return;
            var result = new Dictionary<string, ModDownloadMark>();
            foreach (var row in ArrayOf(Child(Child(Child(res, "data"), "modsByUid"), "nodes")))
            {
                string id = S(row, "uid"),
                    downloaded = S(row, "viewerDownloaded");
                if (!uids.Contains(id))
                    continue;
                var updated = Child(row, "viewerUpdateAvailable");
                if (HasDate(downloaded))
                    result[id] = new(updated.ValueKind == JsonValueKind.True ? "update" : "downloaded", downloaded);
                else if (Child(row, "viewerDownloaded").ValueKind == JsonValueKind.Null)
                    result[id] = new("none");
            }
            if (viewerMarks.Count > 2500)
                viewerMarks.Clear();
            foreach (var (id, mark) in result)
                viewerMarks[id] = mark;
            if (broadcast && result.Count > 0)
                Send(
                    new
                    {
                        type = "catalogMarks",
                        rows = result.ToDictionary(
                            x => x.Key,
                            x => FindMod(x.Key) is Entry mod ? MarkFor(mod) : x.Value
                        ),
                    }
                );
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        catch
        { /* Catalog remains usable with imported history when the account lookup fails. */
        }
    }

    void RecordCatalogReceipt(Entry mod, NexusFile file)
    {
        var downloaded = DateTimeOffset.UtcNow.ToString("O");
        var confirmed = new ConfirmedFile(file.id, downloaded, file.category == "MAIN", file.version);
        var previous = catalogReceipts.TryGetValue(mod.uid, out var old) ? ConfirmedFiles(old) : [];
        var records = previous.Where(x => x.id != file.id).Prepend(confirmed).Take(128).ToList();
        var receipt = new LocalModReceipt(downloaded, file.id, confirmed.main, file.version, records);
        catalogReceipts[mod.uid] = receipt;
        viewerMarks.Remove(mod.uid);
        try
        {
            Save(ReceiptFile, catalogReceipts);
        }
        catch
        { /* File download has already succeeded. */
        }
        AttachCompletedDownload(mod, file, receipt);
        Send(
            new
            {
                type = "downloadReceipt",
                uid = mod.uid,
                fileId = file.id,
                downloaded,
            }
        );
        if (!IsCatalogId(mod.uid))
            Send(
                new
                {
                    type = "catalogMarks",
                    rows = new Dictionary<string, ModDownloadMark>
                    {
                        { mod.uid, new("downloaded", receipt.downloaded) },
                    },
                }
            );
        Send(new { type = "refreshVisible", afterDownload = true });
    }

    async Task SendCatalogFiles(string uid, string id)
    {
        var mod = FindMod(uid);
        if (mod is null)
        {
            Send(
                new
                {
                    type = "catalogFiles",
                    id,
                    uid,
                    error = true,
                }
            );
            return;
        }
        try
        {
            Send(
                new
                {
                    type = "catalogFiles",
                    id,
                    uid,
                    data = await GetFiles(mod),
                }
            );
        }
        catch
        {
            Send(
                new
                {
                    type = "catalogFiles",
                    id,
                    uid,
                    error = true,
                }
            );
        }
    }

    static NexusFile? SingleQuickFile(IEnumerable<NexusFile> files)
    {
        var current = files.Where(f => f.category != "OLD_VERSION").Take(2).ToArray();
        return current.Length == 1 && current[0].category == "MAIN" ? current[0] : null;
    }

    async Task DownloadLatestCatalog(string uid, string id, bool manager = false)
    {
        if (!DependencyRequestId(id))
            return;
        void Err(string error) =>
            Send(
                new
                {
                    type = "latestDone",
                    id,
                    uid,
                    error,
                }
            );
        var qa = CatalogQa || args.Contains("--qa-dependencies");
        if (!latestPending.Add(uid))
        {
            Err(L("This file is already queued."));
            return;
        }
        try
        {
            var account = key;
            var mod = FindMod(uid);
            if (mod is null)
            {
                Err(L("Couldn't find this mod in the catalog."));
                return;
            }
            var picker = await GetFiles(mod, fresh: true);
            if (account != key)
            {
                Err(L("The Nexus account changed. Open the download window again."));
                return;
            }
            var only = SingleQuickFile(picker.files);
            if (only is null)
            {
                Send(
                    new
                    {
                        type = "latestDone",
                        id,
                        uid,
                        qa,
                        choose = true,
                        fileId = picker.defaultId,
                        data = picker,
                    }
                );
                return;
            }
            if (manager)
            {
                if (IsQueued(uid, only.id))
                {
                    Err(L("This file is already queued."));
                    return;
                }
                if (qa)
                {
                    Send(
                        new
                        {
                            type = "latestDone",
                            id,
                            uid,
                            qa,
                            manager,
                            fileId = only.id,
                            version = only.version,
                        }
                    );
                    return;
                }
                if (transfers.Count(QueueActive) >= 8)
                {
                    Err(L("The queue is full."));
                    return;
                }
                var managerWork = StartBackground(uid, only.id, "", manager: true);
                Send(
                    new
                    {
                        type = "latestDone",
                        id,
                        uid,
                        manager,
                        fileId = only.id,
                        version = only.version,
                    }
                );
                await managerWork;
                return;
            }
            if (key.Length == 0 && !qa)
            {
                Err(L("Connect Nexus in Settings to use background downloads."));
                return;
            }

            using var check = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var (rows, unlisted, confirmedEmpty) = await ReadDependencies(mod, check.Token);
            if (account != key)
            {
                Err(L("The Nexus account changed. Open the download window again."));
                return;
            }
            if (rows.Length > 0 || unlisted > 0)
            {
                Send(
                    new
                    {
                        type = "latestDone",
                        id,
                        uid,
                        qa,
                        requirements = true,
                        fileId = only.id,
                    }
                );
                return;
            }
            if (!confirmedEmpty)
            {
                Send(
                    new
                    {
                        type = "latestDone",
                        id,
                        uid,
                        qa,
                        choose = true,
                        fileId = only.id,
                        data = picker,
                        error = L("Couldn't check requirements on Nexus. Try again."),
                    }
                );
                return;
            }
            if (IsQueued(uid, only.id))
            {
                Err(L("This file is already queued."));
                return;
            }
            if (qa)
            {
                Send(
                    new
                    {
                        type = "latestDone",
                        id,
                        uid,
                        qa = true,
                        fileId = only.id,
                        version = only.version,
                    }
                );
                return;
            }
            if (transfers.Count(QueueActive) >= 8)
            {
                Err(L("The queue is full."));
                return;
            }
            var work = StartBackground(uid, only.id, "");
            Send(
                new
                {
                    type = "latestDone",
                    id,
                    uid,
                    fileId = only.id,
                    version = only.version,
                }
            );
            await work;
        }
        catch
        {
            Send(
                new
                {
                    type = "latestDone",
                    id,
                    uid,
                    qa,
                    choose = true,
                    error = L("Couldn't get the latest version. Try choosing a file manually."),
                }
            );
        }
        finally
        {
            latestPending.Remove(uid);
        }
    }
}
