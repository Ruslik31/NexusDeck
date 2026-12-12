using System.Text.Json;

public sealed class LibraryStoreFilesTests : IDisposable
{
    readonly string root = Path.Combine(Path.GetTempPath(), "NexusDeck.Tests", Guid.NewGuid().ToString("N"));
    readonly DeckStorage storage;

    public LibraryStoreFilesTests() =>
        storage = new(Path.Combine(root, "local"), Path.Combine(root, "roaming"), Path.Combine(root, "app"));

    public void Dispose()
    {
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }

    static readonly Entry Full = new(
        "101",
        "Full",
        "skyrimspecialedition",
        101,
        "Author",
        "Summary",
        "https://staticdelivery.nexusmods.com/x.png",
        "1.2",
        "2025-03-07T01:00:00Z",
        "2025-03-10T01:00:00Z",
        true,
        42
    );

    static string Json<T>(T value) => JsonSerializer.Serialize(value);

    [Fact]
    public void EverythingSavedLoadsBackUnchanged()
    {
        var saved = new LibraryStore
        {
            Library = [Full, Full with { uid = "102", changed = null }],
            Stars = new() { ["101"] = true, ["5"] = false },
            Favorites = new() { ["5"] = Full with { uid = "5" } },
            Receipts = new()
            {
                ["101"] = new("2025-03-10T01:00:00Z", 7, true, "1.2", [new(7, "2025-03-10T01:00:00Z", true, "1.2")]),
            },
        };
        saved.SaveLibrary(storage);
        saved.SaveStars(storage);
        saved.SaveReceipts(storage);

        var loaded = new LibraryStore();
        loaded.Load(storage);
        Assert.Equal(Json(saved.Library), Json(loaded.Library));
        Assert.Equal(Json(saved.Stars), Json(loaded.Stars));
        Assert.Equal(Json(saved.Favorites), Json(loaded.Favorites));
        Assert.Equal(Json(saved.Receipts), Json(loaded.Receipts));
    }

    [Fact]
    public void MissingFilesLoadEmpty()
    {
        var store = new LibraryStore { Library = [Full] };
        store.Load(storage);
        Assert.Empty(store.Library);
        Assert.Empty(store.Stars);
        Assert.Empty(store.Favorites);
        Assert.Empty(store.Receipts);
    }

    [Fact]
    public void CorruptFilesLoadEmpty()
    {
        foreach (var file in LibraryStore.Files)
            DeckStorage.AtomicWrite(storage.Data(file), "{not json"u8.ToArray());
        var store = new LibraryStore();
        store.Load(storage);
        Assert.Empty(store.Library);
        Assert.Empty(store.Stars);
        Assert.Empty(store.Favorites);
        Assert.Empty(store.Receipts);
    }

    [Fact]
    public void DeleteFilesKeepsTheAccountFiles()
    {
        foreach (var file in LibraryStore.Files.Append("key.dat").Append("user.json"))
            DeckStorage.AtomicWrite(storage.Data(file), "{}"u8.ToArray());
        LibraryStore.DeleteFiles(storage);
        Assert.All(LibraryStore.Files, file => Assert.False(File.Exists(storage.Data(file))));
        Assert.True(File.Exists(storage.Data("key.dat")));
        Assert.True(File.Exists(storage.Data("user.json")));
    }

    [Fact]
    public void DeleteFilesToleratesMissingFiles()
    {
        // The data folder exists once storage has started; only the files are missing.
        Directory.CreateDirectory(Path.GetDirectoryName(storage.Data(LibraryStore.LibraryFile))!);
        LibraryStore.DeleteFiles(storage);
    }

    [Fact]
    public void StorageMigrationCopiesEveryLibraryFile() =>
        Assert.All(LibraryStore.Files, file => Assert.Contains(file, DeckStorage.DataFiles));
}
