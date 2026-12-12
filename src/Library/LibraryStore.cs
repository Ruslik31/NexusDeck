using System.Text.RegularExpressions;
using static NexusJson;

/// <summary>
/// The user's mods: the library (mods.json), favorites (stars.json, with catalog-favorites.json for starred mods
/// outside the library) and the catalog download receipts (catalog-downloads.json). This class holds the data, the
/// rules for changing it and the reading and writing of those four files through DeckStorage. When to save, and
/// what to do when a save fails, stays with the caller. Used on the UI thread only.
/// </summary>
sealed class LibraryStore
{
    public const string LibraryFile = "mods.json",
        StarsFile = "stars.json",
        FavoritesFile = "catalog-favorites.json",
        ReceiptFile = "catalog-downloads.json";

    /// <summary>The files this store owns, so signing out can remove them.</summary>
    public static readonly string[] Files = [LibraryFile, StarsFile, FavoritesFile, ReceiptFile];

    public List<Entry> Library { get; set; } = [];
    public Dictionary<string, bool> Stars { get; set; } = new();

    /// <summary>Starred mods that are not in the library, so they can still be shown.</summary>
    public Dictionary<string, Entry> Favorites { get; set; } = new();
    public Dictionary<string, LocalModReceipt> Receipts { get; set; } = new();

    /// <summary>Reads the four files; a missing or unreadable file leaves that part empty.</summary>
    public void Load(DeckStorage storage)
    {
        Library = storage.Read(LibraryFile, new List<Entry>());
        Stars = storage.Read(StarsFile, new Dictionary<string, bool>());
        Favorites = storage.Read(FavoritesFile, new Dictionary<string, Entry>());
        Receipts = storage.Read(ReceiptFile, new Dictionary<string, LocalModReceipt>());
    }

    /// <exception cref="IOException">The file couldn't be written.</exception>
    public void SaveLibrary(DeckStorage storage) => storage.Save(LibraryFile, Library);

    /// <summary>Stars and the starred mods outside the library, which change together.</summary>
    public void SaveStars(DeckStorage storage)
    {
        storage.Save(StarsFile, Stars);
        storage.Save(FavoritesFile, Favorites);
    }

    public void SaveReceipts(DeckStorage storage) => storage.Save(ReceiptFile, Receipts);

    public static void DeleteFiles(DeckStorage storage)
    {
        foreach (var file in Files)
            File.Delete(storage.Data(file));
    }

    /// <summary>A Nexus mod uid: 1 to 22 ASCII digits.</summary>
    public static bool IsCatalogId(string id) => id.Length is > 0 and <= 22 && id.All(char.IsAsciiDigit);

    /// <summary>Starred catalog mods that aren't in the library.</summary>
    public IEnumerable<Entry> Pinned() =>
        Favorites.Values.Where(x => Stars.GetValueOrDefault(x.uid) && !Library.Any(m => m.uid == x.uid));

    /// <summary>
    /// Flips the star of <paramref name="uid"/>. A newly starred mod outside the library is kept in Favorites as
    /// <paramref name="card"/> (when known); an unstarred one is dropped from Favorites.
    /// </summary>
    public void ToggleStar(string uid, Entry? card)
    {
        Stars[uid] = !Stars.GetValueOrDefault(uid);
        if (Stars[uid] && !Library.Any(x => x.uid == uid) && card is not null)
            Favorites[uid] = card;
        else if (!Stars[uid])
            Favorites.Remove(uid);
    }

    /// <summary>Rows of an imported history file with a valid uid and game, each uid once.</summary>
    /// <exception cref="InvalidOperationException">More than 10,000 rows.</exception>
    public static Entry[] CleanHistoryImport(List<Entry> rows)
    {
        if (rows.Count > 10_000)
            throw new InvalidOperationException(Deck.L("This file is too large to import into Nexus Deck history."));
        return rows.Where(m =>
                m != null && m.uid != null && Regex.IsMatch(m.uid, @"^\d{1,22}$") && m.game != null && ValidGame(m.game)
            )
            .DistinctBy(m => m.uid)
            .ToArray();
    }

    /// <summary>
    /// The download date and update status to keep when the API reports <paramref name="downloaded"/> and
    /// <paramref name="published"/> for a library mod. A newer (or first) download date wins with the API status;
    /// otherwise the saved date stays, and the status is kept only while the mod's publication is unchanged
    /// (a known update stays an update).
    /// </summary>
    public static (string? date, bool? changed) ChooseRefreshBaseline(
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

    /// <summary>
    /// Adds history rows for new mods and moves known mods' download date forward. Never overwrites names or
    /// statuses of known mods. Returns how many mods were added and how many changed (added ones included).
    /// </summary>
    public (int added, int changed) MergeHistory(IEnumerable<Entry> rows)
    {
        var positions = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < Library.Count; i++)
            positions.TryAdd(Library[i].uid, i);
        int added = 0,
            changed = 0;
        foreach (var row in rows.Where(row => row is not null))
        {
            if (!IsCatalogId(row.uid ?? "") || row.game is null || !ValidGame(row.game))
                continue;
            var hasDownload = DateTimeOffset.TryParse(row.downloaded, out var downloaded);
            if (positions.TryGetValue(row.uid!, out var position))
            {
                var before = Library[position];
                if (hasDownload && (!DateTimeOffset.TryParse(before.downloaded, out var saved) || downloaded > saved))
                {
                    bool? stale = before.changed == true ? true : null; // Import knows the mod and date, not which archive was downloaded.
                    Library[position] = before with { downloaded = row.downloaded, changed = stale };
                    changed++;
                }
                continue;
            }
            var name = string.IsNullOrWhiteSpace(row.name)
                ? Deck.L("Mod {0}", row.uid)
                : row.name[..Math.Min(row.name.Length, 180)];
            var hasUpdate = DateTimeOffset.TryParse(row.updated, out _);
            positions[row.uid!] = Library.Count;
            Library.Add(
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
}
