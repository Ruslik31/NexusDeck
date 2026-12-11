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

    async Task CatalogAuthor(JsonElement message)
    {
        var id = CatInput(message, "value", 30);
        var name = CatInput(message, "name", 100);
        if (id.Length == 0 || name.Length == 0)
            return;
        if (authorProfiles.TryGetValue(name, out var profile))
        {
            Send(
                new
                {
                    type = "catalogAuthor",
                    id,
                    profile,
                }
            );
            return;
        }
        using var work = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            const string q = "query DeckAuthor($name:String!){userByName(name:$name){memberId name avatar modCount}}";
            var profileData = await Request(CatalogApi, "", new { query = q, variables = new { name } }, work.Token);
            if (Child(profileData, "errors").ValueKind == JsonValueKind.Array)
                throw new InvalidOperationException();
            profile = ParseModAuthor(Child(Child(profileData, "data"), "userByName"));
            if (profile is not null)
            {
                if (authorProfiles.Count >= 300)
                    authorProfiles.Remove(authorProfiles.Keys.First());
                authorProfiles[name] = profile;
            }
            Send(
                new
                {
                    type = "catalogAuthor",
                    id,
                    profile,
                }
            );
        }
        catch
        {
            Send(
                new
                {
                    type = "catalogAuthor",
                    id,
                    error = true,
                }
            );
        }
    }
}
