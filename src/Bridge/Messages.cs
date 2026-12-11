// Typed bodies of UI requests (see BridgeRouter.MapRequest<TRequest>). Property names match the JS fields
// case-insensitively, and numbers may arrive as strings. Extra fields, such as "action" and "requestId", are ignored.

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

static class BridgeText
{
    /// <summary>Trimmed text cut to <paramref name="max"/> characters, as CatInput does for JsonElement input.</summary>
    public static string Clip(string? text, int max)
    {
        var s = (text ?? "").Trim();
        return s.Length > max ? s[..max] : s;
    }
}
