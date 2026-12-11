using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

sealed partial class Deck
{
    async Task CatalogSearchLink(JsonElement message)
    {
        var id = S(message, "value");
        if (!Regex.IsMatch(id, @"\Acatalog-link-[0-9]{1,10}\z"))
            return;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(17));
            switch (S(message, "kind"))
            {
                case "mod" when TryDeckModLink(S(message, "url"), out var domain, out var modId, out var tab):
                    var card = await FindLinkedCard(domain, modId, timeout.Token);
                    Send(
                        new
                        {
                            type = "catalogSearchLink",
                            id,
                            card,
                            tab,
                        }
                    );
                    return;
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
                        const string q =
                            "query DeckLinkedAuthor($id:Int!){user(id:$id){memberId name avatar modCount}}";
                        profile = ParseModAuthor(await CatalogQuery(q, new { id = memberId }, "user", timeout.Token));
                        if (profile is null || profile.memberId != memberId)
                            break;
                        if (authorProfiles.Count >= 300 && !authorProfiles.ContainsKey(profile.name))
                            authorProfiles.Remove(authorProfiles.Keys.First());
                        authorProfiles[profile.name] = profile;
                    }
                    Send(
                        new
                        {
                            type = "catalogSearchLink",
                            id,
                            profile,
                        }
                    );
                    return;
                case "game":
                    var requested = S(message, "domain");
                    if (!ValidGame(requested))
                        break;
                    const string query =
                        "query DeckLinkedGame($domainName:String!){game(domainName:$domainName){domainName name}}";
                    var game = await CatalogQuery(query, new { domainName = requested }, "game", timeout.Token);
                    var name = CatInput(game, "name", 120);
                    if (name.Length == 0 || S(game, "domainName") != requested)
                        break;
                    Send(
                        new
                        {
                            type = "catalogSearchLink",
                            id,
                            game = new { domain = requested, name },
                        }
                    );
                    return;
            }
        }
        catch (Exception e)
        {
            DeckLog.Warn("Could not resolve a pasted Nexus link", e);
        }
        Send(
            new
            {
                type = "catalogSearchLink",
                id,
                error = true,
            }
        );
    }
}
