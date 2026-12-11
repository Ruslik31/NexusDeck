using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

sealed record CollectionCard(
    string slug,
    string game,
    string gameName,
    string name,
    string summary,
    string author,
    string image,
    int modCount,
    long endorsements,
    double? rating,
    int ratingCount,
    long downloads,
    bool adult,
    int revision,
    int schemaId,
    string updated,
    string url,
    string category,
    string[] badges
);

sealed record CollectionPage(CollectionCard[] rows, long total, int page, int pageSize);

sealed record CollectionRevisionInfo(int revision, string updated, double? rating, int ratingCount);

sealed record CollectionItem(
    string uid,
    string game,
    int modId,
    int fileId,
    string name,
    string fileName,
    string version,
    bool optional,
    string updatePolicy,
    string url,
    string category,
    long bytes
);

sealed record CollectionResource(string name, string author, string version, bool optional, string kind, string url);

sealed record CollectionMedia(string title, string url);

sealed record CollectionRevisionDetail(
    int revision,
    CollectionItem[] items,
    CollectionResource[] resources,
    string changelog,
    string installationInfo,
    long totalSize,
    string[] gameVersions,
    string url,
    string managerUrl
);

sealed record CollectionDetail(
    CollectionCard card,
    string description,
    CollectionRevisionInfo[] revisions,
    CollectionRevisionDetail selected,
    string[] tags,
    CollectionMedia[] media,
    string[] badges
);

sealed partial class Deck
{
    const int CollectionsPageSize = 24;
    const int CollectionsMaxPage = 415; // Nexus search offset cannot exceed its 10,000 result window.
    const string CollectionCardFields =
        "slug name summary game{domainName name} user{name} tileImage{url} headerImage{url} latestPublishedRevision{revisionNumber modCount adultContent} endorsements overallRating overallRatingCount adultContent collectionSchemaId updatedAt totalDownloads category{name} badges{name}";
    const string CollectionListQuery =
        "query DeckCollections($filter:CollectionsSearchFilter,$sort:[CollectionsSearchSort!],$offset:Int){collectionsV2(filter:$filter,sort:$sort,offset:$offset,count:24){totalCount nodes{"
        + CollectionCardFields
        + "}}}";
    const string CollectionDetailQuery =
        "query DeckCollection($game:String,$slug:String,$revision:Int,$adult:Boolean){collection(domainName:$game,slug:$slug,viewAdultContent:$adult){"
        + CollectionCardFields
        + " description tags{name} media{...on CollectionImage{title url}} publicRevisions{revisionNumber revisionStatus updatedAt overallRating overallRatingCount}} collectionRevision(domainName:$game,slug:$slug,revision:$revision,viewAdultContent:$adult){revisionNumber revisionStatus adultContent collectionSchemaId collection{slug game{domainName}} installationInfo totalSize collectionChangelog{description} gameVersions{reference} externalResources{name optional resourceType author version resourceUrl} modFiles{fileId optional version updatePolicy file{modId modUid name category sizeInBytes game{domainName} mod{name status}}}}}";

    static bool ValidCollectionGame(string game) =>
        game.Length is > 0 and <= 81 && ValidGame(game) && !game.Any(char.IsControl);

    static bool ValidCollectionSlug(string slug) =>
        Regex.IsMatch(slug, @"\A[a-z0-9][a-z0-9_-]{0,79}\z", RegexOptions.CultureInvariant);

    static bool ValidCollectionModUid(string uid) =>
        ulong.TryParse(uid, NumberStyles.None, CultureInfo.InvariantCulture, out ulong number) && number != 0;

    static string CollectionUrl(string game, string slug, int revision = 0)
    {
        if (!ValidCollectionGame(game) || !ValidCollectionSlug(slug))
            return "";
        return $"https://www.nexusmods.com/games/{game}/collections/{slug}"
            + (revision > 0 ? "/revisions/" + revision.ToString(CultureInfo.InvariantCulture) : "");
    }

    static string CollectionManagerUrl(string game, string slug, int revision, int schemaId, string status)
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

    static string CollectionImageUrl(JsonElement item) => SafeCollectionImage(S(item, "url"));

    static string SafeCollectionImage(string url)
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

    static int CollectionInt(JsonElement item, string field) => (int)Math.Min(int.MaxValue, CatNumber(item, field));

    static string SafeCollectionResource(JsonElement item)
    {
        var raw = CatInput(item, "resourceUrl", 2100);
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

    static bool CollectionBool(JsonElement item, string field) => Child(item, field).ValueKind == JsonValueKind.True;

    static double? CollectionRating(JsonElement item) =>
        double.TryParse(S(item, "overallRating"), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
        && double.IsFinite(value)
        && value >= 0
        && value <= 100
            ? value
            : null;

    static string[] CollectionNames(JsonElement node, string field, string prop = "name") =>
        ArrayOf(Child(node, field))
            .Select(x => CatInput(x, prop, 180))
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(100)
            .ToArray();

    static CollectionCard? ParseCollectionCard(JsonElement node)
    {
        var gameNode = Child(node, "game");
        var game = S(gameNode, "domainName");
        var slug = S(node, "slug");
        var url = CollectionUrl(game, slug);
        var name = CatInput(node, "name", 240);
        if (url == "" || name == "")
            return null;
        var revision = Child(node, "latestPublishedRevision");
        var image = CollectionImageUrl(Child(node, "tileImage"));
        if (image == "")
            image = CollectionImageUrl(Child(node, "headerImage"));
        return new(
            slug,
            game,
            CatInput(gameNode, "name", 160),
            name,
            CatInput(node, "summary", 3000),
            CatInput(Child(node, "user"), "name", 120),
            image,
            CollectionInt(revision, "modCount"),
            CatNumber(node, "endorsements"),
            CollectionRating(node),
            CollectionInt(node, "overallRatingCount"),
            CatNumber(node, "totalDownloads"),
            CollectionBool(node, "adultContent") || CollectionBool(revision, "adultContent"),
            CollectionInt(revision, "revisionNumber"),
            CollectionInt(node, "collectionSchemaId"),
            CatInput(node, "updatedAt", 64),
            url,
            CatInput(Child(node, "category"), "name", 160),
            CollectionNames(node, "badges")
        );
    }

    static object CollectionFilters(string game, string term, string modUid, string adult)
    {
        var filter = new List<object> { new { hasPublishedRevision = new[] { new { value = true, op = "EQUALS" } } } };
        if (game.Length > 0)
        {
            if (!ValidCollectionGame(game))
                throw new ArgumentException("Invalid game domain.");
            filter.Add(EqualsFilter("gameDomain", game));
        }
        if (modUid.Length > 0)
        {
            if (!ValidCollectionModUid(modUid))
                throw new ArgumentException("Invalid Nexus mod ID.");
            filter.Add(EqualsFilter("modUid", modUid));
        }
        if (adult != "any")
            filter.Add(new { adultContent = new[] { new { value = adult == "only", op = "EQUALS" } } });
        if (term.Length > 0)
            filter.Add(new { generalSearch = new[] { new { value = term, op = "WILDCARD" } } });
        return new { filter, op = "AND" };
    }

    async Task<CollectionPage> QueryCollections(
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
        var result = await CatalogQuery(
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
        return new(rows, CatNumber(result, "totalCount"), page, CollectionsPageSize);
    }

    static CollectionItem ParseCollectionItem(JsonElement node, string game)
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
            CatInput(mod, "name", 240),
            CatInput(file, "name", 240),
            CatInput(node, "version", 100),
            CollectionBool(node, "optional"),
            CatInput(node, "updatePolicy", 80).ToLowerInvariant(),
            url,
            S(file, "category"),
            CatNumber(file, "sizeInBytes")
        );
    }

    static CollectionDetail ParseCollectionDetail(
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
                CatInput(x, "updatedAt", 64),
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
                CatInput(x, "name", 240),
                CatInput(x, "author", 120),
                CatInput(x, "version", 100),
                CollectionBool(x, "optional"),
                CatInput(x, "resourceType", 40),
                SafeCollectionResource(x)
            ))
            .Where(x => x.name != "")
            .ToArray();
        var media = ArrayOf(Child(metadata, "media"))
            .Select(x => new CollectionMedia(CatInput(x, "title", 200), CollectionImageUrl(x)))
            .Where(x => x.url != "")
            .DistinctBy(x => x.url)
            .Take(80)
            .ToArray();
        var selected = new CollectionRevisionDetail(
            number,
            items,
            resources,
            CatInput(Child(item, "collectionChangelog"), "description", 50000),
            CatInput(item, "installationInfo", 50000),
            CatNumber(item, "totalSize"),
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
            CatInput(metadata, "description", 200000),
            versions.ToArray(),
            selected,
            CollectionNames(metadata, "tags"),
            media,
            card.badges
        );
    }

    async Task<CollectionDetail> QueryCollection(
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
        var response = await Request(
            CatalogApi,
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
