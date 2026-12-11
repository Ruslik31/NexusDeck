using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using static NexusJson;

/// <summary>
/// Nexus collections through the anonymous GraphQL API: search pages and one collection revision, parsed into the
/// records the UI reads. Links and images are kept only when they point where they should (see the Safe* and *Url
/// helpers). Used on the UI thread only.
/// </summary>
sealed class NexusCollectionsClient(NexusApiClient api)
{
    public const int CollectionsPageSize = 24;
    public const int CollectionsMaxPage = 415; // Nexus search offset cannot exceed its 10,000 result window.
    public const string CollectionCardFields =
        "slug name summary game{domainName name} user{name} tileImage{url} headerImage{url} latestPublishedRevision{revisionNumber modCount adultContent} endorsements overallRating overallRatingCount adultContent collectionSchemaId updatedAt totalDownloads category{name} badges{name}";
    public const string CollectionListQuery =
        "query DeckCollections($filter:CollectionsSearchFilter,$sort:[CollectionsSearchSort!],$offset:Int){collectionsV2(filter:$filter,sort:$sort,offset:$offset,count:24){totalCount nodes{"
        + CollectionCardFields
        + "}}}";
    public const string CollectionDetailQuery =
        "query DeckCollection($game:String,$slug:String,$revision:Int,$adult:Boolean){collection(domainName:$game,slug:$slug,viewAdultContent:$adult){"
        + CollectionCardFields
        + " description tags{name} media{...on CollectionImage{title url}} publicRevisions{revisionNumber revisionStatus updatedAt overallRating overallRatingCount}} collectionRevision(domainName:$game,slug:$slug,revision:$revision,viewAdultContent:$adult){revisionNumber revisionStatus adultContent collectionSchemaId collection{slug game{domainName}} installationInfo totalSize collectionChangelog{description} gameVersions{reference} externalResources{name optional resourceType author version resourceUrl} modFiles{fileId optional version updatePolicy file{modId modUid name category sizeInBytes game{domainName} mod{name status}}}}}";

    public static bool ValidCollectionGame(string game) =>
        game.Length is > 0 and <= 81 && ValidGame(game) && !game.Any(char.IsControl);

    public static bool ValidCollectionSlug(string slug) =>
        Regex.IsMatch(slug, @"\A[a-z0-9][a-z0-9_-]{0,79}\z", RegexOptions.CultureInvariant);

    public static bool ValidCollectionModUid(string uid) =>
        ulong.TryParse(uid, NumberStyles.None, CultureInfo.InvariantCulture, out ulong number) && number != 0;

    public static string CollectionUrl(string game, string slug, int revision = 0)
    {
        if (!ValidCollectionGame(game) || !ValidCollectionSlug(slug))
            return "";
        return $"https://www.nexusmods.com/games/{game}/collections/{slug}"
            + (revision > 0 ? "/revisions/" + revision.ToString(CultureInfo.InvariantCulture) : "");
    }

    public static string CollectionManagerUrl(string game, string slug, int revision, int schemaId, string status)
    {
        if (
            !ValidCollectionGame(game)
            || !ValidCollectionSlug(slug)
            || revision <= 0
            || schemaId != 1
            || status != "published"
        )
            return "";
        return $"nxm://{game}/collections/{slug}/revisions/{revision.ToString(CultureInfo.InvariantCulture)}";
    }

    public static string CollectionImageUrl(JsonElement item) => SafeCollectionImage(S(item, "url"));

    public static string SafeCollectionImage(string url)
    {
        if (
            url.Length > 1500
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || !uri.IsDefaultPort
            || uri.Scheme != "https"
            || uri.UserInfo.Length != 0
        )
            return "";
        return uri.IdnHost is "media.nexusmods.com" or "staticdelivery.nexusmods.com" or "images.nexusmods.com"
            ? uri.AbsoluteUri
            : "";
    }

    public static int CollectionInt(JsonElement item, string field) => (int)Math.Min(int.MaxValue, Number(item, field));

    public static string SafeCollectionResource(JsonElement item)
    {
        var raw = Input(item, "resourceUrl", 2100);
        return
            S(item, "resourceType") is "direct" or "browse"
            && Uri.TryCreate(raw, UriKind.Absolute, out var uri)
            && uri.Scheme == "https"
            && uri.IsDefaultPort
            && uri.UserInfo.Length == 0
            && uri.HostNameType == UriHostNameType.Dns
            ? uri.AbsoluteUri
            : "";
    }

    public static bool CollectionBool(JsonElement item, string field) =>
        Child(item, field).ValueKind == JsonValueKind.True;

    public static double? CollectionRating(JsonElement item) =>
        double.TryParse(S(item, "overallRating"), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
        && double.IsFinite(value)
        && value >= 0
        && value <= 100
            ? value
            : null;

    public static string[] CollectionNames(JsonElement node, string field, string prop = "name") =>
        ArrayOf(Child(node, field))
            .Select(x => Input(x, prop, 180))
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(100)
            .ToArray();

    public static CollectionCard? ParseCollectionCard(JsonElement node)
    {
        var gameNode = Child(node, "game");
        var game = S(gameNode, "domainName");
        var slug = S(node, "slug");
        var url = CollectionUrl(game, slug);
        var name = Input(node, "name", 240);
        if (url == "" || name == "")
            return null;
        var revision = Child(node, "latestPublishedRevision");
        var image = CollectionImageUrl(Child(node, "tileImage"));
        if (image == "")
            image = CollectionImageUrl(Child(node, "headerImage"));
        return new(
            slug,
            game,
            Input(gameNode, "name", 160),
            name,
            Input(node, "summary", 3000),
            Input(Child(node, "user"), "name", 120),
            image,
            CollectionInt(revision, "modCount"),
            Number(node, "endorsements"),
            CollectionRating(node),
            CollectionInt(node, "overallRatingCount"),
            Number(node, "totalDownloads"),
            CollectionBool(node, "adultContent") || CollectionBool(revision, "adultContent"),
            CollectionInt(revision, "revisionNumber"),
            CollectionInt(node, "collectionSchemaId"),
            Input(node, "updatedAt", 64),
            url,
            Input(Child(node, "category"), "name", 160),
            CollectionNames(node, "badges")
        );
    }

    public static object CollectionFilters(string game, string term, string modUid, string adult)
    {
        var filter = new List<object> { new { hasPublishedRevision = new[] { new { value = true, op = "EQUALS" } } } };
        if (game.Length > 0)
        {
            if (!ValidCollectionGame(game))
                throw new ArgumentException("Invalid game domain.");
            filter.Add(NexusApiClient.EqualsFilter("gameDomain", game));
        }
        if (modUid.Length > 0)
        {
            if (!ValidCollectionModUid(modUid))
                throw new ArgumentException("Invalid Nexus mod ID.");
            filter.Add(NexusApiClient.EqualsFilter("modUid", modUid));
        }
        if (adult != "any")
            filter.Add(new { adultContent = new[] { new { value = adult == "only", op = "EQUALS" } } });
        if (term.Length > 0)
            filter.Add(new { generalSearch = new[] { new { value = term, op = "WILDCARD" } } });
        return new { filter, op = "AND" };
    }

    public async Task<CollectionPage> QueryCollectionsAsync(
        string game,
        string term,
        string sort,
        int page,
        string modUid,
        CancellationToken cancel,
        string adult = ""
    )
    {
        page = Math.Clamp(page, 0, CollectionsMaxPage);
        term = term.Trim();
        if (term.Length > 100)
            term = term[..100];
        var field = sort switch
        {
            "new" or "recent" => "createdAt",
            "likes" or "endorsed" => "endorsements",
            "rating" => "rating",
            "downloads" => "downloads",
            "relevance" when term.Length > 0 => "relevance",
            _ when term.Length > 0 => "relevance",
            _ => "endorsements",
        };
        var order = new[] { new Dictionary<string, object> { { field, new { direction = "DESC" } } } };
        var result = await api.CatalogQueryAsync(
            CollectionListQuery,
            new
            {
                filter = CollectionFilters(game, term, modUid, adult),
                sort = order,
                offset = page * CollectionsPageSize,
            },
            "collectionsV2",
            cancel
        );
        cancel.ThrowIfCancellationRequested();
        var rows = ArrayOf(Child(result, "nodes"))
            .Select(ParseCollectionCard)
            .OfType<CollectionCard>()
            .Where(x => (adult == "any" || x.adult == (adult == "only")) && (game.Length == 0 || x.game == game))
            .DistinctBy(x => (x.game, x.slug))
            .ToArray();
        return new(rows, Number(result, "totalCount"), page, CollectionsPageSize);
    }

    public static CollectionItem ParseCollectionItem(JsonElement node, string game)
    {
        var file = Child(node, "file");
        var mod = Child(file, "mod");
        var modGame = S(Child(file, "game"), "domainName");
        var modId = CollectionInt(file, "modId");
        var fileId = CollectionInt(node, "fileId");
        var uid = S(file, "modUid");
        var status = S(mod, "status");
        bool link =
            modGame == game
            && ValidCollectionGame(modGame)
            && modId > 0
            && ulong.TryParse(uid, NumberStyles.None, CultureInfo.InvariantCulture, out ulong packed)
            && (packed >> 32) > 0
            && (packed & uint.MaxValue) == (uint)modId
            && status == "published";
        var url = link ? $"https://www.nexusmods.com/{game}/mods/{modId.ToString(CultureInfo.InvariantCulture)}" : "";
        return new(
            link ? uid : "",
            link ? modGame : game,
            link ? modId : 0,
            fileId,
            Input(mod, "name", 240),
            Input(file, "name", 240),
            Input(node, "version", 100),
            CollectionBool(node, "optional"),
            Input(node, "updatePolicy", 80).ToLowerInvariant(),
            url,
            S(file, "category"),
            Number(file, "sizeInBytes")
        );
    }

    public static CollectionDetail ParseCollectionDetail(
        JsonElement data,
        string game,
        string slug,
        int revision,
        bool showAdult
    )
    {
        var metadata = Child(data, "collection");
        var item = Child(data, "collectionRevision");
        var card = ParseCollectionCard(metadata);
        var number = CollectionInt(item, "revisionNumber");
        var revisionCollection = Child(item, "collection");
        if (
            card is null
            || card.game != game
            || card.slug != slug
            || number <= 0
            || (revision > 0 && number != revision)
            || S(revisionCollection, "slug") != slug
            || S(Child(revisionCollection, "game"), "domainName") != game
            || (!showAdult && (card.adult || CollectionBool(item, "adultContent")))
        )
            throw new InvalidOperationException("Nexus collection is not available.");
        var versions = ArrayOf(Child(metadata, "publicRevisions"))
            .Where(x => S(x, "revisionStatus") == "published")
            .Select(x => new CollectionRevisionInfo(
                CollectionInt(x, "revisionNumber"),
                Input(x, "updatedAt", 64),
                CollectionRating(x),
                CollectionInt(x, "overallRatingCount")
            ))
            .Where(x => x.revision > 0)
            .DistinctBy(x => x.revision)
            .OrderByDescending(x => x.revision)
            .Take(800)
            .ToList();
        var items = ArrayOf(Child(item, "modFiles"))
            .Select(x => ParseCollectionItem(x, game))
            .Where(x => x.fileId > 0)
            .ToArray();
        var resources = ArrayOf(Child(item, "externalResources"))
            .Select(x => new CollectionResource(
                Input(x, "name", 240),
                Input(x, "author", 120),
                Input(x, "version", 100),
                CollectionBool(x, "optional"),
                Input(x, "resourceType", 40),
                SafeCollectionResource(x)
            ))
            .Where(x => x.name != "")
            .ToArray();
        var media = ArrayOf(Child(metadata, "media"))
            .Select(x => new CollectionMedia(Input(x, "title", 200), CollectionImageUrl(x)))
            .Where(x => x.url != "")
            .DistinctBy(x => x.url)
            .Take(80)
            .ToArray();
        var selected = new CollectionRevisionDetail(
            number,
            items,
            resources,
            Input(Child(item, "collectionChangelog"), "description", 50000),
            Input(item, "installationInfo", 50000),
            Number(item, "totalSize"),
            CollectionNames(item, "gameVersions", "reference"),
            CollectionUrl(game, slug, number),
            CollectionManagerUrl(
                game,
                slug,
                number,
                CollectionInt(item, "collectionSchemaId"),
                S(item, "revisionStatus")
            )
        );
        var schema = CollectionInt(item, "collectionSchemaId");
        return new(
            schema > 0 ? card with { schemaId = schema } : card,
            Input(metadata, "description", 200000),
            versions.ToArray(),
            selected,
            CollectionNames(metadata, "tags"),
            media,
            card.badges
        );
    }

    public async Task<CollectionDetail> QueryCollectionAsync(
        string game,
        string slug,
        int revision,
        CancellationToken cancel,
        string adult = ""
    )
    {
        if (!ValidCollectionGame(game) || !ValidCollectionSlug(slug) || revision < 0)
            throw new ArgumentException("Invalid Nexus collection ID.");
        bool showAdult = adult is "any" or "only";
        var response = await api.RequestAsync(
            NexusApiClient.GraphQl,
            "",
            new
            {
                query = CollectionDetailQuery,
                variables = new
                {
                    game,
                    slug,
                    revision = revision == 0 ? (int?)null : revision,
                    adult = showAdult,
                },
            },
            cancel
        );
        cancel.ThrowIfCancellationRequested();
        return ParseCollectionDetail(Child(response, "data"), game, slug, revision, showAdult);
    }
}
