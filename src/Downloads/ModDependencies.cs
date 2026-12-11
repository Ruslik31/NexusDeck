using System.Text.Json;
using System.Text.RegularExpressions;

sealed partial class Deck
{
    const string RequirementFields =
        "modRequirements{nexusRequirements(count:100){totalCount nodes{modName modId gameId externalRequirement url notes}}dlcRequirements{gameExpansion{name} notes}}";
    const int DependencyQueueLimit = 40;

    sealed record RequirementItem(
        string uid,
        string name,
        string url,
        string notes,
        string kind,
        bool available,
        bool downloaded,
        bool recommended
    );

    sealed record QueueChoice(Entry mod, NexusFile file);

    sealed record DownloadPlan(
        QueueChoice main,
        Dictionary<string, Entry> allowed,
        DateTimeOffset expires,
        string account
    );

    readonly Dictionary<string, DownloadPlan> activeDependencyPlans = new();
    readonly HashSet<string> committingDependencyPlans = new();

    static string PublicRequirementUrl(string raw)
    {
        if (raw.StartsWith('/') || raw.StartsWith("//", StringComparison.Ordinal))
        {
            if (!Uri.TryCreate(new Uri("https://www.nexusmods.com"), raw, out var absolute))
                return "";
            raw = absolute.AbsoluteUri;
        }
        if (
            raw.Length > 1500
            || !Uri.TryCreate(raw, UriKind.Absolute, out var url)
            || url.Scheme is not ("http" or "https")
            || !url.IsDefaultPort
            || url.UserInfo.Length != 0
            || url.HostNameType != UriHostNameType.Dns
            || !url.Host.Contains('.')
            || url.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
        )
            return "";
        return url.AbsoluteUri;
    }

    static bool UnconditionalRequirement(string notes) =>
        !Regex.IsMatch(
            notes,
            @"\b(optional|only|if|unless|for the .{1,40} version|not needed|recommended|soft requirement|optionnel|opcional|optionalmente)\b|необязательн|опциональн|только|при использован",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
        );

    static RequirementItem[] ParseRequirements(JsonElement root, string currentGame, string currentGameId)
    {
        var output = new List<RequirementItem>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in ArrayOf(Child(Child(root, "nexusRequirements"), "nodes")).Take(100))
        {
            var name = CatInput(row, "modName", 220);
            if (name == "")
                continue;
            var notes = CatInput(row, "notes", 3000);
            var url = PublicRequirementUrl(S(row, "url"));
            string gid = S(row, "gameId");
            string uid = "";
            if (
                Child(row, "externalRequirement").ValueKind != JsonValueKind.True
                && uint.TryParse(gid, out var game)
                && game > 0
                && int.TryParse(S(row, "modId"), out var mod)
                && mod > 0
            )
            {
                uid = (((ulong)game << 32) | (uint)mod).ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (url == "" && gid == currentGameId && ValidGame(currentGame))
                    url = $"https://www.nexusmods.com/{currentGame}/mods/{mod}";
            }
            if (!seen.Add(uid != "" ? uid : url + "\n" + name))
                continue;
            output.Add(
                new(
                    uid,
                    name,
                    url,
                    notes,
                    uid != "" ? "nexus" : "external",
                    false,
                    false,
                    UnconditionalRequirement(notes)
                )
            );
        }
        foreach (var row in ArrayOf(Child(root, "dlcRequirements")).Take(40))
        {
            string name = CatInput(Child(row, "gameExpansion"), "name", 220);
            if (name == "")
                continue;
            output.Add(new("", name, "", CatInput(row, "notes", 3000), "dlc", false, false, false));
        }
        return output.ToArray();
    }

    static bool HasConfirmedNoRequirements(JsonElement root)
    {
        var nexus = Child(root, "nexusRequirements");
        var nodes = Child(nexus, "nodes");
        var dlc = Child(root, "dlcRequirements");
        return long.TryParse(S(nexus, "totalCount"), out var total)
            && total == 0
            && nodes.ValueKind == JsonValueKind.Array
            && nodes.GetArrayLength() == 0
            && dlc.ValueKind == JsonValueKind.Array
            && dlc.GetArrayLength() == 0;
    }

    async Task<(RequirementItem[] rows, int unlisted, bool confirmedEmpty)> ReadDependencies(
        Entry mod,
        CancellationToken cancel
    )
    {
        var gid = await ResolveGameId(mod, cancel);
        if (gid == "")
            throw new InvalidOperationException(L("Couldn't identify which game these requirements are for."));
        var q = "query DeckRequirements($m:ID!,$g:ID!){mod(modId:$m,gameId:$g){" + RequirementFields + "}}";
        var response = await CatalogQuery(q, new { m = mod.modId.ToString(), g = gid }, "mod", cancel);
        var req = Child(response, "modRequirements");
        if (req.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException(L("Nexus didn't return the mod's requirements."));
        var reqPage = Child(req, "nexusRequirements");
        long remainder = Math.Max(0, CatNumber(reqPage, "totalCount") - ArrayOf(Child(reqPage, "nodes")).Count());
        return (
            ParseRequirements(req, mod.game, gid),
            (int)Math.Min(int.MaxValue, remainder),
            HasConfirmedNoRequirements(req)
        );
    }

    async Task<Dictionary<string, Entry>> ResolveDependencyMods(string[] uids, CancellationToken cancel)
    {
        var byId = new Dictionary<string, Entry>();
        const string q =
            "query DeckDependencyMods($uids:[ID!]!,$count:Int){modsByUid(uids:$uids,count:$count){nodes{uid modId name author version status thumbnailUrl pictureUrl updatedAt game{id domainName name}}}}";
        foreach (var chunk in uids.Chunk(35))
        {
            var result = await CatalogQuery(q, new { uids = chunk, count = chunk.Length }, "modsByUid", cancel);
            var wanted = chunk.ToHashSet(StringComparer.Ordinal);
            foreach (var row in ArrayOf(Child(result, "nodes")))
            {
                var uid = S(row, "uid");
                if (!wanted.Contains(uid))
                    continue;
                var game = Child(row, "game");
                var domain = S(game, "domainName");
                if (!ValidGame(domain) || !int.TryParse(S(row, "modId"), out int id) || id <= 0 || S(row, "name") == "")
                    continue;
                var status = S(row, "status");
                if (status.Length > 0 && status is not ("PUBLISHED" or "published"))
                    continue;
                var mod = new Entry(
                    uid,
                    S(row, "name"),
                    domain,
                    id,
                    S(row, "author"),
                    image: S(row, "thumbnailUrl"),
                    version: S(row, "version"),
                    updated: S(row, "updatedAt")
                );
                byId[uid] = mod;
                if (catalogCards.Count >= 2500 && !catalogCards.ContainsKey(uid))
                    catalogCards.Remove(catalogCards.Keys.First());
                if (!catalogCards.ContainsKey(uid))
                    catalogCards[uid] = new(mod, S(game, "name"), "", 0, S(game, "id"), picture: S(row, "pictureUrl"));
            }
        }
        return byId;
    }

    static bool DependencyRequestId(string id) =>
        id.Length is > 0 and <= 48 && Regex.IsMatch(id, @"\A[a-zA-Z0-9_-]+\z", RegexOptions.CultureInvariant);

    static bool QueueActive(Transfer job) => job.Status is "queued" or "link" or "active";

    bool IsQueued(string uid, int file) => transfers.Any(x => x.ModUid == uid && x.FileId == file && QueueActive(x));

    async Task DependencyPlan(JsonElement p)
    {
        string id = S(p, "value"),
            uid = CatInput(p, "uid", 120);
        if (!DependencyRequestId(id))
            return;
        void Err(string error) =>
            Send(
                new
                {
                    type = "dependencyPlan",
                    id,
                    uid,
                    error,
                }
            );
        var mod = FindMod(uid);
        if (mod is null || mod.modId <= 0)
        {
            Err(L("Couldn't find the selected mod."));
            return;
        }
        if (!int.TryParse(S(p, "fileId"), out var preferred) || preferred < 0)
        {
            Err(L("Couldn't identify the file."));
            return;
        }
        using var work = new CancellationTokenSource(TimeSpan.FromSeconds(24));
        var account = key;
        if (account.Length == 0 && !args.Contains("--qa-dependencies"))
        {
            Err(L("Connect your API key in Settings to download files."));
            return;
        }
        try
        {
            var picker = await GetFiles(mod);
            var file = preferred > 0 ? picker.files.FirstOrDefault(x => x.id == preferred) : PrimaryMain(picker.files);
            if (file is null)
            {
                Send(
                    new
                    {
                        type = "dependencyPlan",
                        id,
                        uid,
                        error = preferred == 0
                            ? L("This mod has no main file. Choose a version in the Files tab.")
                            : L("Nexus no longer lists this file."),
                        choose = preferred == 0,
                        url = $"https://www.nexusmods.com/{mod.game}/mods/{mod.modId}?tab=files",
                    }
                );
                return;
            }
            var (rows, unlisted, _) = await ReadDependencies(mod, work.Token);
            var available = await ResolveDependencyMods(
                rows.Where(r => r.kind == "nexus" && r.uid != uid).Select(r => r.uid).Distinct().ToArray(),
                work.Token
            );
            if (account != key)
                return;
            var choices = rows.Where(r => r.uid != uid)
                .Select(r =>
                {
                    if (!available.TryGetValue(r.uid, out var dep))
                        return r;
                    var mark = MarkFor(dep);
                    return r with
                    {
                        available = true,
                        url = $"https://www.nexusmods.com/{dep.game}/mods/{dep.modId}",
                        downloaded = mark.kind is "downloaded" or "update",
                    };
                })
                .ToArray();
            if (key.Length > 0 && available.Count > 0)
            {
                await ReadViewerMarks(available.Keys, work.Token, broadcast: false);
                if (account != key)
                    return;
                for (int i = 0; i < choices.Length; i++)
                    if (available.TryGetValue(choices[i].uid, out var dep))
                    {
                        var mark = MarkFor(dep);
                        choices[i] = choices[i] with { downloaded = mark.kind is "downloaded" or "update" };
                    }
            }
            foreach (
                var expired in activeDependencyPlans
                    .Where(x => x.Value.expires < DateTimeOffset.UtcNow)
                    .Select(x => x.Key)
                    .ToArray()
            )
                activeDependencyPlans.Remove(expired);
            if (activeDependencyPlans.Count >= 15)
                activeDependencyPlans.Remove(activeDependencyPlans.Keys.First());
            activeDependencyPlans[id] = new(new(mod, file), available, DateTimeOffset.UtcNow.AddMinutes(12), account);
            Send(
                new
                {
                    type = "dependencyPlan",
                    id,
                    uid,
                    main = new
                    {
                        uid,
                        name = mod.name,
                        fileId = file.id,
                        fileName = file.name,
                        file.version,
                        file.date,
                        file.bytes,
                        url = $"https://www.nexusmods.com/{mod.game}/mods/{mod.modId}?tab=files",
                    },
                    requirements = choices,
                    unlisted,
                    queueLimit = DependencyQueueLimit,
                }
            );
        }
        catch
        {
            Err(L("Couldn't check requirements on Nexus. Try again."));
        }
    }

    async Task DependencyFetch(JsonElement p)
    {
        string id = S(p, "value");
        void Err(string error) =>
            Send(
                new
                {
                    type = "dependencyQueued",
                    id,
                    error,
                    count = 0,
                }
            );
        if (
            !DependencyRequestId(id)
            || !activeDependencyPlans.TryGetValue(id, out var plan)
            || plan.expires < DateTimeOffset.UtcNow
            || plan.account != key
        )
        {
            Err(L("The list is out of date. Open the download window again."));
            return;
        }
        var raw = Child(p, "selected");
        if (raw.ValueKind != JsonValueKind.Array || raw.GetArrayLength() > DependencyQueueLimit)
        {
            Err(L("You can add up to {0} files at once.", DependencyQueueLimit));
            return;
        }
        bool includeMain = Child(p, "includeMain").ValueKind == JsonValueKind.True;
        var selected = raw.EnumerateArray()
            .Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() ?? "" : "")
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (
            selected.Any(x => !plan.allowed.ContainsKey(x))
            || selected.Length + (includeMain ? 1 : 0) > DependencyQueueLimit
            || selected.Length == 0 && !includeMain
        )
        {
            Err(L("Check which files are selected."));
            return;
        }
        if (!committingDependencyPlans.Add(id))
        {
            Err(L("The download is already being added."));
            return;
        }
        try
        {
            var queue = new List<QueueChoice>();
            var rejected = new List<string>();
            foreach (var chunk in selected.Chunk(5))
            {
                var results = await Task.WhenAll(
                    chunk.Select(async uid =>
                    {
                        var mod = plan.allowed[uid];
                        try
                        {
                            var picker = await GetFiles(mod);
                            return (
                                choice: PrimaryMain(picker.files) is NexusFile f ? new QueueChoice(mod, f) : null,
                                reason: L("{0}: no main file. Choose a version in the Files tab.", mod.name)
                            );
                        }
                        catch
                        {
                            return (
                                choice: (QueueChoice?)null,
                                reason: L("{0}: Nexus didn't return the file list.", mod.name)
                            );
                        }
                    })
                );
                foreach (var (choice, reason) in results)
                {
                    if (choice is null)
                        rejected.Add(reason);
                    else
                        queue.Add(choice);
                }
            }
            if (includeMain)
            {
                // Renew the proof for the exact originally selected file if the file cache expired.
                var refreshed = await GetFiles(plan.main.mod);
                if (refreshed.files.FirstOrDefault(x => x.id == plan.main.file.id) is NexusFile same)
                    queue.Add(new(plan.main.mod, same));
                else
                    rejected.Add(L("{0}: the selected file is no longer available.", plan.main.mod.name));
            }
            if (plan.account != key)
            {
                Err(L("The Nexus account changed. Open the download window again."));
                return;
            }
            int remaining = DependencyQueueLimit - transfers.Count(QueueActive);
            var accepted = new List<string>();
            var already = new List<string>();
            foreach (var choice in queue)
            {
                if (IsQueued(choice.mod.uid, choice.file.id))
                {
                    already.Add(choice.mod.uid);
                    continue;
                }
                if (remaining <= 0)
                {
                    rejected.Add(L("{0}: the queue is full.", choice.mod.name));
                    continue;
                }
                --remaining;
                accepted.Add(choice.mod.uid);
                if (!args.Contains("--qa-dependencies"))
                    _ = StartBackground(choice.mod.uid, choice.file.id, "", DependencyQueueLimit);
            }
            Send(
                new
                {
                    type = "dependencyQueued",
                    id,
                    count = accepted.Count,
                    queued = accepted,
                    already,
                    rejected,
                    mainUid = plan.main.mod.uid,
                }
            );
        }
        catch
        {
            Err(L("Couldn't prepare the selected files."));
        }
        finally
        {
            committingDependencyPlans.Remove(id);
        }
    }
}
