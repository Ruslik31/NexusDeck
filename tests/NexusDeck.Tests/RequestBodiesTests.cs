using System.Text.Json;

/// <summary>
/// The bodies the UI actually sends (copied from the ui/*.js call sites) bind to the request records
/// in src/Bridge/Messages.cs. A body that doesn't bind makes the router reply "failed", which on paths
/// without a QA suite (tracked lists, website marks, pasted links) would only show up for users.
/// </summary>
public class RequestBodiesTests
{
    static T Bind<T>(string body)
    {
        var sent = new List<object>();
        var router = new BridgeRouter(sent.Add);
        T? seen = default;
        router.MapRequest<T>(
            "probe",
            null,
            TimeSpan.FromSeconds(5),
            (request, _) =>
            {
                seen = request;
                return Task.FromResult<object?>(null);
            },
            () => new { }
        );
        var trimmed = body.Trim();
        // Append the envelope fields inside the body's outer braces.
        using var message = JsonDocument.Parse(
            trimmed[..^1] + (trimmed == "{}" ? "" : ",") + "\"action\":\"probe\",\"requestId\":\"r1\"}"
        );
        UiThread.Run(() => router.DispatchAsync(message.RootElement.Clone()));
        var reply = JsonSerializer.SerializeToElement(Assert.Single(sent));
        Assert.Equal("ok", reply.GetProperty("status").GetString());
        return Assert.IsType<T>(seen);
    }

    [Fact]
    public void CatalogSearch()
    {
        // catalog.js loadCatalog: lastCatalogQuery, with authorQueryFields() for a published author.
        var r = Bind<CatalogSearchRequest>(
            """{"term":"sky","game":"skyrimspecialedition","category":"","tag":"","sort":"updated","page":"3","advanced":{"categories":["Armour"],"hideTranslations":true},"mode":"all","authorId":"42"}"""
        );
        Assert.Equal(("sky", "skyrimspecialedition", "updated", "all"), (r.Term, r.Game, r.Sort, r.Mode));
        Assert.Equal((3, 42), (r.Page, r.AuthorId));
        Assert.Equal(JsonValueKind.Object, r.Advanced.ValueKind);
        var credited = Bind<CatalogSearchRequest>(
            """{"term":"","game":"","category":"","tag":null,"sort":"new","page":"0","advanced":null,"mode":"author","credited":"Arthmoor"}"""
        );
        Assert.Equal(("Arthmoor", (int?)null), (credited.Credited, credited.AuthorId));
    }

    [Fact]
    public void CatalogSearchLink()
    {
        // catalog.js catalogLinkTarget: the three shapes it returns.
        Assert.Equal(
            ("mod", "https://www.nexusmods.com/skyrimspecialedition/mods/266?tab=files"),
            (
                Bind<CatalogSearchLinkRequest>(
                    """{"kind":"mod","url":"https://www.nexusmods.com/skyrimspecialedition/mods/266?tab=files"}"""
                )
                    is var m
                    ? (m.Kind, m.Url)
                    : default
            )
        );
        Assert.Equal(123, Bind<CatalogSearchLinkRequest>("""{"kind":"author","memberId":"123"}""").MemberId);
        Assert.Equal("fallout4", Bind<CatalogSearchLinkRequest>("""{"kind":"game","domain":"fallout4"}""").Domain);
    }

    [Fact]
    public void DependencyPlanAndFetch()
    {
        // mod-dependencies.js: fileId goes as String(fileId || 0); includeMain is a && chain.
        var plan = Bind<DependencyPlanRequest>("""{"plan":"deps-lq1-1","uid":"1001","fileId":"0"}""");
        Assert.Equal(("deps-lq1-1", "1001", (int?)0), (plan.Plan, plan.Uid, plan.FileId));
        var fetch = Bind<DependencyFetchRequest>("""{"plan":"deps-lq1-1","selected":["7","8"],"includeMain":true}""");
        Assert.Equal((JsonValueKind.Array, (bool?)true), (fetch.Selected.ValueKind, fetch.IncludeMain));
        Assert.Null(Bind<DependencyFetchRequest>("""{"plan":"p","selected":[],"includeMain":null}""").IncludeMain);
        Assert.Null(Bind<DependencyFetchRequest>("""{"plan":"p","selected":[]}""").IncludeMain);
    }

    [Fact]
    public void TrackedMods()
    {
        // deck.js: refresh is "1" or "".
        Assert.Equal("1", Bind<TrackedModsRequest>("""{"refresh":"1"}""").Refresh);
        Assert.Equal("", Bind<TrackedModsRequest>("""{"refresh":""}""").Refresh);
    }

    [Fact]
    public void SiteFileMarksAndDownloadLatest()
    {
        Assert.Equal("d1", Bind<SiteFileMarksRequest>("""{"uid":"d1"}""").Uid);
        // catalog.js sends mode "manager" or "", and the mod sheet sends no mode.
        Assert.Equal("manager", Bind<DownloadLatestRequest>("""{"uid":"1001","mode":"manager"}""").Mode);
        Assert.Equal("", Bind<DownloadLatestRequest>("""{"uid":"1001","mode":""}""").Mode);
        Assert.Null(Bind<DownloadLatestRequest>("""{"uid":"1001"}""").Mode);
    }

    [Fact]
    public void TranslationAndStorageWrites()
    {
        var t = Bind<TranslateBlocksRequest>("""{"language":"ru","blocks":["One","Two"]}""");
        Assert.Equal(("ru", 2), (t.Language, t.Blocks.GetArrayLength()));
        Assert.Equal(
            JsonValueKind.Array,
            Bind<ViewingHistoryWriteRequest>("""{"rows":[{"mod":{"uid":"1"},"viewed":"2026-01-01"}]}""").Rows.ValueKind
        );
        Assert.Equal(
            JsonValueKind.Object,
            Bind<WebSettingsRequest>("""{"entries":{"nexusDeck.layout":"grid"}}""").Entries.ValueKind
        );
    }

    [Fact]
    public void NumberInAStringFieldFailsTheRequest()
    {
        // Why types/bridge-messages.d.ts types these fields as string only.
        var sent = new List<object>();
        var router = new BridgeRouter(sent.Add);
        router.MapRequest<SiteFileMarksRequest>(
            "probe",
            null,
            TimeSpan.FromSeconds(5),
            (_, _) => Task.FromResult<object?>(null),
            () => new { }
        );
        using var message = JsonDocument.Parse("""{"uid":5,"action":"probe","requestId":"r1"}""");
        UiThread.Run(() => router.DispatchAsync(message.RootElement.Clone()));
        Assert.Equal(
            "failed",
            JsonSerializer.SerializeToElement(Assert.Single(sent)).GetProperty("status").GetString()
        );
    }
}
