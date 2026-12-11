using System.Text.Json;
using System.Text.RegularExpressions;

sealed record CatalogCard(
    Entry mod,
    string gameName,
    string category,
    long downloads,
    string gameId,
    ModDownloadMark? mark = null,
    string[]? tags = null,
    string picture = "",
    ModAuthor? uploader = null,
    long fileSizeKb = 0
);

sealed partial class Deck
{
    const string CatalogApi = "https://api.nexusmods.com/v2/graphql";
    const int CatalogPageSize = 24;

    // A newer catalog page, game list, category list or mod detail replaces the one in flight.
    const string CatalogSearchSlot = "catalog-search",
        CatalogGamesSlot = "catalog-games",
        CatalogCategoriesSlot = "catalog-categories",
        CatalogDetailsSlot = "catalog-details";
    readonly Dictionary<string, CatalogCard> catalogCards = new();
    Dictionary<string, Entry> catalogFavorites = new();
    BridgeRouter? bridgeRouter;

    Entry? FindMod(string uid) =>
        library.FirstOrDefault(x => x.uid == uid)
        ?? catalogCards.GetValueOrDefault(uid)?.mod
        ?? catalogFavorites.GetValueOrDefault(uid)
        ?? trackedModCache.GetValueOrDefault(uid)
        ?? recentViewingCards.GetValueOrDefault(uid)
        ?? Demo().FirstOrDefault(x => x.uid == uid);

    IEnumerable<Entry> PinnedCatalog() =>
        catalogFavorites.Values.Where(x => stars.GetValueOrDefault(x.uid) && !library.Any(m => m.uid == x.uid));

    void ToggleStar(string uid, bool qa)
    {
        if (uid.Length is <= 0 or >= 100)
            return;
        stars[uid] = !stars.GetValueOrDefault(uid);
        if (
            stars[uid]
            && !library.Any(x => x.uid == uid)
            && (catalogCards.GetValueOrDefault(uid)?.mod ?? trackedModCache.GetValueOrDefault(uid)) is Entry mod
        )
            catalogFavorites[uid] = mod;
        else if (!stars[uid])
            catalogFavorites.Remove(uid);
        if (!qa)
        {
            Save("stars.json", stars);
            Save("catalog-favorites.json", catalogFavorites);
        }
        State();
    }

    void ClearCatalog()
    {
        bridgeRouter?.CancelSlots(CatalogSearchSlot, CatalogGamesSlot, CatalogDetailsSlot);
        catalogCards.Clear();
        catalogFavorites.Clear();
        catalogReceipts.Clear();
        viewerMarks.Clear();
        ResetTrackedMods();
        Send(new { type = "catalogReset" });
    }

    static JsonElement Child(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var found) ? found : default;

    static IEnumerable<JsonElement> ArrayOf(JsonElement node) =>
        node.ValueKind == JsonValueKind.Array ? node.EnumerateArray().ToArray() : [];

    static long CatNumber(JsonElement item, string name) =>
        long.TryParse(S(item, name), out var n) ? Math.Max(0, n) : 0;

    static string CatInput(JsonElement item, string name, int max)
    {
        var s = S(item, name).Trim();
        return s.Length > max ? s[..max] : s;
    }

    async Task<JsonElement> CatalogQuery(string query, object variables, string field, CancellationToken cancel)
    {
        var res = await Request(CatalogApi, "", new { query, variables }, cancel);
        var data = Child(Child(res, "data"), field);
        if (data.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException(L("Nexus Mods didn't return catalog data. Try again."));
        return data;
    }

    static string[] CatalogTags(JsonElement item) =>
        ArrayOf(Child(item, "tags"))
            .Where(x => Child(x, "retired").ValueKind != JsonValueKind.True)
            .Select(x => CatInput(x, "name", 120))
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    static object EqualsFilter(string name, string value) =>
        new Dictionary<string, object> { { name, new[] { new { value, op = "EQUALS" } } } };

    // Request "catalogSearch": one page of catalog cards. Download marks follow as "catalogMarks" pushes.
    async Task<object?> CatalogSearch(JsonElement p, BridgeRequest call)
    {
        string game = CatInput(p, "game", 81),
            term = CatInput(p, "term", 100),
            category = CatInput(p, "category", 120),
            tag = CatInput(p, "tag", 120);
        int page = int.TryParse(S(p, "page"), out var n) ? Math.Clamp(n, 0, 415) : 0;
        var filter = new List<object>();
        if (ValidGame(game))
            filter.Add(EqualsFilter("gameDomainName", game));
        ApplyAdvancedCatalogFilters(filter, p, category, tag);
        var author = CatInput(p, "credited", 100);
        if (author.Length > 0)
            filter.Add(EqualsFilter("author", author));
        else if (int.TryParse(S(p, "authorId"), out var authorId) && authorId > 0)
            filter.Add(
                EqualsFilter("uploaderId", authorId.ToString(System.Globalization.CultureInfo.InvariantCulture))
            );
        string mode = CatInput(p, "mode", 12);
        if (term.Length > 0)
        {
            var names = new { nameStemmed = new[] { new { value = term, op = "MATCHES" } } };
            var creators = new { author = new[] { new { value = term, op = "MATCHES" } } };
            if (mode == "title")
                filter.Add(names);
            else if (mode == "author")
                filter.Add(creators);
            else
                filter.Add(new { filter = new object[] { names, creators }, op = "OR" });
        }
        string sort = CatInput(p, "sort", 20) switch
        {
            "new" => "createdAt",
            "downloads" => "downloads",
            "unique" => "uniqueDownloads",
            "likes" => "endorsements",
            "name" => "name",
            "size" => "size",
            "comments" => "lastComment",
            "relevance" when term.Length > 0 => "relevance",
            _ => "updatedAt",
        };
        var advanced = Child(p, "advanced");
        string direction = CatInput(advanced, "sortDirection", 4) switch
        {
            "ASC" => "ASC",
            "DESC" => "DESC",
            _ => sort == "name" ? "ASC" : "DESC",
        };
        if (int.TryParse(S(advanced, "timeDays"), out var days) && days is 1 or 7 or 14 or 28 or 365)
            filter.Add(
                CatalogClause(
                    sort == "updatedAt" ? "updatedAt" : "createdAt",
                    DateTimeOffset
                        .UtcNow.AddDays(-days)
                        .ToUnixTimeSeconds()
                        .ToString(System.Globalization.CultureInfo.InvariantCulture),
                    "GTE"
                )
            );
        const string query =
            "query DeckCatalog($filter:ModsFilter,$sort:[ModsSort!],$offset:Int,$count:Int){mods(filter:$filter,sort:$sort,offset:$offset,count:$count){totalCount nodes{uid modId name author summary thumbnailUrl pictureUrl updatedAt version endorsements downloads fileSize category uploader{memberId name avatar modCount} tags{name retired} game{id domainName name}}}}";
        var result = await CatalogQuery(
            query,
            new
            {
                filter = new { filter, op = "AND" },
                sort = new[] { new Dictionary<string, object> { { sort, new { direction } } } },
                offset = page * CatalogPageSize,
                count = CatalogPageSize,
            },
            "mods",
            call.Cancel
        );
        var rows = new List<CatalogCard>();
        foreach (var row in ArrayOf(Child(result, "nodes")))
        {
            var g = Child(row, "game");
            var domain = S(g, "domainName");
            var uid = S(row, "uid");
            if (
                !ValidGame(domain)
                || !Regex.IsMatch(uid, @"^\d{1,22}$")
                || !int.TryParse(S(row, "modId"), out var mid)
                || mid <= 0
            )
                continue;
            var picture = S(row, "pictureUrl");
            var cover = S(row, "thumbnailUrl");
            if (cover == "")
                cover = picture;
            var own = library.FirstOrDefault(x => x.uid == uid);
            var mod = new Entry(
                uid,
                S(row, "name"),
                domain,
                mid,
                S(row, "author"),
                S(row, "summary"),
                cover,
                S(row, "version"),
                S(row, "updatedAt"),
                own?.downloaded,
                own?.changed,
                (int)Math.Min(int.MaxValue, CatNumber(row, "endorsements"))
            );
            var card = new CatalogCard(
                mod,
                S(g, "name"),
                S(row, "category"),
                CatNumber(row, "downloads"),
                S(g, "id"),
                MarkFor(mod),
                CatalogTags(row),
                picture,
                ParseModAuthor(Child(row, "uploader")),
                CatNumber(row, "fileSize")
            );
            if (catalogCards.Count >= 2500 && !catalogCards.ContainsKey(uid))
                catalogCards.Remove(catalogCards.Keys.First());
            catalogCards[uid] = card;
            rows.Add(card);
        }
        call.AfterReply(cancel => ReadViewerMarks(rows.Select(x => x.mod.uid).ToArray(), cancel));
        return new
        {
            rows,
            page,
            total = CatNumber(result, "totalCount"),
        };
    }

    // Request "catalogGames": 60 games from an offset, by name or by mod count.
    async Task<object?> CatalogGames(CatalogGamesRequest request, BridgeRequest call)
    {
        string term = BridgeText.Clip(request.Term, 80);
        int offset = Math.Clamp(request.Offset, 0, 6000);
        const string q =
            "query DeckGames($filter:GamesSearchFilter,$offset:Int,$sort:[GamesSearchSort!]){games(filter:$filter,offset:$offset,count:60,sort:$sort){totalCount nodes{domainName name modCount}}}";
        bool alphabetical = BridgeText.Clip(request.Sort, 12) == "name";
        var vars = new Dictionary<string, object>
        {
            { "offset", offset },
            {
                "sort",
                new[]
                {
                    new Dictionary<string, object>
                    {
                        { alphabetical ? "name" : "mods", new { direction = alphabetical ? "ASC" : "DESC" } },
                    },
                }
            },
        };
        if (term.Length > 0)
            vars["filter"] = new { name = new[] { new { value = term, op = "WILDCARD" } } };
        var result = await CatalogQuery(q, vars, "games", call.Cancel);
        var rows = ArrayOf(Child(result, "nodes"))
            .Select(x => new
            {
                domain = S(x, "domainName"),
                name = S(x, "name"),
                count = CatNumber(x, "modCount"),
            })
            .Where(x => ValidGame(x.domain))
            .ToArray();
        return new
        {
            rows,
            offset,
            next = offset + 60 < CatNumber(result, "totalCount"),
        };
    }

    // Request "catalogCategories": the category, tag and language facets for a game, or for all games.
    async Task<object?> CatalogCategories(CatalogCategoriesRequest request, BridgeRequest call)
    {
        string game = BridgeText.Clip(request.Game, 81);
        if (game.Length > 0 && !ValidGame(game))
            return EmptyCatalogCategories();
        const string q =
            "query DeckCategories($filter:ModsFilter){mods(filter:$filter,facets:{categoryName:[],tag:[],languageName:[]},count:1){facetsData}}";
        var filters = new List<object> { new { adultContent = new[] { new { value = false, op = "EQUALS" } } } };
        if (game.Length > 0)
            filters.Add(EqualsFilter("gameDomainName", game));
        var result = await CatalogQuery(q, new { filter = new { filter = filters, op = "AND" } }, "mods", call.Cancel);
        var facets = Child(result, "facetsData");
        var categories = ReadCatalogFacets(facets, "categoryName");
        var tags = ReadCatalogFacets(facets, "tag");
        var languages = ReadCatalogFacets(facets, "languageName");
        return new
        {
            rows = categories.Select(x => x.value).ToArray(),
            categories,
            tags,
            languages,
        };
    }

    static object EmptyCatalogCategories() =>
        new
        {
            rows = Array.Empty<string>(),
            tags = Array.Empty<object>(),
            error = true,
        };

    // Request "catalogDetails": description, requirements and uploader of the open mod. Its mark follows as a push.
    async Task<object?> CatalogDetails(CatalogDetailsRequest request, BridgeRequest call)
    {
        var uid = BridgeText.Clip(request.Uid, 24);
        var mod = FindMod(uid) ?? throw new InvalidOperationException("The mod is not known.");
        var gameId = catalogCards.GetValueOrDefault(uid)?.gameId;
        if (string.IsNullOrEmpty(gameId))
            gameId = await ResolveGameId(mod, call.Cancel);
        if (string.IsNullOrEmpty(gameId))
            throw new InvalidOperationException("The game id is not known.");
        var q =
            "query DeckDetails($modId:ID!,$gameId:ID!){mod(modId:$modId,gameId:$gameId){description pictureUrl uploader{memberId name avatar modCount} tags{name retired} "
            + RequirementFields
            + "}}";
        var result = await CatalogQuery(q, new { modId = mod.modId.ToString(), gameId }, "mod", call.Cancel);
        var requirements = ParseRequirements(Child(result, "modRequirements"), mod.game, gameId);
        call.AfterReply(cancel => ReadViewerMarks([uid], cancel));
        return new
        {
            uid,
            description = CatInput(result, "description", 160000),
            requirements,
            uploader = ParseModAuthor(Child(result, "uploader")),
            tags = CatalogTags(result),
            picture = S(result, "pictureUrl"),
            mark = MarkFor(mod),
        };
    }
}
