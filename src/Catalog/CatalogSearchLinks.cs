using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

sealed partial class Deck
{
    // Request "catalogSearchLink": what a Nexus mod, author or game link pasted into the search opens.
    async Task<object?> CatalogSearchLink(JsonElement message, BridgeRequest call)
    {
        switch (S(message, "kind"))
        {
            case "mod" when TryDeckModLink(S(message, "url"), out var domain, out var modId, out var tab):
                return new { card = await FindLinkedCard(domain, modId, call.Cancel), tab };
            case "author"
                when int.TryParse(
                    S(message, "memberId"),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var memberId
                )
                    && memberId > 0:
                var profile = authorProfiles.Values.FirstOrDefault(x => x.memberId == memberId);
                if (profile is null)
                {
                    const string q = "query DeckLinkedAuthor($id:Int!){user(id:$id){memberId name avatar modCount}}";
                    profile = ParseModAuthor(await CatalogQuery(q, new { id = memberId }, "user", call.Cancel));
                    if (profile is null || profile.memberId != memberId)
                        break;
                    if (authorProfiles.Count >= 300 && !authorProfiles.ContainsKey(profile.name))
                        authorProfiles.Remove(authorProfiles.Keys.First());
                    authorProfiles[profile.name] = profile;
                }
                return new { profile };
            case "game":
                var requested = S(message, "domain");
                if (!ValidGame(requested))
                    break;
                const string query =
                    "query DeckLinkedGame($domainName:String!){game(domainName:$domainName){domainName name}}";
                var game = await CatalogQuery(query, new { domainName = requested }, "game", call.Cancel);
                var name = CatInput(game, "name", 120);
                if (name.Length == 0 || S(game, "domainName") != requested)
                    break;
                return new { game = new { domain = requested, name } };
        }
        return new { error = true };
    }
}
