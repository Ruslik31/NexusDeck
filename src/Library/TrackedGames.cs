using System.Globalization;
using System.Text.Json;

sealed record TrackedGame(string domain, int count);

sealed partial class Deck
{
    sealed record TrackedReference(string domain, int modId);

    sealed record TrackedModResult(Entry[] rows, Dictionary<string, string> gameNames, int unavailable);

    readonly Dictionary<string, Entry> trackedModCache = new(StringComparer.Ordinal);
    readonly Dictionary<string, string> trackedGameNameCache = new(StringComparer.Ordinal);
    TrackedModResult? lastTrackedResult;
    DateTimeOffset trackedResultLoaded;
    CancellationTokenSource? trackedModRequest;
    const string TrackedModQuery =
        "query DeckTracked($uids:[ID!]!,$count:Int){modsByUid(uids:$uids,count:$count){nodes{uid modId name author summary thumbnailUrl pictureUrl updatedAt version endorsements viewerDownloaded viewerUpdateAvailable game{domainName name}}}}";

    async Task<TrackedReference[]> GetTrackedReferences(string account, CancellationToken cancel = default)
    {
        var data = await Request(ApiRoot + "user/tracked_mods.json", account, cancel: cancel);
        if (data.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("Unexpected tracked list");
        var refs = new HashSet<TrackedReference>();
        foreach (var row in data.EnumerateArray())
        {
            var game = new[]
            {
                S(row, "domain_name"),
                S(row, "game_domain"),
                S(row, "game_domain_name"),
            }.FirstOrDefault(ValidGame);
            if (game is not null && int.TryParse(S(row, "mod_id"), out var id) && id > 0)
                refs.Add(new(game, id));
        }
        if (refs.Count == 0 && data.GetArrayLength() > 0)
            throw new InvalidOperationException("Unrecognized tracked entries");
        return refs.ToArray();
    }

    async Task<TrackedGame[]> GetTrackedGames(string account) =>
        (await GetTrackedReferences(account))
            .GroupBy(x => x.domain, StringComparer.Ordinal)
            .Select(g => new TrackedGame(g.Key, g.Count()))
            .ToArray();

    async Task SendTrackedGames(string id)
    {
        string account = key;
        if (account.Length == 0)
        {
            Send(
                new
                {
                    type = "trackedGames",
                    id,
                    connect = true,
                }
            );
            return;
        }
        try
        {
            var rows = await GetTrackedGames(account);
            if (account == key)
                Send(
                    new
                    {
                        type = "trackedGames",
                        id,
                        rows,
                    }
                );
        }
        catch
        {
            if (account == key)
                Send(
                    new
                    {
                        type = "trackedGames",
                        id,
                        error = true,
                    }
                );
        }
    }

    void ResetTrackedMods()
    {
        trackedModRequest?.Cancel();
        trackedModCache.Clear();
        lastTrackedResult = null;
        trackedResultLoaded = default;
    }

    async Task<TrackedModResult> GetTrackedMods(string account, CancellationToken cancel = default)
    {
        var references = await GetTrackedReferences(account, cancel);
        var expected = new Dictionary<string, TrackedReference>(StringComparer.Ordinal);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var domains = references.Select(x => x.domain).Distinct(StringComparer.Ordinal).ToArray();
        var knownGames = new Dictionary<string, uint>(StringComparer.Ordinal);

        foreach (var domain in domains)
        {
            if (gameIds.TryGetValue(domain, out var cached) && uint.TryParse(cached, out uint number) && number > 0)
                knownGames[domain] = number;
            if (trackedGameNameCache.TryGetValue(domain, out var name))
                names[domain] = name;
        }
        foreach (var group in domains.Where(d => !knownGames.ContainsKey(d)).Chunk(20))
        {
            var aliases = group.Select((domain, i) => (alias: "g" + i, domain)).ToArray();
            var variables = aliases.ToDictionary(g => g.alias, g => g.domain);
            var query =
                "query DeckTrackedGames("
                + string.Join(",", aliases.Select(g => "$" + g.alias + ":String!"))
                + "){"
                + string.Join(
                    " ",
                    aliases.Select(g => g.alias + ":game(domainName:$" + g.alias + "){id domainName name}")
                )
                + "}";
            var reply = await Request(CatalogApi, "", new { query, variables }, cancel);
            var data = Child(reply, "data");
            if (data.ValueKind != JsonValueKind.Object)
                throw new InvalidOperationException("Tracked game lookup failed");
            foreach (var (alias, domain) in aliases)
            {
                var game = Child(data, alias);
                if (S(game, "domainName") != domain || !uint.TryParse(S(game, "id"), out var id) || id == 0)
                    continue;
                knownGames[domain] = id;
                gameIds[domain] = id.ToString(CultureInfo.InvariantCulture);
                var name = S(game, "name");
                if (name.Length > 0)
                {
                    names[domain] = name;
                    trackedGameNameCache[domain] = name;
                }
            }
        }
        foreach (var reference in references)
        {
            if (knownGames.TryGetValue(reference.domain, out var gameId))
            {
                string uid = (((ulong)gameId << 32) | (uint)reference.modId).ToString(CultureInfo.InvariantCulture);
                expected[uid] = reference;
            }
        }

        var rows = new Dictionary<string, Entry>(StringComparer.Ordinal);
        var owned = library.GroupBy(x => x.uid).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var batch in expected.Keys.Chunk(35))
        {
            var reply = await Request(
                CatalogApi,
                account,
                new { query = TrackedModQuery, variables = new { uids = batch, count = batch.Length } },
                cancel
            );
            var nodes = Child(Child(Child(reply, "data"), "modsByUid"), "nodes");
            if (nodes.ValueKind != JsonValueKind.Array)
                throw new InvalidOperationException("Tracked mod lookup failed");
            foreach (var node in nodes.EnumerateArray())
            {
                string uid = S(node, "uid");
                var game = Child(node, "game");
                if (
                    !expected.TryGetValue(uid, out var reference)
                    || reference.domain != S(game, "domainName")
                    || !int.TryParse(S(node, "modId"), out var numericId)
                    || numericId != reference.modId
                    || S(node, "name").Length == 0
                )
                    continue;
                var name = S(game, "name");
                if (name.Length > 0)
                {
                    names[reference.domain] = name;
                    trackedGameNameCache[reference.domain] = name;
                }
                var cover = S(node, "thumbnailUrl");
                if (cover.Length == 0)
                    cover = S(node, "pictureUrl");
                owned.TryGetValue(uid, out var old);
                string reported = S(node, "viewerDownloaded"),
                    updated = S(node, "updatedAt");
                string? downloaded = DateTimeOffset.TryParse(reported, out var date) ? reported : old?.downloaded;
                bool? changed = old?.changed;
                if (downloaded == reported)
                {
                    var mark = Child(node, "viewerUpdateAvailable");
                    changed =
                        mark.ValueKind is JsonValueKind.True or JsonValueKind.False ? mark.GetBoolean()
                        : DateTimeOffset.TryParse(updated, out var remoteDate) ? remoteDate > date
                        : null;
                }
                rows[uid] = new(
                    uid,
                    S(node, "name"),
                    reference.domain,
                    reference.modId,
                    S(node, "author"),
                    S(node, "summary"),
                    cover,
                    S(node, "version"),
                    updated,
                    downloaded,
                    changed,
                    (int)Math.Min(int.MaxValue, CatNumber(node, "endorsements"))
                );
            }
        }
        return new(rows.Values.ToArray(), names, Math.Max(0, references.Length - rows.Count));
    }

    async Task SendTrackedMods(string id, bool force = false)
    {
        if (id.Length > 48)
            return;
        string account = key;
        if (account.Length == 0)
        {
            Send(
                new
                {
                    type = "trackedMods",
                    id,
                    rows = Array.Empty<Entry>(),
                    connect = true,
                }
            );
            return;
        }
        trackedModRequest?.Cancel();
        if (
            !force
            && lastTrackedResult is { } cached
            && DateTimeOffset.UtcNow - trackedResultLoaded < TimeSpan.FromSeconds(90)
        )
        {
            Send(
                new
                {
                    type = "trackedMods",
                    id,
                    cached.rows,
                    cached.gameNames,
                    cached.unavailable,
                }
            );
            return;
        }
        using var work = new CancellationTokenSource();
        trackedModRequest = work;
        try
        {
            var result = await GetTrackedMods(account, work.Token);
            if (work.IsCancellationRequested || account != key)
                return;
            trackedModCache.Clear();
            foreach (var row in result.rows)
                trackedModCache[row.uid] = row;
            lastTrackedResult = result;
            trackedResultLoaded = DateTimeOffset.UtcNow;
            Send(
                new
                {
                    type = "trackedMods",
                    id,
                    result.rows,
                    result.gameNames,
                    result.unavailable,
                }
            );
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested) { }
        catch
        {
            if (!work.IsCancellationRequested && account == key)
                Send(
                    new
                    {
                        type = "trackedMods",
                        id,
                        rows = Array.Empty<Entry>(),
                        error = true,
                    }
                );
        }
        finally
        {
            if (ReferenceEquals(trackedModRequest, work))
                trackedModRequest = null;
        }
    }
}
