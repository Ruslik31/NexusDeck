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
    static bool ValidCollectionModUid(string uid) => NexusCollectionsClient.ValidCollectionModUid(uid);

    static string SafeCollectionImage(string url) => NexusCollectionsClient.SafeCollectionImage(url);

    static string CollectionManagerUrl(string game, string slug, int revision, int schemaId, string status) =>
        NexusCollectionsClient.CollectionManagerUrl(game, slug, revision, schemaId, status);

    static CollectionDetail ParseCollectionDetail(
        JsonElement data,
        string game,
        string slug,
        int revision,
        bool showAdult
    ) => NexusCollectionsClient.ParseCollectionDetail(data, game, slug, revision, showAdult);

    Task<CollectionPage> QueryCollections(
        string game,
        string term,
        string sort,
        int page,
        string modUid,
        CancellationToken cancel,
        string adult = ""
    ) => collections.QueryCollectionsAsync(game, term, sort, page, modUid, cancel, adult);

    Task<CollectionDetail> QueryCollection(
        string game,
        string slug,
        int revision,
        CancellationToken cancel,
        string adult = ""
    ) => collections.QueryCollectionAsync(game, slug, revision, cancel, adult);
}
