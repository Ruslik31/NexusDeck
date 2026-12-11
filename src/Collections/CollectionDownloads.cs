using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

sealed class NexusQuotaException(string message) : InvalidOperationException(message);

sealed partial class Deck
{
    const string CollectionReceiptFile = "NexusDeck-collection.json";

    sealed record CollectionArchive(string key, int fileId, string name, long bytes);

    sealed record CollectionRunReceipt(string game, string slug, int revision, CollectionArchive[] files);

    sealed record CollectionIssue(string name, string code, string url = "");

    sealed record CollectionTransferSpec(
        Entry mod,
        NexusFile file,
        string folder,
        bool premium,
        CancellationToken cancel,
        Action<Transfer> attached
    );

    sealed class CollectionBatch(string id, CollectionDetail detail, bool optional)
    {
        public readonly string Id = id;
        public readonly CollectionDetail Detail = detail;
        public readonly bool Optional = optional;
        public readonly CancellationTokenSource Cancel = new();
        public readonly List<CollectionIssue> Issues = [];
        public int Total,
            Finished,
            Success;
        public string State = "preparing",
            Folder = "",
            Current = "",
            Code = "";
        public Transfer? Transfer;
    }

    readonly List<CollectionBatch> collectionBatches = [];

    string CollectionKey(string game, string slug, int revision) =>
        game + "/" + slug + "/" + revision.ToString(CultureInfo.InvariantCulture);

    static string SafeCollectionFolderPart(string raw)
    {
        var safe = new string(
            raw.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' or ' ' ? c : '_').Take(74).ToArray()
        ).Trim(' ', '.');
        if (safe.Length == 0)
            safe = "Collection";
        if (
            Regex.IsMatch(
                safe.Split('.')[0].TrimEnd(),
                @"\A(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
            )
        )
            safe = "_" + safe;
        return safe;
    }

    static string PrepareCollectionFolder(string root, CollectionDetail detail)
    {
        string baseDir = Path.GetFullPath(root),
            parent = Path.Combine(baseDir, "Collections");
        Directory.CreateDirectory(parent);
        RequireRealCollectionDir(parent);
        var card = detail.card;
        var folder = Path.Combine(
            parent,
            SafeCollectionFolderPart(card.name)
                + " ["
                + card.game
                + "-"
                + card.slug
                + " r"
                + detail.selected.revision.ToString(CultureInfo.InvariantCulture)
                + "]"
        );
        // Keep the leaf reasonable on Windows even for a long game and slug pair.
        if (Path.GetFileName(folder).Length > 144)
        {
            var fingerprint = Convert.ToHexString(
                System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(card.game + "/" + card.slug))
            )[..14];
            folder = Path.Combine(
                parent,
                SafeCollectionFolderPart(card.name)
                    + " ["
                    + fingerprint
                    + " r"
                    + detail.selected.revision.ToString(CultureInfo.InvariantCulture)
                    + "]"
            );
        }
        Directory.CreateDirectory(folder);
        RequireRealCollectionDir(folder);
        return folder;
    }

    static void RequireRealCollectionDir(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Collection folder cannot be a shortcut.");
    }

    static List<CollectionArchive> ReadCollectionReceipt(string dir, CollectionDetail detail)
    {
        var path = Path.Combine(dir, CollectionReceiptFile);
        if (!File.Exists(path))
            return [];
        var info = new FileInfo(path);
        if (info.Length > 8_000_000 || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            return [];
        try
        {
            var data = JsonSerializer.Deserialize<CollectionRunReceipt>(File.ReadAllText(path));
            return
                data is not null
                && data.game == detail.card.game
                && data.slug == detail.card.slug
                && data.revision == detail.selected.revision
                && data.files != null
                ? data
                    .files.Where(f =>
                        f != null
                        && f.fileId > 0
                        && f.bytes > 0
                        && f.key is { Length: > 0 }
                        && f.name is { Length: > 0 }
                        && Path.GetFileName(f.name) == f.name
                        && !f.name.Contains(':')
                    )
                    .ToList()
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    static bool ExistingCollectionArchive(string dir, CollectionArchive f)
    {
        if (Path.GetFileName(f.name) != f.name || f.name.Contains(':') || f.bytes <= 0)
            return false;
        var onDisk = new FileInfo(Path.Combine(dir, f.name));
        return onDisk.Exists && onDisk.Length == f.bytes && (onDisk.Attributes & FileAttributes.ReparsePoint) == 0;
    }

    static void SaveCollectionReceipt(string dir, CollectionDetail d, List<CollectionArchive> files)
    {
        RequireRealCollectionDir(dir);
        var path = Path.Combine(dir, CollectionReceiptFile);
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Invalid collection receipt.");
        DeckStorage.AtomicWrite(
            path,
            JsonSerializer.SerializeToUtf8Bytes(
                new CollectionRunReceipt(d.card.game, d.card.slug, d.selected.revision, files.ToArray())
            )
        );
    }

    static CollectionItem[] OrderedDownloadItems(IEnumerable<CollectionItem> rows, bool optional) =>
        rows.Where(row => optional || !row.optional).DistinctBy(row => (row.game, row.uid, row.fileId)).ToArray();

    static int CollectionNextFile(int pinned, string logical, JsonElement manifest)
    {
        var files = ArrayOf(Child(manifest, "files"))
            .Where(x => CatNumber(x, "file_id") > 0 && CatNumber(x, "file_id") <= int.MaxValue)
            .ToArray();
        var available = files
            .Where(x =>
                S(x, "category_name").ToUpperInvariant() is "MAIN" or "UPDATE" or "OPTIONAL" or "MISCELLANEOUS"
                || CatNumber(x, "category_id") is 1 or 2 or 3 or 5
            )
            .DistinctBy(x => CatNumber(x, "file_id"))
            .ToDictionary(x => (int)CatNumber(x, "file_id"));
        var edges = ArrayOf(Child(manifest, "file_updates"))
            .Where(x => CatNumber(x, "new_file_id") is > 0 and <= int.MaxValue)
            .ToLookup(
                x => (int)Math.Min(int.MaxValue, CatNumber(x, "old_file_id")),
                x => (int)CatNumber(x, "new_file_id")
            );
        int id = pinned;
        var seen = new HashSet<int>();
        while (seen.Add(id) && seen.Count <= 1000)
        {
            var next = edges[id].Distinct().ToArray();
            if (next.Length == 0)
                break;
            if (next.Length != 1 || seen.Contains(next[0]))
                return 0;
            id = next[0];
        }
        if (id != pinned)
            return available.ContainsKey(id) ? id : 0;
        // With no explicit update edge, don't silently swap in a different main/optional file.
        if (available.ContainsKey(pinned))
            return pinned;
        if (string.IsNullOrWhiteSpace(logical))
            return 0;
        var same = available
            .Where(x => string.Equals(S(x.Value, "name"), logical, StringComparison.OrdinalIgnoreCase))
            .Take(2)
            .ToArray();
        return same.Length == 1 ? same[0].Key : 0;
    }

    void BroadcastCollectionDownloads()
    {
        Send(
            new
            {
                type = "collectionDownloads",
                rows = collectionBatches
                    .Select(j => new
                    {
                        j.Id,
                        j.Detail.card.game,
                        j.Detail.card.slug,
                        j.Detail.card.name,
                        j.Detail.selected.revision,
                        j.Total,
                        j.Success,
                        j.Finished,
                        j.State,
                        j.Current,
                        j.Code,
                        hasFolder = j.Folder.Length > 0,
                        issues = j.Issues.Take(75).ToArray(),
                        issueCount = j.Issues.Count,
                        loaded = j.Transfer?.Loaded ?? 0,
                        expected = j.Transfer?.Expected ?? 0,
                    })
                    .ToArray(),
            }
        );
    }

    bool CollectionBatchIsActive => collectionBatches.Any(x => x.State is "preparing" or "active");

    void CancelCollectionBatch(string id) =>
        collectionBatches.FirstOrDefault(x => x.Id == id && x.State is "preparing" or "active")?.Cancel.Cancel();

    void OpenCollectionBatchFolder(string id)
    {
        var job = collectionBatches.FirstOrDefault(j => j.Id == id);
        if (job is not null && job.Folder.Length > 0 && Directory.Exists(job.Folder))
        {
            RequireRealCollectionDir(job.Folder);
            Open(job.Folder);
        }
    }

    async Task StartCollectionBatch(JsonElement input)
    {
        if (lastCollectionDownloadDetail is not CollectionDetail detail)
        {
            Send(new { type = "collectionDownloadIssue", code = "missing" });
            return;
        }
        string game = CatInput(input, "game", 81),
            slug = CatInput(input, "slug", 80);
        if (
            !int.TryParse(S(input, "revision"), out var revision)
            || CollectionKey(game, slug, revision)
                != CollectionKey(detail.card.game, detail.card.slug, detail.selected.revision)
            || detail.selected.managerUrl.Length == 0
        )
        {
            Send(new { type = "collectionDownloadIssue", code = "missing" });
            return;
        }
        if (CollectionBatchIsActive)
        {
            Send(new { type = "collectionDownloadIssue", code = "busy" });
            return;
        }
        if (key.Length == 0)
        {
            Send(new { type = "collectionDownloadIssue", code = "account" });
            return;
        }
        bool optional = Child(input, "optional").ValueKind == JsonValueKind.True;
        var rows = OrderedDownloadItems(detail.selected.items, optional);
        var batch = new CollectionBatch(Guid.NewGuid().ToString("N"), detail, optional) { Total = rows.Length };
        collectionBatches.RemoveAll(x =>
            x.Detail.card.game == game && x.Detail.card.slug == slug && x.Detail.selected.revision == revision
        );
        foreach (var resource in detail.selected.resources.Where(r => optional || !r.optional))
            batch.Issues.Add(new(resource.name, "external", resource.url));
        collectionBatches.Insert(0, batch);
        if (collectionBatches.Count > 8)
            collectionBatches.RemoveAt(8);
        BroadcastCollectionDownloads();
        var cancel = batch.Cancel.Token;
        try
        {
            var accountKey = key;
            var account = await Request(ApiRoot + "users/validate.json", accountKey, null, cancel);
            bool premium = Child(account, "is_premium").ValueKind == JsonValueKind.True;
            cancel.ThrowIfCancellationRequested();
            batch.Folder = PrepareCollectionFolder(TargetFolder(), detail);
            var completed = ReadCollectionReceipt(batch.Folder, detail);
            var known = completed.GroupBy(x => x.key).ToDictionary(g => g.Key, g => g.Last());
            var fileLists = new Dictionary<string, JsonElement>();
            batch.State = "active";
            foreach (var row in rows)
            {
                cancel.ThrowIfCancellationRequested();
                if (accountKey != key)
                    throw new InvalidOperationException("Nexus account changed.");
                string name = CollectionItemName(row),
                    itemKey = row.game + ":" + row.uid + ":" + row.fileId.ToString(CultureInfo.InvariantCulture);
                batch.Current = name;
                batch.Transfer = null;
                BroadcastCollectionDownloads();
                try
                {
                    if (
                        known.TryGetValue(itemKey, out var previous)
                        && ExistingCollectionArchive(batch.Folder, previous)
                    )
                    {
                        batch.Success++;
                        continue;
                    }
                    if (row.modId <= 0 || !ValidGame(row.game) || !ValidCollectionModUid(row.uid))
                    {
                        batch.Issues.Add(new(name, "missing", row.url));
                        continue;
                    }
                    var mod = new Entry(row.uid, name, row.game, row.modId);
                    NexusFile? file = CollectionPinnedFile(row);
                    if (row.updatePolicy == "latest" || row.updatePolicy == "prefer" && file is null)
                    {
                        if (!fileLists.TryGetValue(row.uid, out var updates))
                        {
                            updates = await Request(
                                ApiRoot + $"games/{row.game}/mods/{row.modId}/files.json",
                                accountKey,
                                null,
                                cancel
                            );
                            if (fileLists.Count >= 64)
                                fileLists.Clear();
                            fileLists[row.uid] = updates;
                        }
                        file = ResolveCollectionUpdatedFile(row, updates);
                    }
                    if (file is null)
                    {
                        batch.Issues.Add(new(name, "unmatched", row.url));
                        continue;
                    }
                    if (
                        file.bytes > 0
                        && AvailableCollectionSpace(batch.Folder) is long remaining
                        && file.bytes > remaining
                    )
                    {
                        batch.State = "paused";
                        batch.Code = "disk";
                        batch.Issues.Add(new(name, "disk", row.url));
                        break;
                    }
                    await StartBackground(
                        mod.uid,
                        file.id,
                        "",
                        collection: new(mod, file, batch.Folder, premium, cancel, t => batch.Transfer = t)
                    );
                    cancel.ThrowIfCancellationRequested();
                    if (batch.Transfer is { Status: "complete", Message.Length: > 0 } transfer)
                    {
                        var archive = new FileInfo(Path.Combine(batch.Folder, transfer.Message));
                        if (!archive.Exists || archive.Length <= 0)
                            throw new IOException("Collection archive missing.");
                        var receipt = new CollectionArchive(itemKey, file.id, archive.Name, archive.Length);
                        known[itemKey] = receipt;
                        SaveCollectionReceipt(batch.Folder, detail, known.Values.ToList());
                        batch.Success++;
                    }
                    else
                    {
                        var status = batch.Transfer?.Status;
                        batch.Issues.Add(new(name, status == "authorization" ? "authorization" : "download", row.url));
                        if (status is "authorization" or "rate" or "disk")
                        {
                            batch.Code = status;
                            batch.State = "paused";
                            break;
                        }
                    }
                }
                catch (OperationCanceledException) when (cancel.IsCancellationRequested)
                {
                    throw;
                }
                catch (NexusQuotaException)
                {
                    batch.State = "paused";
                    batch.Code = "rate";
                    break;
                }
                catch
                {
                    batch.Issues.Add(new(name, "download", row.url));
                }
                finally
                {
                    batch.Finished++;
                    batch.Transfer = null;
                    BroadcastCollectionDownloads();
                }
            }
            if (batch.State == "active")
                batch.State = batch.Issues.Count > 0 ? "partial" : "complete";
            if (batch.Folder.Length > 0 && batch.Issues.Count > 0 && batch.State != "cancelled")
            {
                var report = Path.Combine(batch.Folder, "NexusDeck-collection-issues.json");
                if (!File.Exists(report) || (File.GetAttributes(report) & FileAttributes.ReparsePoint) == 0)
                    DeckStorage.AtomicWrite(report, JsonSerializer.SerializeToUtf8Bytes(batch.Issues, json));
            }
        }
        catch (OperationCanceledException)
        {
            batch.State = "cancelled";
        }
        catch
        {
            batch.State = "error";
            batch.Code = "download";
        }
        finally
        {
            batch.Current = "";
            batch.Transfer = null;
            BroadcastCollectionDownloads();
            batch.Cancel.Dispose();
        }
    }

    static long? AvailableCollectionSpace(string folder)
    {
        try
        {
            var root = Path.GetPathRoot(folder);
            return root is not null ? new DriveInfo(root).AvailableFreeSpace : null;
        }
        catch
        {
            return null;
        }
    }

    static bool IsCollectionDiskFull(IOException error) => (error.HResult & 0xffff) is 39 or 112;

    static string CollectionItemName(CollectionItem row) =>
        row.name.Length > 0 ? row.name
        : row.fileName.Length > 0 ? row.fileName
        : "#" + row.fileId.ToString(CultureInfo.InvariantCulture);

    static NexusFile? CollectionPinnedFile(CollectionItem row) =>
        row.fileId > 0
        && row.category is not ("" or "DELETED" or "QUARANTINED")
        && (row.category != "ARCHIVED" || row.updatePolicy is not ("prefer" or "latest"))
            ? new NexusFile(
                row.fileId,
                row.fileName.Length > 0 ? row.fileName : CollectionItemName(row),
                row.version,
                row.category,
                0,
                row.bytes,
                false,
                []
            )
            : null;

    static NexusFile? ResolveCollectionUpdatedFile(CollectionItem row, JsonElement list)
    {
        int id = CollectionNextFile(row.fileId, row.fileName, list);
        if (id <= 0)
            return null;
        var raw = ArrayOf(Child(list, "files")).SingleOrDefault(x => CatNumber(x, "file_id") == id);
        return raw.ValueKind == JsonValueKind.Object
            ? new NexusFile(
                id,
                CatInput(raw, "name", 240),
                CatInput(raw, "version", 100),
                S(raw, "category_name"),
                CatNumber(raw, "uploaded_timestamp"),
                CatNumber(raw, "size_in_bytes"),
                false,
                []
            )
            : null;
    }
}
