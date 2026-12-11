using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

public class NexusPagesTests
{
    const uint GameId = 1704;
    const int ModId = 266;
    static readonly Entry Mod = new((((ulong)GameId << 32) | ModId).ToString(), "Mod", "skyrimspecialedition", ModId);

    sealed class FakeSource(Func<string, int, string, CancellationToken, Task<JsonElement>> read) : INexusPageSource
    {
        public readonly List<(string tab, int page, string term)> Calls = [];

        public Task<JsonElement> ReadAsync(
            Entry mod,
            string tab,
            int page,
            int item,
            CancellationToken cancel,
            string term = ""
        )
        {
            Calls.Add((tab, page, term));
            return read(tab, page, term, cancel);
        }
    }

    /// <summary>Answers GraphQL: stats for DeckCounters, dependents for DeckDependents (one row per alias).</summary>
    sealed class FakeApi(long dependents) : HttpMessageHandler
    {
        public int Queries;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken c)
        {
            Queries++;
            var query = JsonDocument
                .Parse(await request.Content!.ReadAsStringAsync(c))
                .RootElement.GetProperty("query")
                .GetString()!;
            string body;
            if (query.Contains("DeckCounters"))
                body = """{"data":{"mod":{"downloads":"1200","endorsements":7,"version":"1.0"}}}""";
            else
            {
                var aliases = Regex
                    .Matches(query, @"p(\d+):modsRequiringThisMod\(offset:(\d+)")
                    .Select(m =>
                        $$"""
                        "p{{m.Groups[1].Value}}":{"totalCount":{{dependents}},"nodes":[{"modId":"{{1000
                            + int.Parse(m.Groups[2].Value)}}","modName":"Patch {{m.Groups[2].Value}}","gameId":"{{GameId}}","notes":""}]}
                        """
                    );
                body = """{"data":{"mod":{"modRequirements":{""" + string.Join(",", aliases) + "}}}}";
            }
            return new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    static JsonElement J(object value) => JsonSerializer.SerializeToElement(value);

    static JsonElement Read(object reply) => JsonSerializer.SerializeToElement(reply);

    DateTime clock = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    NexusPages Pages(FakeSource source, FakeApi? api = null, TimeSpan? siteBudget = null) =>
        new(
            () => source,
            new NexusApiClient(api ?? new FakeApi(0), () => "", "test"),
            siteBudget ?? TimeSpan.FromSeconds(5),
            TimeSpan.FromMilliseconds(1),
            () => clock
        );

    [Fact]
    public async Task SectionIsCachedForSixMinutes()
    {
        var source = new FakeSource((_, _, _, _) => Task.FromResult(J(new { state = "ok", page = 1 })));
        var pages = Pages(source);
        await pages.LoadSectionAsync(Mod, "docs", 1, 0, false, default);
        clock = clock.AddMinutes(5);
        await pages.LoadSectionAsync(Mod, "docs", 1, 0, false, default);
        Assert.Single(source.Calls);
        clock = clock.AddMinutes(6).AddSeconds(1);
        await pages.LoadSectionAsync(Mod, "docs", 1, 0, false, default);
        Assert.Equal(2, source.Calls.Count);
    }

    [Fact]
    public async Task FreshSkipsTheCache()
    {
        var source = new FakeSource((_, _, _, _) => Task.FromResult(J(new { state = "empty" })));
        var pages = Pages(source);
        await pages.LoadSectionAsync(Mod, "docs", 1, 0, false, default);
        await pages.LoadSectionAsync(Mod, "docs", 1, 0, true, default);
        Assert.Equal(2, source.Calls.Count);
    }

    [Theory]
    [InlineData("""{"state":"ok","partial":true}""")]
    [InlineData("""{"state":"unavailable"}""")]
    [InlineData("""{"state":"blocked"}""")]
    public async Task PartialOrFailedSectionsAreNotCached(string result)
    {
        var source = new FakeSource((_, _, _, _) => Task.FromResult(JsonDocument.Parse(result).RootElement));
        var pages = Pages(source);
        await pages.LoadSectionAsync(Mod, "images", 1, 0, false, default);
        await pages.LoadSectionAsync(Mod, "images", 1, 0, false, default);
        Assert.Equal(2, source.Calls.Count);
    }

    [Fact]
    public async Task PagesAndItemsAreCachedSeparately()
    {
        var source = new FakeSource((_, page, _, _) => Task.FromResult(J(new { state = "ok", page })));
        var pages = Pages(source);
        await pages.LoadSectionAsync(Mod, "posts", 1, 0, false, default);
        await pages.LoadSectionAsync(Mod, "posts", 2, 0, false, default);
        await pages.LoadSectionAsync(Mod, "posts", 1, 5, false, default);
        Assert.Equal(3, source.Calls.Count);
    }

    [Fact]
    public async Task StatsComeFromTheApiNotTheSite()
    {
        var source = new FakeSource((_, _, _, _) => throw new InvalidOperationException("no site read expected"));
        var api = new FakeApi(0);
        var data = await Pages(source, api).LoadSectionAsync(Mod, "stats", 1, 0, false, default);
        Assert.Equal("ok", data.GetProperty("state").GetString());
        var rows = data.GetProperty("groups")[0].GetProperty("rows");
        Assert.Equal("1.0", rows[2].GetProperty("info").GetString());
        Assert.Equal(1, api.Queries);
        Assert.Empty(source.Calls);
    }

    [Fact]
    public async Task TranslationsAreCachedAndListed()
    {
        var source = new FakeSource(
            (_, _, _, _) =>
                Task.FromResult(
                    J(new { state = "ok", rows = new[] { new { game = "skyrimspecialedition", modId = 42 } } })
                )
        );
        var pages = Pages(source);
        Assert.False(pages.ListsTranslation(Mod.uid, "skyrimspecialedition", 42));
        var reply = Read(await pages.LoadTranslationsAsync(Mod, default));
        await pages.LoadTranslationsAsync(Mod, default);
        Assert.Equal("ok", reply.GetProperty("state").GetString());
        Assert.Single(source.Calls);
        Assert.Equal("mod-translations", source.Calls[0].tab);
        Assert.True(pages.ListsTranslation(Mod.uid, "skyrimspecialedition", 42));
        Assert.False(pages.ListsTranslation(Mod.uid, "skyrimspecialedition", 43));
        Assert.False(pages.ListsTranslation(Mod.uid, "fallout4", 42));
    }

    [Fact]
    public async Task TranslationsWithoutRowsReplyAnEmptyArray()
    {
        var source = new FakeSource((_, _, _, _) => Task.FromResult(J(new { state = "unavailable" })));
        var reply = Read(await Pages(source).LoadTranslationsAsync(Mod, default));
        Assert.Equal("unavailable", reply.GetProperty("state").GetString());
        Assert.Equal(0, reply.GetProperty("rows").GetArrayLength());
    }

    [Fact]
    public async Task DependentsFromTheSiteAreCachedThreeMinutes()
    {
        var source = new FakeSource(
            (_, _, _, _) =>
                Task.FromResult(
                    J(
                        new
                        {
                            state = "ok",
                            rows = new[] { new { title = "A" } },
                            total = 1,
                            pages = 1,
                        }
                    )
                )
        );
        var pages = Pages(source);
        var reply = Read(await pages.LoadDependentsAsync(Mod, 1, "", default));
        Assert.Equal("ok", reply.GetProperty("state").GetString());
        Assert.False(reply.TryGetProperty("apiFallback", out _));
        clock = clock.AddMinutes(2);
        await pages.LoadDependentsAsync(Mod, 1, "", default);
        Assert.Single(source.Calls);
        clock = clock.AddMinutes(2);
        await pages.LoadDependentsAsync(Mod, 1, "", default);
        Assert.Equal(2, source.Calls.Count);
    }

    [Fact]
    public async Task UnavailableSiteIsRetriedOnceThenTheApiAnswers()
    {
        var source = new FakeSource((_, _, _, _) => Task.FromResult(J(new { state = "unavailable" })));
        var api = new FakeApi(30);
        var reply = Read(await Pages(source, api).LoadDependentsAsync(Mod, 1, "", default));
        Assert.Equal(2, source.Calls.Count);
        Assert.True(reply.GetProperty("apiFallback").GetBoolean());
        Assert.Equal("ok", reply.GetProperty("state").GetString());
        Assert.Equal(30, reply.GetProperty("total").GetInt64());
        Assert.Equal(2, reply.GetProperty("pages").GetInt32());
        var row = reply.GetProperty("rows")[0];
        Assert.Equal("https://www.nexusmods.com/skyrimspecialedition/mods/1000", row.GetProperty("url").GetString());
    }

    [Fact]
    public async Task BlockedSiteIsNotRetried()
    {
        var source = new FakeSource((_, _, _, _) => Task.FromResult(J(new { state = "blocked" })));
        await Pages(source, new FakeApi(1)).LoadDependentsAsync(Mod, 1, "", default);
        Assert.Single(source.Calls);
    }

    [Fact]
    public async Task SlowSiteFallsBackToTheApiAtItsBudget()
    {
        var source = new FakeSource(
            async (_, _, _, cancel) =>
            {
                await Task.Delay(Timeout.Infinite, cancel);
                return default;
            }
        );
        var reply = Read(
            await Pages(source, new FakeApi(3), TimeSpan.FromMilliseconds(50)).LoadDependentsAsync(Mod, 1, "", default)
        );
        Assert.True(reply.GetProperty("apiFallback").GetBoolean());
    }

    [Fact]
    public async Task CancellingTheRequestDoesNotFallBack()
    {
        using var cancel = new CancellationTokenSource();
        var api = new FakeApi(3);
        var source = new FakeSource(
            async (_, _, _, token) =>
            {
                cancel.Cancel();
                await Task.Delay(Timeout.Infinite, token);
                return default;
            }
        );
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Pages(source, api).LoadDependentsAsync(Mod, 1, "", cancel.Token)
        );
        Assert.Equal(0, api.Queries);
    }

    [Fact]
    public async Task ApiSearchFiltersByTitleAndIsPartialPastTheLimit()
    {
        var source = new FakeSource((_, _, _, _) => Task.FromResult(J(new { state = "unavailable" })));
        var api = new FakeApi(9000);
        var pages = Pages(source, api);
        var reply = Read(await pages.LoadDependentsAsync(Mod, 1, "patch 80", default));
        Assert.True(reply.GetProperty("partial").GetBoolean());
        // One row per batch of 80 below the 8000 limit: offsets 0, 80, ..., 7920; "Patch 80" also matches 800..., 8xxx.
        var titles = reply
            .GetProperty("rows")
            .EnumerateArray()
            .Select(r => r.GetProperty("title").GetString())
            .ToList();
        Assert.All(titles, t => Assert.Contains("Patch 80", t));
        Assert.Contains("Patch 80", titles);
        var queries = api.Queries;
        await pages.LoadDependentsAsync(Mod, 1, "patch 1", default);
        Assert.Equal(queries, api.Queries);
    }
}
