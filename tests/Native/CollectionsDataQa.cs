using System.Text.Json;

sealed partial class Deck
{
    static Dictionary<string, bool> VerifyCollectionFixtures()
    {
        using var fixture = JsonDocument.Parse(
            """
            {
              "collection":{
                "slug":"fixture","game":{"domainName":"testgame","name":"Test Game"},"name":"Fixture",
                "description":"**Notes**","tileImage":{"url":"https://media.nexusmods.com/sample.webp"},"overallRating":"87.5",
                "latestPublishedRevision":{"revisionNumber":3,"modCount":2},"collectionSchemaId":1,
                "publicRevisions":[{"revisionNumber":2,"revisionStatus":"published"},{"revisionNumber":4,"revisionStatus":"draft"},{"revisionNumber":3,"revisionStatus":"published"}],
                "media":[{"url":"https://media.nexusmods.com/demo.png"},{"url":"https://media.nexusmods.com.example.com/no.png"},{"url":"https://other.invalid/demo.png"}]
              },
              "collectionRevision":{
                "collection":{"slug":"fixture","game":{"domainName":"testgame"}},
                "revisionNumber":2,"revisionStatus":"published","collectionSchemaId":1,"totalSize":"5000000000",
                "gameVersions":[{"reference":"2.2.0"}],
                "externalResources":[{"name":"External","optional":true,"resourceType":"browse","resourceUrl":"https://outside.invalid/"}],
                "modFiles":[
                  {"fileId":50,"optional":false,"version":"2.1","file":{"modId":30,"modUid":"4294967326","name":"Main","game":{"domainName":"testgame"},"mod":{"name":"Sample Mod","status":"published"}}},
                  {"fileId":51,"optional":true,"version":"2.2","file":null}
                ]
              }
            }
            """
        );
        static bool Rejected(Action read)
        {
            try
            {
                read();
                return false;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
        }
        var info = ParseCollectionDetail(fixture.RootElement, "testgame", "fixture", 2, false);
        string adultFixture = fixture
            .RootElement.GetRawText()
            .Replace(
                "\"revisionNumber\":2,\"revisionStatus\":\"published\",\"collectionSchemaId\":1",
                "\"revisionNumber\":2,\"revisionStatus\":\"published\",\"adultContent\":true,\"collectionSchemaId\":1",
                StringComparison.Ordinal
            );
        using var adult = JsonDocument.Parse(adultFixture);
        var checks = new Dictionary<string, bool>
        {
            ["publishedRevisions"] =
                info.revisions.Select(x => x.revision).SequenceEqual(new[] { 3, 2 }) && info.selected.revision == 2,
            ["validModAndMissingFile"] =
                info.selected.items.Length == 2
                && info.selected.items[0].url == "https://www.nexusmods.com/testgame/mods/30"
                && !info.selected.items[0].optional
                && info.selected.items[1].optional
                && info.selected.items[1].url == "",
            ["optionalExternalResource"] =
                info.selected.resources.Single() is { optional: true, kind: "browse", name: "External" },
            ["bytesAndRating"] = info.selected.totalSize == 5000000000 && info.card.rating == 87.5,
            ["onlyOfficialImages"] =
                info.media.Length == 1
                && info.media[0].url == "https://media.nexusmods.com/demo.png"
                && SafeCollectionImage("https://media.nexusmods.com@evil.example/a") == "",
            ["revisionMustMatch"] =
                Rejected(() => ParseCollectionDetail(fixture.RootElement, "testgame", "fixture", 1, false))
                && Rejected(() => ParseCollectionDetail(fixture.RootElement, "testgame", "different", 2, false)),
            ["adultOptIn"] =
                Rejected(() => ParseCollectionDetail(adult.RootElement, "testgame", "fixture", 2, false))
                && ParseCollectionDetail(adult.RootElement, "testgame", "fixture", 2, true).selected.revision == 2,
            ["strictManagerHandoff"] =
                info.selected.managerUrl == "nxm://testgame/collections/fixture/revisions/2"
                && CollectionManagerUrl("testgame", "fixture", 2, 2, "published") == ""
                && CollectionManagerUrl("testgame", "fixture", 2, 1, "draft") == ""
                && CollectionManagerUrl("testgame", "fixture?bad", 2, 1, "published") == ""
                && CollectionManagerUrl("testgame\n", "fixture", 2, 1, "published") == "",
        };
        return checks;
    }

    async Task<Dictionary<string, bool>> VerifyCollectionData()
    {
        var report = VerifyCollectionFixtures();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        var ct = timeout.Token;
        const string game = "skyrimspecialedition",
            slug = "qdurkx",
            mod = "7318624333943";
        var first = await QueryCollections(game, "", "likes", 0, "", ct);
        var second = await QueryCollections(game, "", "likes", 1, "", ct);
        var matched = await QueryCollections(game, "Sovngarde", "likes", 0, "", ct);
        var related = await QueryCollections(game, "", "likes", 0, mod, ct);
        var detail = await QueryCollection(game, slug, 119, ct);
        report["gamePaging"] =
            first.rows.Length > 0
            && second.rows.Length > 0
            && first.total > first.pageSize
            && first.rows.All(x => x.game == game && !x.adult)
            && first.rows.All(x => second.rows.All(y => y.slug != x.slug));
        report["collectionSearch"] = matched.total > 0 && matched.rows.Any(x => x.slug == slug);
        report["modMembership"] = related.total > 0 && related.rows.Any(x => x.slug == slug);
        report["liveSpecificRevision"] =
            detail.selected.revision == 119
            && detail.revisions.Any(x => x.revision == 119)
            && detail.selected.items.Length > 0
            && detail.selected.items.Any(x => x.optional)
            && detail.selected.items.Any(x => !x.optional)
            && detail.selected.managerUrl == "nxm://skyrimspecialedition/collections/qdurkx/revisions/119";
        return report;
    }
}
