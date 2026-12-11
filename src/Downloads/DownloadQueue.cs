/// <summary>One download in the queue. Status: queued, link, active (running); complete, cancelled, error,
/// authorization, disk, rate (ended).</summary>
sealed class Transfer(string id, string name, string version)
{
    public string Id { get; } = id;
    public string ModUid { get; init; } = "";
    public int FileId { get; init; }
    public bool Manager { get; init; }
    public string? CollectionFolder { get; init; }
    public string Name { get; } = name;
    public string Version { get; } = version;
    public DateTimeOffset QueuedAt { get; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
    public string Status { get; set; } = "queued";
    public string Message { get; set; } = "";
    public long Expected { get; set; }
    public long Loaded { get; set; }
    public CancellationTokenSource Cancel { get; } = new();
}

/// <summary>
/// The download list the UI shows, newest first: which downloads may start and which are kept. Downloads run
/// elsewhere and update their Transfer. Used on the UI thread only.
/// </summary>
sealed class DownloadQueue
{
    /// <summary>Ended downloads are dropped, oldest first, past this many entries.</summary>
    public const int Kept = 50;

    readonly List<Transfer> items = [];

    public IReadOnlyList<Transfer> Items => items;

    /// <summary>Waiting, getting its link, or downloading.</summary>
    public static bool IsActive(Transfer job) => job.Status is "queued" or "link" or "active";

    public bool IsQueued(string uid, int file) => items.Any(x => x.ModUid == uid && x.FileId == file && IsActive(x));

    /// <summary>
    /// Adds a download of <paramref name="file"/> at the top, unless the same file is already active or
    /// <paramref name="limit"/> downloads are active; then returns null and why. An earlier "authorization" entry for
    /// a file of the same name is replaced.
    /// </summary>
    public Transfer? TryAdd(
        string uid,
        NexusFile file,
        bool manager,
        string? collectionFolder,
        int limit,
        out string refusal
    )
    {
        refusal = "";
        if (IsQueued(uid, file.id))
        {
            refusal = Deck.L("This file is already queued.");
            return null;
        }
        if (items.Count(IsActive) >= limit)
        {
            refusal = Deck.L("The queue is full. Wait or cancel one of the downloads.");
            return null;
        }
        items.RemoveAll(x => x.Status == "authorization" && x.Name == file.name);
        var job = new Transfer(Guid.NewGuid().ToString("N"), file.name, file.version)
        {
            Expected = file.bytes,
            ModUid = uid,
            FileId = file.id,
            Manager = manager,
            CollectionFolder = collectionFolder,
        };
        items.Insert(0, job);
        if (items.Count > Kept)
        {
            int prior = items.FindLastIndex(t => !IsActive(t));
            if (prior >= 0)
                items.RemoveAt(prior);
        }
        return job;
    }

    /// <summary>Stops an active download; ended ones are left as they are.</summary>
    public void Cancel(string id) => items.FirstOrDefault(x => x.Id == id && IsActive(x))?.Cancel.Cancel();

    /// <summary>The rows of the "transfers" message. Collection downloads are shown by the collection instead.</summary>
    public object[] Rows() =>
        items
            .Where(x => x.CollectionFolder is null)
            .Select(x =>
                (object)
                    new
                    {
                        x.Id,
                        x.Name,
                        x.Version,
                        x.Status,
                        x.Message,
                        x.Expected,
                        x.Loaded,
                        x.QueuedAt,
                        x.CompletedAt,
                        x.Manager,
                        x.ModUid,
                        x.FileId,
                    }
            )
            .ToArray();
}
