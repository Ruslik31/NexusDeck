// Typed bodies of UI requests (see BridgeRouter.MapRequest<TRequest>). Property names match the JS fields
// case-insensitively, and numbers may arrive as strings. Extra fields, such as "action" and "requestId", are ignored.

sealed record ModRelationsRequest(string? Uid, string? Kind, int Page, string? Term);

sealed record NexusSectionRequest(string? Uid, string? Tab, int Page, int Item, string? Fresh);

sealed record ModTranslationResolveRequest(string? Uid, string? Game, long ModId);

sealed record DeckLinkRequest(string? Url);

sealed record CatalogAuthorRequest(string? Name);

static class BridgeText
{
    /// <summary>Trimmed text cut to <paramref name="max"/> characters, as CatInput does for JsonElement input.</summary>
    public static string Clip(string? text, int max)
    {
        var s = (text ?? "").Trim();
        return s.Length > max ? s[..max] : s;
    }
}
