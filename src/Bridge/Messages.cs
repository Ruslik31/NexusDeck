using System.Text.Json;

// Typed bodies of UI requests (see BridgeRouter.MapRequest<TRequest>). Property names match the JS fields
// case-insensitively, and numbers may arrive as strings. Extra fields, such as "action" and "requestId", are ignored.
// A string property must only ever receive a JSON string: a number there fails the request. The JS side of each
// record is in types/bridge-messages.d.ts, and tests/js/test-bridge-contract.cjs keeps the two in step.
// Nested, free-form parts (filters, rows, settings entries) stay JsonElement and are validated where they are read.

sealed record ModRelationsRequest(string? Uid, string? Kind, int Page, string? Term);

sealed record NexusSectionRequest(string? Uid, string? Tab, int Page, int Item, string? Fresh);

sealed record ModTranslationResolveRequest(string? Uid, string? Game, long ModId);

sealed record DeckLinkRequest(string? Url);

sealed record CatalogAuthorRequest(string? Name);

sealed record CatalogGamesRequest(string? Term, int Offset, string? Sort);

sealed record CatalogCategoriesRequest(string? Game);

sealed record CatalogDetailsRequest(string? Uid);

sealed record CatalogFilesRequest(string? Uid);

sealed record CollectionSearchRequest(string? Game, string? Term, string? Sort, int Page, string? Uid, string? Adult);

sealed record CollectionDetailRequest(string? Game, string? Slug, int Revision, string? Adult);

sealed record CollectionGamesRequest(string? Term);

sealed record WebSettingsRequest(JsonElement Entries);

sealed record ViewingHistoryWriteRequest(JsonElement Rows);

sealed record TranslateBlocksRequest(string? Language, JsonElement Blocks);

sealed record CatalogSearchRequest(
    string? Game,
    string? Term,
    string? Category,
    string? Tag,
    string? Sort,
    int? Page,
    string? Mode,
    string? Credited,
    int? AuthorId,
    JsonElement Advanced
);

sealed record CatalogSearchLinkRequest(string? Kind, string? Url, int? MemberId, string? Domain);

sealed record DependencyPlanRequest(string? Plan, string? Uid, int? FileId);

sealed record DependencyFetchRequest(string? Plan, JsonElement Selected, bool? IncludeMain);

sealed record TrackedModsRequest(string? Refresh);

sealed record SiteFileMarksRequest(string? Uid);

sealed record DownloadLatestRequest(string? Uid, string? Mode);

static class BridgeText
{
    /// <summary>Trimmed text cut to <paramref name="max"/> characters, as CatInput does for JsonElement input.</summary>
    public static string Clip(string? text, int max)
    {
        var s = (text ?? "").Trim();
        return s.Length > max ? s[..max] : s;
    }
}
