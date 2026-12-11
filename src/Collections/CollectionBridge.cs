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

    CancellationTokenSource? collectionSearchWork,
        collectionDetailWork,
        collectionGamesWork,
        modCollectionWork;

    async Task SendCollections(JsonElement p, bool forMod)
    {
        if (forMod)
            modCollectionWork?.Cancel();
        else
            collectionSearchWork?.Cancel();
        using var work = new CancellationTokenSource();
        if (forMod)
            modCollectionWork = work;
        else
            collectionSearchWork = work;
        var type = forMod ? "modCollectionResults" : "collectionResults";
        string id = CatInput(p, "value", 24);
        try
        {
            string game = CatInput(p, "game", 81),
                term = CatInput(p, "term", 100),
                sort = CatInput(p, "sort", 16),
                uid = "";
            int page = int.TryParse(S(p, "page"), out var n) ? Math.Clamp(n, 0, 415) : 0;
            if (forMod)
            {
                uid = CatInput(p, "uid", 22);
                var mod = FindMod(uid);
                if (mod is null || !IsCatalogId(uid) || !ValidGame(mod.game) || mod.modId <= 0)
                    throw new InvalidOperationException();
                game = mod.game;
            }
            var result = await QueryCollections(game, term, sort, page, uid, work.Token, CatInput(p, "adult", 8));
            work.Token.ThrowIfCancellationRequested();
            Send(
                new
                {
                    type,
                    id,
                    result,
                }
            );
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested) { }
        catch
        {
            Send(
                new
                {
                    type,
                    id,
                    error = true,
                }
            );
        }
        finally
        {
            if (ReferenceEquals(work, modCollectionWork))
                modCollectionWork = null;
            if (ReferenceEquals(work, collectionSearchWork))
                collectionSearchWork = null;
        }
    }

    async Task SendCollectionDetail(JsonElement p)
    {
        verifiedCollectionManagerUrl = "";
        lastCollectionDownloadDetail = null;
        collectionDetailWork?.Cancel();
        using var work = new CancellationTokenSource();
        collectionDetailWork = work;
        string id = CatInput(p, "value", 24);
        try
        {
            string game = CatInput(p, "game", 81),
                slug = CatInput(p, "slug", 80);
            int revision = int.TryParse(S(p, "revision"), out var n) ? Math.Clamp(n, 0, 10000000) : 0;
            var result = await QueryCollection(game, slug, revision, work.Token, CatInput(p, "adult", 8));
            work.Token.ThrowIfCancellationRequested();
            lastCollectionDownloadDetail = result;
            verifiedCollectionManagerUrl = result.selected.managerUrl;
            Send(
                new
                {
                    type = "collectionDetail",
                    id,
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
                }
            );
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested) { }
        catch
        {
            Send(
                new
                {
                    type = "collectionDetail",
                    id,
                    error = true,
                }
            );
        }
        finally
        {
            if (ReferenceEquals(work, collectionDetailWork))
                collectionDetailWork = null;
        }
    }

    async Task SendCollectionGames(JsonElement p)
    {
        collectionGamesWork?.Cancel();
        using var work = new CancellationTokenSource();
        collectionGamesWork = work;
        string id = CatInput(p, "value", 24),
            term = CatInput(p, "term", 80);
        try
        {
            const string q =
                "query DeckCollectionGames($filter:GamesSearchFilter){games(filter:$filter,count:40,sort:[{mods:{direction:DESC}}]){nodes{domainName name}}}";
            var filter = term.Length == 0 ? null : new { name = new[] { new { value = term, op = "WILDCARD" } } };
            var result = await CatalogQuery(q, new { filter }, "games", work.Token);
            work.Token.ThrowIfCancellationRequested();
            var rows = ArrayOf(Child(result, "nodes"))
                .Select(x => new { domain = S(x, "domainName"), name = S(x, "name") })
                .Where(x => ValidGame(x.domain))
                .ToArray();
            Send(
                new
                {
                    type = "collectionGames",
                    id,
                    rows,
                }
            );
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested) { }
        catch
        {
            Send(
                new
                {
                    type = "collectionGames",
                    id,
                    error = true,
                }
            );
        }
        finally
        {
            if (ReferenceEquals(work, collectionGamesWork))
                collectionGamesWork = null;
        }
    }
}
