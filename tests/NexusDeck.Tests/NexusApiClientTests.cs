using System.Net;
using System.Text;
using System.Text.Json;

public class NexusApiClientTests
{
    sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<HttpRequestMessage> Seen = [];
        public readonly List<string> Bodies = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Seen.Add(request);
            Bodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
            return answer(request);
        }
    }

    static HttpResponseMessage Json(string body, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    static (NexusApiClient client, FakeHandler handler) Client(
        Func<HttpRequestMessage, HttpResponseMessage> answer,
        string key = "account-key"
    )
    {
        var handler = new FakeHandler(answer);
        return (new NexusApiClient(handler, () => key, "1.2.3"), handler);
    }

    [Fact]
    public async Task GetSendsAppHeadersAndKey()
    {
        var (client, handler) = Client(_ => Json("""{"name":"me"}"""));
        var data = await client.RequestAsync("https://api.nexusmods.com/v1/users/validate.json", "secret");
        Assert.Equal("me", data.GetProperty("name").GetString());
        var request = Assert.Single(handler.Seen);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("secret", request.Headers.GetValues("apikey").Single());
        Assert.Equal("Nexus Deck", request.Headers.GetValues("Application-Name").Single());
        Assert.Equal("1.2.3", request.Headers.GetValues("Application-Version").Single());
        Assert.Contains("NexusDeck/1.2.3", request.Headers.UserAgent.ToString());
    }

    [Fact]
    public async Task EmptySecretSendsNoKeyAndQueryIsPosted()
    {
        var (client, handler) = Client(_ => Json("{}"));
        await client.RequestAsync(NexusApiClient.GraphQl, "", new { query = "q" });
        var request = Assert.Single(handler.Seen);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.False(request.Headers.Contains("apikey"));
        Assert.Equal("q", JsonDocument.Parse(handler.Bodies[0]).RootElement.GetProperty("query").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task DeniedAccessThrowsTheDeniedMessage(HttpStatusCode code)
    {
        var (client, _) = Client(_ => Json("{}", code));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => client.RequestAsync("https://x/", "k"));
        Assert.Equal("Nexus denied access. Check the API key or try again later.", error.Message);
    }

    [Fact]
    public async Task RateLimitThrowsQuotaException()
    {
        var (client, _) = Client(_ => Json("{}", (HttpStatusCode)429));
        await Assert.ThrowsAsync<NexusQuotaException>(() => client.RequestAsync("https://x/", "k"));
    }

    [Fact]
    public async Task OtherErrorsThrowHttpRequestException()
    {
        var (client, _) = Client(_ => Json("{}", HttpStatusCode.InternalServerError));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.RequestAsync("https://x/", "k"));
    }

    [Fact]
    public async Task CatalogQueryIsAnonymousAndReturnsTheField()
    {
        var (client, handler) = Client(_ => Json("""{"data":{"mod":{"name":"A"}}}"""));
        var mod = await client.CatalogQueryAsync("q", new { id = 1 }, "mod", default);
        Assert.Equal("A", mod.GetProperty("name").GetString());
        Assert.False(Assert.Single(handler.Seen).Headers.Contains("apikey"));
    }

    [Theory]
    [InlineData("""{"data":{"mod":null}}""")]
    [InlineData("""{"errors":[{"message":"x"}]}""")]
    [InlineData("""{"data":{"other":{}}}""")]
    public async Task CatalogQueryWithoutTheFieldThrows(string body)
    {
        var (client, _) = Client(_ => Json(body));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.CatalogQueryAsync("q", new { }, "mod", default)
        );
        Assert.Equal("Nexus Mods didn't return catalog data. Try again.", error.Message);
    }

    [Fact]
    public async Task PackedUidGivesGameIdWithoutARequest()
    {
        var (client, handler) = Client(_ => throw new InvalidOperationException("no request expected"));
        var uid = ((1704UL << 32) | 266UL).ToString();
        Assert.Equal("1704", await client.ResolveGameIdAsync(new Entry(uid, "m", "skyrimspecialedition", 266)));
        Assert.Empty(handler.Seen);
        Assert.Equal("1704", client.GameIds["skyrimspecialedition"]);
    }

    [Fact]
    public async Task GameIdIsLookedUpWithTheAccountKeyOnceAndCached()
    {
        var (client, handler) = Client(_ => Json("""{"data":{"game":{"id":"1151","domainName":"fallout4"}}}"""));
        var mod = new Entry("old-uid", "m", "fallout4", 5);
        Assert.Equal("1151", await client.ResolveGameIdAsync(mod));
        Assert.Equal("1151", await client.ResolveGameIdAsync(mod));
        var request = Assert.Single(handler.Seen);
        Assert.Equal("account-key", request.Headers.GetValues("apikey").Single());
    }

    [Fact]
    public async Task UnknownGameGivesEmptyIdAndIsNotCached()
    {
        var (client, handler) = Client(_ => Json("""{"data":{"game":null}}"""));
        var mod = new Entry("u", "m", "nogame", 5);
        Assert.Equal("", await client.ResolveGameIdAsync(mod));
        Assert.Equal("", await client.ResolveGameIdAsync(mod));
        Assert.Equal(2, handler.Seen.Count);
    }
}
