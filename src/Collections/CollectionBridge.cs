using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

sealed partial class Deck
{
    CollectionDetail? lastCollectionDownloadDetail;
    string verifiedCollectionManagerUrl = "";

    static bool HasVortexHandler()
    {
        try
        {
            using var choice = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\nxm\UserChoice"
            );
            var progId = choice?.GetValue("ProgId") as string ?? "nxm";
            using var handler = Registry.ClassesRoot.OpenSubKey(progId + @"\shell\open\command");
            string command = handler?.GetValue(null) as string ?? "";
            var executable = Regex.Match(command, "^\\s*\"([^\"]+)\"");
            return executable.Success
                && Path.GetFileName(executable.Groups[1].Value).Equals("Vortex.exe", StringComparison.OrdinalIgnoreCase)
                && File.Exists(Environment.ExpandEnvironmentVariables(executable.Groups[1].Value));
        }
        catch
        {
            return false;
        }
    }

    void OpenCollectionInVortex(string value)
    {
        if (
            value == verifiedCollectionManagerUrl
            && HasVortexHandler()
            && Regex.IsMatch(
                value,
                @"\Anxm://[a-z0-9][a-z0-9_-]{0,80}/collections/[a-z0-9][a-z0-9_-]{0,79}/revisions/[1-9][0-9]{0,6}\z",
                RegexOptions.CultureInvariant
            )
        )
            Open(value);
    }

    // Requests "collectionSearch" and "modCollections": one page of collections, for a game or for one mod.
    async Task<object?> SearchCollections(CollectionSearchRequest request, BridgeRequest call, bool forMod)
    {
        string game = BridgeText.Clip(request.Game, 81),
            term = BridgeText.Clip(request.Term, 100),
            sort = BridgeText.Clip(request.Sort, 16),
            uid = "";
        int page = Math.Clamp(request.Page, 0, 415);
        if (forMod)
        {
            uid = BridgeText.Clip(request.Uid, 22);
            var mod = FindMod(uid);
            if (mod is null || !IsCatalogId(uid) || !ValidGame(mod.game) || mod.modId <= 0)
                return new { error = true };
            game = mod.game;
        }
        var result = await QueryCollections(
            game,
            term,
            sort,
            page,
            uid,
            call.Cancel,
            BridgeText.Clip(request.Adult, 8)
        );
        return new { result };
    }

    // Request "collectionDetails": one collection revision, and the Vortex link the download buttons may open.
    async Task<object?> CollectionDetails(CollectionDetailRequest request, BridgeRequest call)
    {
        verifiedCollectionManagerUrl = "";
        lastCollectionDownloadDetail = null;
        var result = await QueryCollection(
            BridgeText.Clip(request.Game, 81),
            BridgeText.Clip(request.Slug, 80),
            Math.Clamp(request.Revision, 0, 10000000),
            call.Cancel,
            BridgeText.Clip(request.Adult, 8)
        );
        // A replaced request must not overwrite what the newer one will verify.
        call.Cancel.ThrowIfCancellationRequested();
        lastCollectionDownloadDetail = result;
        verifiedCollectionManagerUrl = result.selected.managerUrl;
        return new
        {
            result = new
            {
                result.card,
                result.description,
                result.revisions,
                result.selected,
                result.tags,
                result.media,
                result.badges,
                vortexAvailable = HasVortexHandler(),
            },
        };
    }

    // Request "collectionGamesSearch": games for the collections filter, by name.
    async Task<object?> CollectionGames(CollectionGamesRequest request, BridgeRequest call)
    {
        var term = BridgeText.Clip(request.Term, 80);
        const string q =
            "query DeckCollectionGames($filter:GamesSearchFilter){games(filter:$filter,count:40,sort:[{mods:{direction:DESC}}]){nodes{domainName name}}}";
        var filter = term.Length == 0 ? null : new { name = new[] { new { value = term, op = "WILDCARD" } } };
        var result = await CatalogQuery(q, new { filter }, "games", call.Cancel);
        var rows = ArrayOf(Child(result, "nodes"))
            .Select(x => new { domain = S(x, "domainName"), name = S(x, "name") })
            .Where(x => ValidGame(x.domain))
            .ToArray();
        return new { rows };
    }
}
