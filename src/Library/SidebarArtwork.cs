using System.Globalization;
using System.Text.Json;

sealed partial class Deck
{
    sealed record GameArt(
        string game,
        string name,
        string primary,
        string fallback,
        string[] alternates,
        string canonical
    );

    readonly Dictionary<string, GameArt> artworkCache = new(StringComparer.Ordinal);

    async Task SidebarArtwork(string value)
    {
        if (value.Length > 1800)
            return;
        var domains = value.Split(',').Where(ValidGame).Distinct(StringComparer.Ordinal).Take(20).ToArray();
        if (domains.Length == 0)
            return;
        var missing = domains.Where(x => !artworkCache.ContainsKey(x)).ToArray();
        if (missing.Length > 0)
            try
            {
                var (games, definitions) = await FetchGameArtwork(missing);
                var normalized = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var domain in missing)
                {
                    if (games.TryGetValue(domain, out var game))
                    {
                        CacheGameArt(domain, game, definitions);
                        continue;
                    }
                    // Older imports may retain separators; the API only accepts canonical slugs.
                    var compact = domain.Replace("-", "").Replace("_", "");
                    if (compact != domain && ValidGame(compact))
                        normalized[domain] = compact;
                }
                if (normalized.Count > 0)
                {
                    var (aliases, aliasDefinitions) = await FetchGameArtwork(
                        normalized.Values.Distinct(StringComparer.Ordinal).ToArray()
                    );
                    foreach (var (requested, canonical) in normalized)
                        if (aliases.TryGetValue(canonical, out var game))
                            CacheGameArt(requested, game, aliasDefinitions);
                }
            }
            catch
            { /* Leave the initials alone and keep any metadata that succeeded. */
            }
        var rows = domains.Where(artworkCache.ContainsKey).Select(g => artworkCache[g]).ToArray();
        Send(new { type = "sidebarArtwork", rows });
    }

    async Task<(Dictionary<string, JsonElement>, JsonElement)> FetchGameArtwork(string[] domains)
    {
        var vars = domains
            .Select((value, i) => (value, key: "d" + i))
            .ToDictionary(x => x.key, x => x.value, StringComparer.Ordinal);
        var args = string.Join(",", vars.Keys.Select(k => "$" + k + ":String"));
        var fields = string.Join(
            " ",
            vars.Keys.Select(k => k + ":game(domainName:$" + k + "){id domainName name artworkSchema}")
        );
        var query =
            "query DeckSidebar(" + args + "){gameArtwork{schemaV1{tile} schemaV2{thumbnail tile}} " + fields + "}";
        var reply = await Request(CatalogApi, "", new { query, variables = vars });
        var data = Child(reply, "data");
        var games = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var (alias, domain) in vars)
        {
            var node = Child(data, alias);
            if (node.ValueKind == JsonValueKind.Object)
                games[domain] = node;
        }
        return (games, Child(data, "gameArtwork"));
    }

    void CacheGameArt(string requested, JsonElement game, JsonElement artwork)
    {
        var canonical = S(game, "domainName");
        if (!ValidGame(canonical) || !int.TryParse(S(game, "id"), out var id) || id <= 0)
            return;
        var name = S(game, "name");
        if (string.IsNullOrWhiteSpace(name))
            return;
        var legacy = S(Child(artwork, "schemaV1"), "tile");
        var compact = S(Child(artwork, "schemaV2"), "thumbnail");
        var wide = S(Child(artwork, "schemaV2"), "tile");
        var templates =
            S(game, "artworkSchema") == "V2" ? new[] { compact, wide, legacy } : new[] { legacy, compact, wide };
        var urls = templates
            .Select(v => v.Replace("{gameId}", id.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
            .Where(v =>
                Uri.TryCreate(v, UriKind.Absolute, out var uri)
                && uri.Scheme == "https"
                && uri.Host == "images.nexusmods.com"
                && uri.IsDefaultPort
                && uri.UserInfo.Length == 0
                && uri.AbsolutePath.StartsWith("/images/games/", StringComparison.OrdinalIgnoreCase)
            )
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        artworkCache[requested] = new(
            requested,
            name,
            urls.FirstOrDefault() ?? "",
            urls.Skip(1).FirstOrDefault() ?? "",
            urls,
            canonical
        );
    }
}
