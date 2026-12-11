using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

sealed partial class Deck
{
    const string ApiRoot = "https://api.nexusmods.com/v1/";
    readonly HttpClient cdn = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };
    readonly SemaphoreSlim oneTransfer = new(1, 1);
    readonly List<Transfer> transfers = [];
    bool nativeTesting => args.Contains("--qa-native");

    sealed record Nxm(string game, int mod, int file, string token, long expires);

    sealed class Transfer(string id, string name, string version)
    {
        public string Id { get; } = id;
        public string ModUid { get; init; } = "";
        public int FileId { get; init; }
        public bool Manager { get; init; }
        public string? CollectionFolder { get; init; }
        public string Name { get; } = name;
        public string Version { get; } = version;
        public DateTimeOffset QueuedAt { get; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? CompletedAt { get; set; }
        public string Status { get; set; } = "queued";
        public string Message { get; set; } = "";
        public long Expected { get; set; }
        public long Loaded { get; set; }
        public CancellationTokenSource Cancel { get; } = new();
    }

    static bool TryNxm(string text, out Nxm? link, bool requireAuthorization = true)
    {
        link = null;
        if (
            text.Length > 2048
            || !Uri.TryCreate(text.Trim(), UriKind.Absolute, out var u)
            || u.Scheme != "nxm"
            || !ValidGame(u.Host)
            || u.UserInfo != ""
            || !u.IsDefaultPort
            || u.Fragment != ""
        )
            return false;
        var m = Regex.Match(u.AbsolutePath, @"^/mods/(\d+)/files/(\d+)$");
        if (
            !m.Success
            || !int.TryParse(m.Groups[1].Value, out int mod)
            || !int.TryParse(m.Groups[2].Value, out int file)
            || mod <= 0
            || file <= 0
        )
            return false;
        if (!requireAuthorization && u.Query.Length == 0)
        {
            link = new Nxm(u.Host, mod, file, "", 0);
            return true;
        }
        var parameters = System.Web.HttpUtility.ParseQueryString(u.Query);
        var token = parameters["key"] ?? "";
        if (
            !Regex.IsMatch(token, @"^[A-Za-z0-9_=-]{8,500}$")
            || !long.TryParse(parameters["expires"], out long expires)
            || expires <= DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        )
            return false;
        link = new Nxm(u.Host, mod, file, token, expires);
        return true;
    }

    static bool CdnAllowed(Uri u) =>
        u.Scheme == "https"
        && u.IsDefaultPort
        && u.UserInfo.Length == 0
        && (
            u.Host.EndsWith(".nexusmods.com", StringComparison.OrdinalIgnoreCase)
            || u.Host.EndsWith(".nexus-cdn.com", StringComparison.OrdinalIgnoreCase)
        );

    static string TargetFolder()
    {
        if (DeckStorage.PortableDownloads(AppContext.BaseDirectory) is string portable)
            return portable;
        const string path = @"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders";
        using var folder = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(path);
        var raw = folder?.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string;
        var dir = string.IsNullOrWhiteSpace(raw)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
            : Environment.ExpandEnvironmentVariables(raw);
        return Path.Combine(dir, "NexusDeck Mods");
    }

    void BroadcastDownloads()
    {
        Send(
            new
            {
                type = "transfers",
                rows = transfers
                    .Where(x => x.CollectionFolder is null)
                    .Select(x => new
                    {
                        x.Id,
                        x.Name,
                        x.Version,
                        x.Status,
                        x.Message,
                        x.Expected,
                        x.Loaded,
                        x.QueuedAt,
                        x.CompletedAt,
                        x.Manager,
                        x.ModUid,
                        x.FileId,
                    })
                    .ToArray(),
            }
        );
        if (CollectionBatchIsActive)
            BroadcastCollectionDownloads();
    }

    void CancelTransfer(string id) =>
        transfers.FirstOrDefault(x => x.Id == id && x.Status is ("queued" or "link" or "active"))?.Cancel.Cancel();

    void OpenTransfersFolder()
    {
        var path = TargetFolder();
        Directory.CreateDirectory(path);
        Open(path);
    }

    static string SafeArchiveName(string raw, string fallback)
    {
        raw = raw.Trim(' ', '"', '.');
        if (raw.Length == 0 || raw.Length > 160)
            raw = fallback;
        var safe = new string(
            raw.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' or ' ' ? c : '_').ToArray()
        ).Trim(' ', '.');
        if (safe.Length == 0)
            safe = "NexusMod";
        var first = safe.Split('.')[0].TrimEnd().ToUpperInvariant();
        if (Regex.IsMatch(first, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$"))
            safe = "_" + safe;
        if (
            !new[] { ".zip", ".7z", ".rar", ".fomod", ".gz", ".tar", ".bz2", ".xz" }.Contains(
                Path.GetExtension(safe),
                StringComparer.OrdinalIgnoreCase
            )
        )
            safe += ".bin";
        return safe;
    }

    static async Task<long> CopyDownload(
        Stream from,
        Stream to,
        long? expected,
        Action<long> report,
        CancellationToken cancel
    )
    {
        var buffer = new byte[128 * 1024];
        long total = 0;
        var clock = Stopwatch.StartNew();
        while (true)
        {
            var count = await from.ReadAsync(buffer.AsMemory(), cancel);
            if (count == 0)
                break;
            await to.WriteAsync(buffer.AsMemory(0, count), cancel);
            total += count;
            if (expected.HasValue && total > expected.Value)
                throw new IOException(L("The response is larger than expected."));
            if (clock.ElapsedMilliseconds >= 350)
            {
                report(total);
                clock.Restart();
            }
        }
        if (total == 0 || expected.HasValue && total != expected.Value)
            throw new IOException(L("The file didn't download completely."));
        report(total);
        return total;
    }

    async Task<(Uri Uri, string? name)> GetOfficialLink(Entry mod, int fileId, Nxm? link, CancellationToken cancel)
    {
        string path = $"{ApiRoot}games/{mod.game}/mods/{mod.modId}/files/{fileId}/download_link.json";
        if (link is not null)
            path +=
                "?key="
                + Uri.EscapeDataString(link.token)
                + "&expires="
                + link.expires.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var data = await Request(path, key, null, cancel);
        if (data.ValueKind == JsonValueKind.Array)
            foreach (var mirror in data.EnumerateArray())
                if (Uri.TryCreate(S(mirror, "URI"), UriKind.Absolute, out var uri) && CdnAllowed(uri))
                    return (uri, null);
        throw new InvalidOperationException(L("Nexus didn't provide a file link."));
    }

    async Task<HttpResponseMessage> OpenCdn(Uri url, CancellationToken cancel)
    {
        for (int i = 0; i < 6; i++)
        {
            if (!CdnAllowed(url))
                throw new InvalidOperationException(L("Nexus redirected the download to an unsupported address."));
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd("NexusDeck/1.0.5");
            var response = await cdn.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel);
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                var next = response.Headers.Location;
                response.Dispose();
                if (next is null)
                    break;
                url = next.IsAbsoluteUri ? next : new Uri(url, next);
                continue;
            }
            if (!response.IsSuccessStatusCode)
            {
                var code = (int)response.StatusCode;
                response.Dispose();
                throw new InvalidOperationException(L("The Nexus CDN didn't return the file (HTTP {0}).", code));
            }
            if (response.Content.Headers.ContentType?.MediaType is "text/html" or "application/json")
            {
                response.Dispose();
                throw new InvalidOperationException(L("The server returned a web page instead of an archive."));
            }
            return response;
        }
        throw new InvalidOperationException(L("Couldn't reach the Nexus download server."));
    }

    async Task DownloadFromCdnResponse(
        HttpResponseMessage response,
        Uri uri,
        NexusFile file,
        Transfer job,
        CancellationToken cancel
    )
    {
        string? part = null;
        try
        {
            var size = response.Content.Headers.ContentLength;
            job.Expected = size ?? file.bytes;
            job.Status = "active";
            BroadcastDownloads();
            var dir = job.CollectionFolder ?? TargetFolder();
            Directory.CreateDirectory(dir);
            if (job.CollectionFolder is not null)
                RequireRealCollectionDir(dir);
            part = Path.Combine(dir, "." + job.Id + ".part");
            string fallback = file.name + (file.version.Length > 0 ? " " + file.version : "");
            string name = SafeArchiveName(
                response.Content.Headers.ContentDisposition?.FileNameStar
                    ?? response.Content.Headers.ContentDisposition?.FileName
                    ?? Path.GetFileName(uri.AbsolutePath),
                fallback
            );
            await using (var stream = await response.Content.ReadAsStreamAsync(cancel))
            await using (
                var output = new FileStream(
                    part,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    128 * 1024,
                    true
                )
            )
            {
                await CopyDownload(
                    stream,
                    output,
                    size ?? (file.bytes > 0 ? file.bytes : null),
                    n =>
                    {
                        job.Loaded = n;
                        BroadcastDownloads();
                    },
                    cancel
                );
            }
            string complete = Path.Combine(dir, name);
            for (int suffix = 2; File.Exists(complete); suffix++)
                complete = Path.Combine(
                    dir,
                    $"{Path.GetFileNameWithoutExtension(name)} ({suffix}){Path.GetExtension(name)}"
                );
            File.Move(part, complete);
            part = null;
            job.Status = "complete";
            job.Message = Path.GetFileName(complete);
            if (job.CollectionFolder is null)
                Notice(L("Downloaded: {0}", job.Message));
        }
        finally
        {
            if (part != null)
                try
                {
                    File.Delete(part);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    DeckLog.Warn("Could not remove a partial download", e);
                }
        }
    }

    async Task StartBackground(
        string uid,
        int fileId,
        string rawLink,
        int queueLimit = 8,
        bool manager = false,
        CollectionTransferSpec? collection = null
    )
    {
        if (nativeTesting)
        {
            Send(
                new
                {
                    type = "nativeQa",
                    uid,
                    fileId,
                    linkRequired = rawLink == "",
                }
            );
            return;
        }
        if (!manager && key.Length == 0)
        {
            Notice(L("Add an API key in Settings to download files."));
            return;
        }
        var mod = collection?.mod ?? FindMod(uid);
        var file = collection?.file
            ?? (
                fileCache.TryGetValue(uid, out var known) ? known.data.files.FirstOrDefault(x => x.id == fileId) : null
            );
        if (mod is null || mod.modId <= 0 || !ValidGame(mod.game) || file is null || file.id != fileId)
        {
            Notice(L("Choose a specific file on the mod page first."));
            return;
        }
        Nxm? link = null;
        if (
            rawLink.Length > 0
            && (
                !TryNxm(rawLink, out link)
                || link is null
                || link.game != mod.game
                || link.mod != mod.modId
                || link.file != fileId
            )
        )
        {
            Send(
                new
                {
                    type = "nxmRequired",
                    uid,
                    fileId,
                    message = L("Use a valid NXM link for this exact file. Check the game and version."),
                }
            );
            return;
        }
        if (transfers.Any(t => t.ModUid == uid && t.FileId == fileId && t.Status is "queued" or "link" or "active"))
        {
            Notice(L("This file is already queued."));
            return;
        }
        if (transfers.Count(x => x.Status is "queued" or "link" or "active") >= queueLimit)
        {
            Notice(L("The queue is full. Wait or cancel one of the downloads."));
            return;
        }
        transfers.RemoveAll(x => x.Status == "authorization" && x.Name == file.name);
        var job = new Transfer(Guid.NewGuid().ToString("N"), file.name, file.version)
        {
            Expected = file.bytes,
            ModUid = uid,
            FileId = fileId,
            Manager = manager,
            CollectionFolder = collection?.folder,
        };
        collection?.attached(job);
        using var registration = (collection?.cancel ?? default).Register(() => job.Cancel.Cancel());
        transfers.Insert(0, job);
        if (transfers.Count > 50)
        {
            int prior = transfers.FindLastIndex(t => !QueueActive(t));
            if (prior >= 0)
                transfers.RemoveAt(prior);
        }
        BroadcastDownloads();
        bool entered = false;
        try
        {
            await oneTransfer.WaitAsync(job.Cancel.Token);
            entered = true;
            job.Cancel.CancelAfter(TimeSpan.FromHours(12));
            var cancel = job.Cancel.Token;
            job.Status = "link";
            BroadcastDownloads();
            if (manager)
            {
                await DownloadStandardFree(mod, file, job, cancel, true);
                return;
            }
            if (link is null)
            {
                bool premium = collection?.premium
                    ?? (
                        Child(await Request(ApiRoot + "users/validate.json", key, null, cancel), "is_premium").ValueKind
                        == JsonValueKind.True
                    );
                if (!premium)
                {
                    await DownloadStandardFree(mod, file, job, cancel);
                    return;
                }
            }
            var source = await GetOfficialLink(mod, fileId, link, cancel);
            using var response = await OpenCdn(source.Uri, cancel);
            await DownloadFromCdnResponse(response, source.Uri, file, job, cancel);
        }
        catch (OperationCanceledException)
        {
            job.Status = "cancelled";
            job.Message = L("Download stopped.");
        }
        catch (IOException e) when (collection is not null && IsCollectionDiskFull(e))
        {
            job.Status = "disk";
        }
        catch (NexusQuotaException e) when (collection is not null)
        {
            job.Status = "rate";
            job.Message = e.Message;
        }
        catch (Exception e)
        {
            job.Status = "error";
            job.Message =
                e is HttpRequestException ? L("Couldn't connect to Nexus Mods.")
                : e is IOException ? L("Couldn't save the complete file. Check your drive and try again.")
                : e.Message;
        }
        finally
        {
            if (entered)
                oneTransfer.Release();
            job.CompletedAt = DateTimeOffset.UtcNow;
            if (job.Status == "complete")
                RecordCatalogReceipt(mod, file);
            registration.Dispose();
            job.Cancel.Dispose();
            BroadcastDownloads();
        }
    }
}
