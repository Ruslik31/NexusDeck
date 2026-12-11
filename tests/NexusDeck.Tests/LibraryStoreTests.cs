public class LibraryStoreTests
{
    static readonly Entry Known = new(
        "101",
        "Original",
        "skyrimspecialedition",
        101,
        downloaded: "2025-03-10T01:00:00Z",
        changed: true
    );

    [Fact]
    public void MergeAppendsNewModsWithoutTouchingKnownOnes()
    {
        var store = new LibraryStore { Library = [Known] };
        var next = new Entry("102", "Imported", "skyrimspecialedition", 102);
        Assert.Equal(
            (1, 1),
            store.MergeHistory([next, next, Known with { name = "Overwrite" }, next with { uid = "bad" }])
        );
        Assert.Equal(2, store.Library.Count);
        Assert.Equal(Known, store.Library[0]);
        Assert.Equal("Imported", store.Library[1].name);
        Assert.Null(store.Library[1].changed);
    }

    [Fact]
    public void MergeMovesDownloadDateForwardOnly()
    {
        var store = new LibraryStore { Library = [Known with { changed = false }] };
        Assert.Equal((0, 0), store.MergeHistory([Known with { downloaded = "2025-01-01T00:00:00Z" }]));
        Assert.Equal((0, 1), store.MergeHistory([Known with { downloaded = "2025-05-01T00:00:00Z" }]));
        Assert.Equal("2025-05-01T00:00:00Z", store.Library[0].downloaded);
        // A newer download of a mod that was up to date: the status is unknown until the next check.
        Assert.Null(store.Library[0].changed);
    }

    [Fact]
    public void MergeKeepsAKnownUpdateAfterANewerDownload()
    {
        var store = new LibraryStore { Library = [Known] };
        store.MergeHistory([Known with { downloaded = "2025-05-01T00:00:00Z" }]);
        Assert.True(store.Library[0].changed);
    }

    [Fact]
    public void MergeNamesUnnamedModsAndDropsBadDates()
    {
        var store = new LibraryStore();
        store.MergeHistory([new Entry("5", " ", "fallout4", -3, downloaded: "not a date", updated: "2025-01-01")]);
        var added = Assert.Single(store.Library);
        Assert.Equal("Mod 5", added.name);
        Assert.Equal(0, added.modId);
        Assert.Null(added.downloaded);
        Assert.Equal("2025-01-01", added.updated);
    }

    [Fact]
    public void MergeSkipsRowsWithoutAValidGame()
    {
        var store = new LibraryStore();
        Assert.Equal((0, 0), store.MergeHistory([new Entry("5", "x", "Bad Game"), new Entry("6", "x", null!)]));
    }

    [Fact]
    public void CleanImportKeepsValidRowsOnce()
    {
        var rows = new List<Entry>
        {
            new("1", "a", "fallout4"),
            new("1", "dup", "fallout4"),
            new("x1", "bad uid", "fallout4"),
            new("2", "bad game", "Fallout 4"),
            null!,
        };
        var clean = LibraryStore.CleanHistoryImport(rows);
        Assert.Equal(["a"], clean.Select(x => x.name));
    }

    [Fact]
    public void CleanImportRejectsHugeFiles()
    {
        var rows = Enumerable.Repeat(new Entry("1", "a", "fallout4"), 10_001).ToList();
        Assert.Throws<InvalidOperationException>(() => LibraryStore.CleanHistoryImport(rows));
    }

    [Fact]
    public void StarringACatalogModKeepsItsCardUntilUnstarred()
    {
        var store = new LibraryStore();
        var card = new Entry("7", "Catalog mod", "fallout4", 7);
        store.ToggleStar("7", card);
        Assert.True(store.Stars["7"]);
        Assert.Equal(card, store.Favorites["7"]);
        Assert.Equal([card], store.Pinned());
        store.ToggleStar("7", card);
        Assert.False(store.Stars["7"]);
        Assert.Empty(store.Favorites);
        Assert.Empty(store.Pinned());
    }

    [Fact]
    public void StarringALibraryModKeepsNoCatalogCopy()
    {
        var store = new LibraryStore { Library = [Known] };
        store.ToggleStar(Known.uid, Known);
        Assert.True(store.Stars[Known.uid]);
        Assert.Empty(store.Favorites);
        Assert.Empty(store.Pinned());
    }

    [Fact]
    public void PinnedSkipsFavoritesThatJoinedTheLibrary()
    {
        var store = new LibraryStore();
        store.ToggleStar(Known.uid, Known);
        store.Library.Add(Known);
        Assert.Empty(store.Pinned());
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("1234567890123456789012", true)]
    [InlineData("12345678901234567890123", false)]
    [InlineData("", false)]
    [InlineData("12a", false)]
    [InlineData("١٢", false)]
    public void CatalogIds(string id, bool valid) => Assert.Equal(valid, LibraryStore.IsCatalogId(id));
}
