using System.Text.Json;

sealed record ViewedCover(string key, string image, string alternate);

sealed partial class Deck
{
    readonly Dictionary<string, uint> viewedCoverGameIds = new(StringComparer.Ordinal);

    async Task LoadViewedCovers(JsonElement request)
    {
        var lookups = ArrayOf(Child(request, "rows"))
            .Take(48)
            .Select(x => (game: CatInput(x, "game", 80), id: (int)Math.Min(int.MaxValue, CatNumber(x, "modId"))))
            .Where(x => ValidGame(x.game) && x.id > 0)
            .Distinct()
            .ToArray();
        if (lookups.Length == 0)
            return;
        try
        {
            var games = lookups.Select(x => x.game).Distinct().Where(x => !viewedCoverGameIds.ContainsKey(x)).ToArray();
            if (games.Length > 0)
            {
                var vars = games.Select((domain, i) => (key: "g" + i, domain)).ToDictionary(x => x.key, x => x.domain);
                var fields = string.Join(" ", vars.Keys.Select(k => k + ":game(domainName:$" + k + "){id domainName}"));
                var query =
                    "query DeckHistoryGames("
                    + string.Join(",", vars.Keys.Select(k => "$" + k + ":String"))
                    + "){"
                    + fields
                    + "}";
                var reply = await Request(CatalogApi, "", new { query, variables = vars });
                var data = Child(reply, "data");
                foreach (var (alias, domain) in vars)
                {
                    var game = Child(data, alias);
                    if (S(game, "domainName") == domain && uint.TryParse(S(game, "id"), out var gid) && gid > 0)
                        viewedCoverGameIds[domain] = gid;
                }
            }
            var uids = lookups
                .Where(x => viewedCoverGameIds.ContainsKey(x.game))
                .Select(x =>
                    (((ulong)viewedCoverGameIds[x.game] << 32) | (uint)x.id).ToString(
                        System.Globalization.CultureInfo.InvariantCulture
                    )
                )
                .ToArray();
            if (uids.Length == 0)
                return;
            const string q =
                "query DeckHistoryCovers($uids:[ID!]!,$count:Int){modsByUid(uids:$uids,count:$count){nodes{modId thumbnailUrl pictureUrl game{domainName}}}}";
            var result = await CatalogQuery(q, new { uids, count = uids.Length }, "modsByUid", default);
            var wanted = lookups.Select(x => x.game + ":" + x.id).ToHashSet(StringComparer.Ordinal);
            var rows = ArrayOf(Child(result, "nodes"))
                .Select(x => new ViewedCover(
                    S(Child(x, "game"), "domainName") + ":" + CatNumber(x, "modId"),
                    S(x, "thumbnailUrl"),
                    S(x, "pictureUrl")
                ))
                .Where(x => wanted.Contains(x.key) && (x.image.Length > 0 || x.alternate.Length > 0))
                .ToArray();
            if (rows.Length > 0)
                Send(new { type = "viewedCovers", rows });
        }
        catch
        { /* Old entries remain usable offline, even if a mod was removed. */
        }
    }
}
