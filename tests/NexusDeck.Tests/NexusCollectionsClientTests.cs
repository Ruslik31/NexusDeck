using System.Net;
using System.Text;
using System.Text.Json;

public class NexusCollectionsClientTests
{
    const string Detail = """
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
        """;

    static JsonElement J(string json) => JsonDocument.Parse(json).RootElement;

    static CollectionDetail Parse(string json, string slug = "fixture", int revision = 2, bool adult = false) =>
        NexusCollectionsClient.ParseCollectionDetail(J(json), "testgame", slug, revision, adult);

    [Fact]
    public void DetailKeepsPublishedRevisionsNewestFirst()
    {
        var info = Parse(Detail);
        Assert.Equal([3, 2], info.revisions.Select(x => x.revision));
        Assert.Equal(2, info.selected.revision);
        Assert.Equal(5000000000, info.selected.totalSize);
        Assert.Equal(87.5, info.card.rating);
        Assert.Equal(["2.2.0"], info.selected.gameVersions);
    }

    [Fact]
    public void DetailLinksOnlyPublishedModsOfTheSameGame()
    {
        var items = Parse(Detail).selected.items;
        Assert.Equal(2, items.Length);
        Assert.Equal("https://www.nexusmods.com/testgame/mods/30", items[0].url);
        Assert.False(items[0].optional);
        Assert.True(items[1].optional);
        Assert.Equal("", items[1].url);
        Assert.Equal("", items[1].uid);
    }

    [Fact]
    public void DetailKeepsOnlyOfficialImagesAndSafeResources()
    {
        var info = Parse(Detail);
        Assert.Equal(["https://media.nexusmods.com/demo.png"], info.media.Select(x => x.url));
        var resource = Assert.Single(info.selected.resources);
        Assert.Equal(
            ("External", true, "browse", "https://outside.invalid/"),
            (resource.name, resource.optional, resource.kind, resource.url)
        );
    }

    [Theory]
    [InlineData("fixture", 1)]
    [InlineData("different", 2)]
    public void DetailMustMatchTheRequestedRevision(string slug, int revision) =>
        Assert.Throws<InvalidOperationException>(() => Parse(Detail, slug, revision));

    [Fact]
    public void AdultRevisionNeedsOptIn()
    {
        var adult = Detail.Replace(
            "\"revisionNumber\":2,\"revisionStatus\":\"published\",\"collectionSchemaId\":1",
            "\"revisionNumber\":2,\"revisionStatus\":\"published\",\"adultContent\":true,\"collectionSchemaId\":1"
        );
        Assert.Throws<InvalidOperationException>(() => Parse(adult));
        Assert.Equal(2, Parse(adult, adult: true).selected.revision);
    }

    [Fact]
    public void ManagerHandoffIsStrict()
    {
        Assert.Equal("nxm://testgame/collections/fixture/revisions/2", Parse(Detail).selected.managerUrl);
        Assert.Equal("", NexusCollectionsClient.CollectionManagerUrl("testgame", "fixture", 2, 2, "published"));
        Assert.Equal("", NexusCollectionsClient.CollectionManagerUrl("testgame", "fixture", 2, 1, "draft"));
        Assert.Equal("", NexusCollectionsClient.CollectionManagerUrl("testgame", "fixture?bad", 2, 1, "published"));
        Assert.Equal("", NexusCollectionsClient.CollectionManagerUrl("testgame\n", "fixture", 2, 1, "published"));
        Assert.Equal("", NexusCollectionsClient.CollectionManagerUrl("testgame", "fixture", 0, 1, "published"));
    }

    [Theory]
    [InlineData("https://media.nexusmods.com/a.png", true)]
    [InlineData("https://staticdelivery.nexusmods.com/a.png", true)]
    [InlineData("https://media.nexusmods.com@evil.example/a", false)]
    [InlineData("http://media.nexusmods.com/a.png", false)]
    [InlineData("https://media.nexusmods.com:444/a.png", false)]
    [InlineData("https://evil.example/a.png", false)]
    public void OnlyNexusImageHosts(string url, bool kept) =>
        Assert.Equal(kept ? url : "", NexusCollectionsClient.SafeCollectionImage(url));

    sealed class Answer(string body) : HttpMessageHandler
    {
        public JsonElement Variables;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken c)
        {
            Variables = JsonDocument
                .Parse(await request.Content!.ReadAsStringAsync(c))
                .RootElement.GetProperty("variables")
                .Clone();
            return new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    static string Card(string slug, string game = "testgame", bool adult = false) =>
        $$"""{"slug":"{{slug}}","name":"N {{slug}}","game":{"domainName":"{{game}}"},"adultContent":{{(adult ? "true" : "false")}}}""";

    [Fact]
    public async Task SearchFiltersCardsAndSortsAndPages()
    {
        var api = new Answer(
            """{"data":{"collectionsV2":{"totalCount":"99","nodes":["""
                + string.Join(
                    ",",
                    Card("a"),
                    Card("a"),
                    Card("b", "other"),
                    Card("c", adult: true),
                    """{"slug":"BAD","name":"x","game":{"domainName":"testgame"}}"""
                )
                + "]}}}"
        );
        var client = new NexusCollectionsClient(new NexusApiClient(api, () => "", "t"));
        var page = await client.QueryCollectionsAsync("testgame", "  word  ", "", 999, "", default);
        Assert.Equal(["a"], page.rows.Select(x => x.slug));
        Assert.Equal(99, page.total);
        Assert.Equal(NexusCollectionsClient.CollectionsMaxPage, page.page);
        Assert.Equal(NexusCollectionsClient.CollectionsMaxPage * 24, api.Variables.GetProperty("offset").GetInt32());
        Assert.True(api.Variables.GetProperty("sort")[0].TryGetProperty("relevance", out _));
        var filters = api.Variables.GetProperty("filter").GetProperty("filter").GetRawText();
        Assert.Contains("\"word\"", filters);
        Assert.Contains("gameDomain", filters);
    }

    [Fact]
    public async Task AnyAdultSettingKeepsAdultCards()
    {
        var api = new Answer(
            """{"data":{"collectionsV2":{"totalCount":2,"nodes":[""" + Card("a") + "," + Card("c", adult: true) + "]}}}"
        );
        var client = new NexusCollectionsClient(new NexusApiClient(api, () => "", "t"));
        var page = await client.QueryCollectionsAsync("", "", "likes", 0, "", default, "any");
        Assert.Equal(2, page.rows.Length);
        Assert.True(api.Variables.GetProperty("sort")[0].TryGetProperty("endorsements", out _));
    }

    [Fact]
    public async Task InvalidSearchInputIsRejectedBeforeAnyRequest()
    {
        var api = new Answer("{}");
        var client = new NexusCollectionsClient(new NexusApiClient(api, () => "", "t"));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.QueryCollectionsAsync("Bad Game", "", "", 0, "", default)
        );
        await Assert.ThrowsAsync<ArgumentException>(() => client.QueryCollectionsAsync("", "", "", 0, "abc", default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.QueryCollectionAsync("testgame", "Bad Slug", 0, default)
        );
    }

    [Fact]
    public async Task DetailRequestAsksForTheLatestRevisionWithZero()
    {
        var api = new Answer("{\"data\":" + Detail + "}");
        var client = new NexusCollectionsClient(new NexusApiClient(api, () => "", "t"));
        var info = await client.QueryCollectionAsync("testgame", "fixture", 0, default);
        Assert.Equal(2, info.selected.revision);
        Assert.Equal(JsonValueKind.Null, api.Variables.GetProperty("revision").ValueKind);
        Assert.False(api.Variables.GetProperty("adult").GetBoolean());
    }
}
