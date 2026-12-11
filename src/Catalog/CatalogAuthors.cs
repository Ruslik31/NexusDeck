using System.Text.Json;

sealed record ModAuthor(string name, int memberId, string avatar, long modCount);

sealed partial class Deck
{
    static ModAuthor? ParseModAuthor(JsonElement item)
    {
        string name = CatInput(item, "name", 100);
        if (name.Length == 0 || !int.TryParse(S(item, "memberId"), out var id) || id <= 0)
            return null;
        var raw = CatInput(item, "avatar", 1000);
        string avatar =
            Uri.TryCreate(raw, UriKind.Absolute, out var url)
            && url.Scheme == "https"
            && url.IsDefaultPort
            && url.UserInfo.Length == 0
            && url.IdnHost == "avatars.nexusmods.com"
                ? url.AbsoluteUri
                : "";
        return new(name, id, avatar, CatNumber(item, "modCount"));
    }

    readonly Dictionary<string, ModAuthor> authorProfiles = new(StringComparer.OrdinalIgnoreCase);

    // Request "catalogAuthor": the member profile for an author name, or { profile: null } when there is none.
    async Task<object?> CatalogAuthor(CatalogAuthorRequest request, BridgeRequest call)
    {
        var name = BridgeText.Clip(request.Name, 100);
        if (name.Length == 0)
            return new { error = true };
        if (authorProfiles.TryGetValue(name, out var profile))
            return new { profile };
        const string q = "query DeckAuthor($name:String!){userByName(name:$name){memberId name avatar modCount}}";
        var profileData = await Request(CatalogApi, "", new { query = q, variables = new { name } }, call.Cancel);
        if (Child(profileData, "errors").ValueKind == JsonValueKind.Array)
            throw new InvalidOperationException("The author query returned errors.");
        profile = ParseModAuthor(Child(Child(profileData, "data"), "userByName"));
        if (profile is not null)
        {
            if (authorProfiles.Count >= 300)
                authorProfiles.Remove(authorProfiles.Keys.First());
            authorProfiles[name] = profile;
        }
        return new { profile };
    }
}
