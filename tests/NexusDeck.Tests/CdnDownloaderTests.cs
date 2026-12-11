using System.Net;
using System.Text;
using System.Text.Json;

public sealed class CdnDownloaderTests : IDisposable
{
    readonly string folder = Path.Combine(Path.GetTempPath(), "NexusDeck.Tests", Guid.NewGuid().ToString("N"));

    public CdnDownloaderTests() => Directory.CreateDirectory(folder);

    public void Dispose()
    {
        try
        {
            Directory.Delete(folder, true);
        }
        catch (IOException) { }
    }

    sealed class Fake(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<HttpRequestMessage> Seen = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken c)
        {
            Seen.Add(request);
            return Task.FromResult(answer(request));
        }
    }

    /// <summary>Content with no Content-Length, like a chunked response.</summary>
    sealed class Unsized(byte[] bytes) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            stream.WriteAsync(bytes).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    static HttpResponseMessage Archive(byte[] bytes, string? name = "Mod-1.0.zip")
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        response.Content.Headers.ContentType = new("application/octet-stream");
        if (name is not null)
            response.Content.Headers.ContentDisposition = new("attachment") { FileName = name };
        return response;
    }

    static HttpResponseMessage Redirect(string to) =>
        new(HttpStatusCode.Found) { Headers = { Location = new Uri(to, UriKind.RelativeOrAbsolute) } };

    static readonly Entry Mod = new("1", "Mod", "fallout4", 5);
    static readonly NexusFile File = new(77, "Main file", "1.0", "MAIN", 0, 5, true);

    (CdnDownloader downloader, Fake cdn, Fake api) Make(
        Func<HttpRequestMessage, HttpResponseMessage> cdnAnswer,
        Func<HttpRequestMessage, HttpResponseMessage>? apiAnswer = null
    )
    {
        var cdn = new Fake(cdnAnswer);
        var api = new Fake(
            apiAnswer ?? (_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]") })
        );
        return (
            new CdnDownloader(cdn, new NexusApiClient(api, () => "key", "t"), () => "account", () => folder),
            cdn,
            api
        );
    }

    static Transfer Job(string? collection = null) =>
        new(Guid.NewGuid().ToString("N"), "Main file", "1.0") { CollectionFolder = collection };

    [Fact]
    public async Task OfficialLinkSkipsMirrorsOutsideNexus()
    {
        var mirrors = """[{"URI":"https://evil.example/a.zip"},{"URI":"https://cf-files.nexusmods.com/a.zip"}]""";
        var (downloader, _, api) = Make(
            _ => throw new InvalidOperationException(),
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(mirrors) }
        );
        var link = await downloader.GetOfficialLinkAsync(Mod, 77, new Nxm("fallout4", 5, 77, "tok en", 99), default);
        Assert.Equal("https://cf-files.nexusmods.com/a.zip", link.Uri.ToString());
        var request = Assert.Single(api.Seen);
        Assert.Equal(
            "https://api.nexusmods.com/v1/games/fallout4/mods/5/files/77/download_link.json?key=tok%20en&expires=99",
            request.RequestUri!.AbsoluteUri
        );
        Assert.Equal("account", request.Headers.GetValues("apikey").Single());
    }

    [Fact]
    public async Task NoAllowedMirrorIsAnError()
    {
        var (downloader, _, _) = Make(_ => throw new InvalidOperationException());
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            downloader.GetOfficialLinkAsync(Mod, 77, null, default)
        );
        Assert.Equal("Nexus didn't provide a file link.", error.Message);
    }

    [Fact]
    public async Task RedirectsAreFollowedWithinNexus()
    {
        var (downloader, cdn, _) = Make(r =>
            r.RequestUri!.Host == "a.nexusmods.com" ? Redirect("https://b.nexus-cdn.com/f.zip") : Archive([1])
        );
        using var response = await downloader.OpenAsync(new Uri("https://a.nexusmods.com/f"), default);
        Assert.Equal(2, cdn.Seen.Count);
        Assert.False(cdn.Seen[0].Headers.Contains("apikey"));
    }

    [Fact]
    public async Task RelativeRedirectIsResolved()
    {
        var (downloader, cdn, _) = Make(r => r.RequestUri!.AbsolutePath == "/f" ? Redirect("/g.zip") : Archive([1]));
        using var response = await downloader.OpenAsync(new Uri("https://a.nexusmods.com/f"), default);
        Assert.Equal("https://a.nexusmods.com/g.zip", cdn.Seen[1].RequestUri!.ToString());
    }

    [Fact]
    public async Task RedirectOutsideNexusIsRefused()
    {
        var (downloader, cdn, _) = Make(_ => Redirect("https://evil.example/f.zip"));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            downloader.OpenAsync(new Uri("https://a.nexusmods.com/f"), default)
        );
        Assert.Equal("Nexus redirected the download to an unsupported address.", error.Message);
        Assert.Single(cdn.Seen);
    }

    [Fact]
    public async Task EndlessRedirectsStopAfterSix()
    {
        var (downloader, cdn, _) = Make(_ => Redirect("https://a.nexusmods.com/again"));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            downloader.OpenAsync(new Uri("https://a.nexusmods.com/f"), default)
        );
        Assert.Equal("Couldn't reach the Nexus download server.", error.Message);
        Assert.Equal(6, cdn.Seen.Count);
    }

    [Fact]
    public async Task HttpErrorsAndWebPagesAreRefused()
    {
        var (failing, _, _) = Make(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            failing.OpenAsync(new Uri("https://a.nexusmods.com/f"), default)
        );
        Assert.Equal("The Nexus CDN didn't return the file (HTTP 403).", error.Message);
        var (html, _, _) = Make(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("<html>", Encoding.UTF8, "text/html"),
        });
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            html.OpenAsync(new Uri("https://a.nexusmods.com/f"), default)
        );
    }

    [Fact]
    public async Task ArchiveIsSavedUnderAFreeSafeName()
    {
        System.IO.File.WriteAllText(Path.Combine(folder, "Mod-1.0.zip"), "older");
        var (downloader, _, _) = Make(_ => throw new InvalidOperationException());
        var job = Job();
        var changes = 0;
        using var response = Archive([1, 2, 3, 4, 5]);
        await downloader.SaveAsync(response, new Uri("https://a.nexusmods.com/x"), File, job, () => changes++, default);
        Assert.Equal("complete", job.Status);
        Assert.Equal("Mod-1.0 (2).zip", job.Message);
        Assert.Equal(5, job.Loaded);
        Assert.Equal(5, job.Expected);
        Assert.True(changes >= 2);
        Assert.Equal([1, 2, 3, 4, 5], System.IO.File.ReadAllBytes(Path.Combine(folder, "Mod-1.0 (2).zip")));
        Assert.Empty(Directory.GetFiles(folder, "*.part"));
    }

    [Fact]
    public async Task NameFallsBackToTheFileNameAndVersion()
    {
        var (downloader, _, _) = Make(_ => throw new InvalidOperationException());
        var job = Job();
        using var response = Archive([1, 2, 3, 4, 5], name: null);
        await downloader.SaveAsync(response, new Uri("https://a.nexusmods.com/"), File, job, () => { }, default);
        Assert.Equal("Main file 1.0.bin", job.Message);
    }

    [Fact]
    public async Task CollectionDownloadsGoToTheCollectionFolder()
    {
        var collection = Path.Combine(folder, "collection");
        Directory.CreateDirectory(collection);
        var (downloader, _, _) = Make(_ => throw new InvalidOperationException());
        using var response = Archive([1, 2, 3, 4, 5]);
        await downloader.SaveAsync(
            response,
            new Uri("https://a.nexusmods.com/x"),
            File,
            Job(collection),
            () => { },
            default
        );
        Assert.True(System.IO.File.Exists(Path.Combine(collection, "Mod-1.0.zip")));
    }

    [Fact]
    public async Task OversizedDownloadLeavesNoFiles()
    {
        var (downloader, _, _) = Make(_ => throw new InvalidOperationException());
        var job = Job();
        using var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new Unsized([1, 2, 3, 4, 5, 6, 7]),
        };
        var error = await Assert.ThrowsAsync<IOException>(() =>
            downloader.SaveAsync(response, new Uri("https://a.nexusmods.com/x.zip"), File, job, () => { }, default)
        );
        Assert.Equal("The response is larger than expected.", error.Message);
        Assert.Empty(Directory.GetFiles(folder));
    }

    [Fact]
    public async Task CopyChecksTheLength()
    {
        Assert.Equal(
            3,
            await CdnDownloader.CopyAsync(new MemoryStream([1, 2, 3]), new MemoryStream(), 3, _ => { }, default)
        );
        Assert.Equal(
            3,
            await CdnDownloader.CopyAsync(new MemoryStream([1, 2, 3]), new MemoryStream(), null, _ => { }, default)
        );
        await Assert.ThrowsAsync<IOException>(() =>
            CdnDownloader.CopyAsync(new MemoryStream([1, 2]), new MemoryStream(), 3, _ => { }, default)
        );
        await Assert.ThrowsAsync<IOException>(() =>
            CdnDownloader.CopyAsync(new MemoryStream(), new MemoryStream(), null, _ => { }, default)
        );
    }
}
