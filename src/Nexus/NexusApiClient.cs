using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using static NexusJson;

/// <summary>
/// Calls to the Nexus Mods API: REST v1 and GraphQL v2. Used on the UI thread only (the game id cache is not
/// thread-safe). Which calls send the API key is up to the caller: catalog queries are anonymous.
/// </summary>
sealed class NexusApiClient
{
    public const string GraphQl = "https://api.nexusmods.com/v2/graphql";

    readonly HttpClient http;
    readonly Func<string> key;
    readonly string version;

    /// <param name="handler">Redirects must stay off: a redirect would carry the API key to another host.</param>
    /// <param name="key">The signed-in account's API key, read at call time; "" when signed out.</param>
    public NexusApiClient(HttpMessageHandler handler, Func<string> key, string appVersion)
    {
        http = new(handler) { Timeout = TimeSpan.FromSeconds(25) };
        this.key = key;
        version = appVersion;
    }

    /// <summary>A GraphQL search filter clause: <paramref name="name"/> equals <paramref name="value"/>.</summary>
    public static object EqualsFilter(string name, string value) =>
        new Dictionary<string, object> { { name, new[] { new { value, op = "EQUALS" } } } };

    /// <summary>Game ids by domain, from packed mod uids and from the API.</summary>
    public Dictionary<string, string> GameIds { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>GET <paramref name="url"/>, or POST <paramref name="query"/> as JSON. Sends "apikey" only when
    /// <paramref name="secret"/> is not empty.</summary>
    /// <exception cref="InvalidOperationException">401 or 403: access denied.</exception>
    /// <exception cref="NexusQuotaException">429: the rate limit was reached.</exception>
    public async Task<JsonElement> RequestAsync(
        string url,
        string secret,
        object? query = null,
        CancellationToken cancel = default
    )
    {
        using var req = new HttpRequestMessage(query == null ? HttpMethod.Get : HttpMethod.Post, url);
        req.Headers.Add("Application-Name", "Nexus Deck");
        req.Headers.Add("Application-Version", version);
        req.Headers.UserAgent.ParseAdd("NexusDeck/" + version);
        req.Headers.Accept.ParseAdd("application/json");
        if (secret.Length > 0)
            req.Headers.Add("apikey", secret);
        if (query != null)
            req.Content = JsonContent.Create(query);
        using var res = await http.SendAsync(req, cancel);
        if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new InvalidOperationException(Deck.L("Nexus denied access. Check the API key or try again later."));
        if ((int)res.StatusCode == 429)
            throw new NexusQuotaException(
                Deck.L("You've reached the Nexus Mods rate limit. Loaded mod cards were saved.")
            );
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    /// <summary>An anonymous GraphQL query; returns data.<paramref name="field"/>, which must be an object.</summary>
    public async Task<JsonElement> CatalogQueryAsync(
        string query,
        object variables,
        string field,
        CancellationToken cancel
    )
    {
        var res = await RequestAsync(GraphQl, "", new { query, variables }, cancel);
        var data = Child(Child(res, "data"), field);
        if (data.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException(Deck.L("Nexus Mods didn't return catalog data. Try again."));
        return data;
    }

    /// <summary>
    /// The numeric game id of a mod: from its packed uid (game id in the high 32 bits) without a request, else from
    /// the cache, else from the API with the account key. "" when Nexus doesn't know the game.
    /// </summary>
    public async Task<string> ResolveGameIdAsync(Entry mod, CancellationToken cancel = default)
    {
        if (
            ulong.TryParse(mod.uid, out ulong packed)
            && (packed & uint.MaxValue) == (uint)mod.modId
            && (packed >> 32) > 0
        )
        {
            var fromUid = (packed >> 32).ToString(System.Globalization.CultureInfo.InvariantCulture);
            GameIds[mod.game] = fromUid;
            return fromUid;
        }
        if (GameIds.TryGetValue(mod.game, out var cached))
            return cached;
        const string gameQuery = "query DeckGame($domain:String){game(domainName:$domain){id domainName}}";
        var response = await RequestAsync(
            GraphQl,
            key(),
            new { query = gameQuery, variables = new { domain = mod.game } },
            cancel
        );
        if (
            response.TryGetProperty("data", out var data)
            && data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("game", out var g)
        )
        {
            var id = S(g, "id");
            if (id != "")
            {
                GameIds[mod.game] = id;
                return id;
            }
        }
        return "";
    }
}
