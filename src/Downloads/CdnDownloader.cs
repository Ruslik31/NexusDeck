using System.Diagnostics;
using System.Text.Json;
using static NexusJson;

/// <summary>
/// Downloads an archive from the Nexus CDN: asks the API for the file's link, follows up to 6 redirects that stay
/// on Nexus hosts, and writes the file under a ".part" name until it is complete. Used on the UI thread only.
/// </summary>
sealed class CdnDownloader
{
    const string ApiRoot = "https://api.nexusmods.com/v1/";

    readonly HttpClient cdn;
    readonly NexusApiClient api;
    readonly Func<string> key;
    readonly Func<string> targetFolder;

    /// <param name="handler">Must not follow redirects or keep cookies: each redirect is checked here.</param>
    /// <param name="targetFolder">The downloads folder for files outside a collection.</param>
    public CdnDownloader(HttpMessageHandler handler, NexusApiClient api, Func<string> key, Func<string> targetFolder)
    {
        cdn = new(handler) { Timeout = Timeout.InfiniteTimeSpan };
        this.api = api;
        this.key = key;
        this.targetFolder = targetFolder;
    }

    /// <summary>Copies the stream, reporting progress at most every 350 ms and at the end.</summary>
    /// <exception cref="IOException">The response is empty, larger than expected, or shorter than expected.</exception>
    public static async Task<long> CopyAsync(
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
                throw new IOException(Deck.L("The response is larger than expected."));
            if (clock.ElapsedMilliseconds >= 350)
            {
                report(total);
                clock.Restart();
            }
        }
        if (total == 0 || expected.HasValue && total != expected.Value)
            throw new IOException(Deck.L("The file didn't download completely."));
        report(total);
        return total;
    }

    /// <summary>The first allowed mirror of a file's download link. A premium account needs no
    /// <paramref name="link"/>; otherwise the key and expiry of the nxm link are passed on.</summary>
    public async Task<(Uri Uri, string? name)> GetOfficialLinkAsync(
        Entry mod,
        int fileId,
        Nxm? link,
        CancellationToken cancel
    )
    {
        string path = $"{ApiRoot}games/{mod.game}/mods/{mod.modId}/files/{fileId}/download_link.json";
        if (link is not null)
            path +=
                "?key="
                + Uri.EscapeDataString(link.token)
                + "&expires="
                + link.expires.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var data = await api.RequestAsync(path, key(), null, cancel);
        if (data.ValueKind == JsonValueKind.Array)
            foreach (var mirror in data.EnumerateArray())
                if (Uri.TryCreate(S(mirror, "URI"), UriKind.Absolute, out var uri) && DownloadRules.CdnAllowed(uri))
                    return (uri, null);
        throw new InvalidOperationException(Deck.L("Nexus didn't provide a file link."));
    }

    /// <summary>A successful archive response from <paramref name="url"/>; the caller disposes it.</summary>
    public async Task<HttpResponseMessage> OpenAsync(Uri url, CancellationToken cancel)
    {
        for (int i = 0; i < 6; i++)
        {
            if (!DownloadRules.CdnAllowed(url))
                throw new InvalidOperationException(Deck.L("Nexus redirected the download to an unsupported address."));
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
                throw new InvalidOperationException(Deck.L("The Nexus CDN didn't return the file (HTTP {0}).", code));
            }
            if (response.Content.Headers.ContentType?.MediaType is "text/html" or "application/json")
            {
                response.Dispose();
                throw new InvalidOperationException(Deck.L("The server returned a web page instead of an archive."));
            }
            return response;
        }
        throw new InvalidOperationException(Deck.L("Couldn't reach the Nexus download server."));
    }

    /// <summary>
    /// Saves the archive into the job's collection folder or the downloads folder, under the server's file name
    /// made safe, with " (2)" and so on when that name is taken. Sets the job's progress (calling
    /// <paramref name="changed"/>), then status "complete" and the saved file name as its message.
    /// The partial file is removed when the download fails.
    /// </summary>
    public async Task SaveAsync(
        HttpResponseMessage response,
        Uri uri,
        NexusFile file,
        Transfer job,
        Action changed,
        CancellationToken cancel
    )
    {
        string? part = null;
        try
        {
            var size = response.Content.Headers.ContentLength;
            job.Expected = size ?? file.bytes;
            job.Status = "active";
            changed();
            var dir = job.CollectionFolder ?? targetFolder();
            Directory.CreateDirectory(dir);
            if (job.CollectionFolder is not null)
                DownloadRules.RequireRealFolder(dir);
            part = Path.Combine(dir, "." + job.Id + ".part");
            string fallback = file.name + (file.version.Length > 0 ? " " + file.version : "");
            string name = DownloadRules.SafeArchiveName(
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
                await CopyAsync(
                    stream,
                    output,
                    size ?? (file.bytes > 0 ? file.bytes : null),
                    n =>
                    {
                        job.Loaded = n;
                        changed();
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
}
