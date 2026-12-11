using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

static class AppUpdateFeedQa
{
    const string RepoUrl = "https://github.com/Ruslik31/NexusDeck";
    const string Tag = "v1.6.2";
    const string Stem = "NexusDeck-1.6.2-win-x64-";
    const string Setup = Stem + "Setup.exe",
        SetupSha = Stem + "Setup.sha256";
    const string Portable = Stem + "Portable.zip",
        PortableSha = Portable + ".sha256";
    static readonly byte[] Bytes = [0x4d, 0x5a, 0xfe, 0x49, 0x50];
    static readonly string Hash = Convert.ToHexString(SHA256.HashData(Bytes));
    static readonly Version Installed = new(1, 6, 1, 0);

    static string DownloadUrl(string filename) => $"{RepoUrl}/releases/download/{Tag}/{filename}";

    internal static async Task RunAsync()
    {
        int cases = 0;
        void Pass() => cases++;
        async Task<AppUpdateOffer?> Check(string payload, Version? current = null, bool portable = false)
        {
            using var feed = new AppUpdateFeed(
                new Mock(
                    (q, c) =>
                    {
                        Require(
                            q.RequestUri?.AbsoluteUri
                                == "https://api.github.com/repos/Ruslik31/NexusDeck/releases/latest",
                            "exact official endpoint"
                        );
                        return new(HttpStatusCode.OK) { Content = new StringContent(payload) };
                    }
                )
            );
            return await feed.CheckAsync(current ?? Installed, portable, CancellationToken.None);
        }

        string normal = Release([
            Asset(Setup, Bytes.Length, "sha256:" + Hash),
            Asset(Portable, Bytes.Length, "sha256:" + Hash),
        ]);
        var setup = (await Check(normal))!;
        var portable = (await Check(normal, portable: true))!;
        Require(
            setup is { FileName: Setup }
                && portable is { FileName: Portable }
                && setup.Version == new Version(1, 6, 2)
                && setup.ReleaseUrl.AbsoluteUri == RepoUrl + "/releases/tag/" + Tag,
            "separate installer and portable offers"
        );
        Pass();
        Require(await Check(normal, new Version(1, 6, 2, 0)) is null, "already current");
        Require(await Check(normal, new Version(1, 6, 3)) is null, "downgrade");
        Pass();
        Require(
            await Check(Release([Asset(Setup, Bytes.Length, "sha256:" + Hash)], draft: true)) is null
                && await Check(Release([Asset(Setup, Bytes.Length, "sha256:" + Hash)], prerelease: true)) is null
                && await Check(Release([], tag: "v1.6.2-beta", prerelease: false)) is null,
            "stable releases only"
        );
        Pass();
        Require(
            await Check(
                Release(
                    [Asset(Setup, Bytes.Length, "sha256:" + Hash)],
                    releaseUrl: "https://github.com/Someone/NexusDeck/releases/tag/" + Tag
                )
            )
                is null
                && await Check(
                    Release([
                        Asset(
                            Setup,
                            Bytes.Length,
                            "sha256:" + Hash,
                            url: DownloadUrl(Setup).Replace("Ruslik31", "Someone")
                        ),
                    ])
                )
                    is null,
            "reject wrong repository"
        );
        Pass();
        Require(
            await Check(Release([Asset(Portable, Bytes.Length, "sha256:" + Hash)])) is null
                && await Check(Release([Asset(Setup, Bytes.Length, "sha256:" + Hash)]), portable: true) is null,
            "no cross-package offers"
        );
        Pass();
        Require(
            await Check(
                Release([Asset(Setup, Bytes.Length, "sha256:" + Hash), Asset(Setup, Bytes.Length, "sha256:" + Hash)])
            )
                is null
                && await Check(Release([Asset(Setup, 1L << 30, "sha256:" + Hash)])) is null
                && await Check(Release([Asset(Setup, Bytes.Length, "sha256:" + Hash, state: "open")])) is null,
            "reject duplicate, oversize or unuploaded assets"
        );
        Pass();
        var checksum = Encoding.ASCII.GetBytes(Hash.ToLowerInvariant() + "  " + Setup + "\r\n");
        var fallback = (
            await Check(Release([Asset(Setup, Bytes.Length, null), Asset(SetupSha, checksum.Length, null)]))
        )!;
        var portableSha = Encoding.ASCII.GetBytes(Hash + "  " + Portable + "\n");
        var portableFallback = (
            await Check(
                Release([Asset(Portable, Bytes.Length, null), Asset(PortableSha, portableSha.Length, null)]),
                portable: true
            )
        )!;
        Require(
            fallback.ChecksumUrl?.AbsoluteUri == DownloadUrl(SetupSha)
                && portableFallback.ChecksumUrl?.AbsoluteUri == DownloadUrl(PortableSha)
                && await Check(Release([Asset(Setup, Bytes.Length, null)])) is null,
            "exact fallback check files"
        );
        Pass();
        Require(
            await Check(Release([Asset(Setup, Bytes.Length, "sha256:invalid"), Asset(SetupSha, checksum.Length, null)]))
                is null,
            "invalid declared digest cannot fallback"
        );
        Pass();
        using (
            var redir = new AppUpdateFeed(
                new Mock((q, c) => Redirect("https://api.github.com/repos/Someone/NexusDeck/releases/latest"))
            )
        )
            await Reject<HttpRequestException>(() => redir.CheckAsync(Installed, false, CancellationToken.None));
        Pass();
        using (var notFound = new AppUpdateFeed(new Mock((q, c) => new(HttpStatusCode.NotFound))))
            Require(
                await notFound.CheckAsync(Installed, false, CancellationToken.None) is null,
                "missing release not an error"
            );
        Pass();
        using (var giant = new AppUpdateFeed(new Mock((q, c) => Ok(new byte[1024 * 1024 + 1]))))
            await Reject<InvalidDataException>(() => giant.CheckAsync(Installed, false, CancellationToken.None));
        Pass();

        const string testTag = "v1.6.3";
        const string testSetup = "NexusDeck-1.6.3-win-x64-Setup.exe";
        const string testPortable = "NexusDeck-1.6.3-win-x64-Portable.zip";
        string PreviewAssetUrl(string name) => $"{RepoUrl}/releases/download/{testTag}/{name}";
        object[] previewFiles =
        [
            Asset(testSetup, Bytes.Length, "sha256:" + Hash, url: PreviewAssetUrl(testSetup)),
            Asset(testPortable, Bytes.Length, "sha256:" + Hash, url: PreviewAssetUrl(testPortable)),
        ];
        string preview = Release(previewFiles, tag: testTag, prerelease: true);
        async Task<AppUpdateOffer?> CheckPreview(string payload, Version? current = null, bool portable = false)
        {
            using var feed = new AppUpdateFeed(
                new Mock(
                    (q, c) =>
                    {
                        Require(
                            q.RequestUri?.AbsoluteUri
                                == "https://api.github.com/repos/Ruslik31/NexusDeck/releases/tags/v1.6.3",
                            "exact test endpoint"
                        );
                        return new(HttpStatusCode.OK) { Content = new StringContent(payload) };
                    }
                )
            );
            return await feed.CheckAsync(
                current ?? new Version(1, 6, 2),
                portable,
                CancellationToken.None,
                testRelease: true
            );
        }
        Require(
            await Check(preview, new Version(1, 6, 2)) is null
                && (await CheckPreview(preview))?.FileName == testSetup
                && (await CheckPreview(preview, portable: true))?.FileName == testPortable,
            "preview must be opt-in and match package type"
        );
        Pass();
        Require(
            await CheckPreview(Release(previewFiles, tag: testTag, prerelease: true, draft: true)) is null
                && await CheckPreview(Release(previewFiles, tag: testTag)) is null
                && await CheckPreview(Release(previewFiles, tag: "v1.6.4", prerelease: true)) is null
                && await CheckPreview(preview, new Version(1, 6, 3)) is null,
            "exact non-draft newer prerelease only"
        );
        Pass();

        var cdn = "https://release-assets.githubusercontent.com/github-production-release-asset/10/abc";
        using (
            var feed = new AppUpdateFeed(
                new Mock((q, c) => q.RequestUri!.Host == "github.com" ? Redirect(cdn) : Ok(Bytes))
            )
        )
            await DownloadAndVerify(feed, setup);
        Pass();
        using (
            var feed = new AppUpdateFeed(
                new Mock(
                    (q, c) =>
                        Ok(q.RequestUri!.AbsolutePath.EndsWith(".sha256", StringComparison.Ordinal) ? checksum : Bytes)
                )
            )
        )
            await DownloadAndVerify(feed, fallback);
        Pass();
        using (
            var feed = new AppUpdateFeed(
                new Mock(
                    (q, c) =>
                        Ok(
                            q.RequestUri!.AbsolutePath.EndsWith(".sha256", StringComparison.Ordinal)
                                ? portableSha
                                : Bytes
                        )
                )
            )
        )
            await DownloadAndVerify(feed, portableFallback);
        Pass();

        foreach (
            var target in new[]
            {
                "https://github.com/Someone/NexusDeck/releases/download/v1.6.2/" + Setup,
                "https://malicious.test/anything",
                "http://release-assets.githubusercontent.com/github-production-release-asset/10/abc",
                "https://release-assets.githubusercontent.com.example.test/github-production-release-asset/10/abc",
            }
        )
        {
            int requests = 0;
            using var feed = new AppUpdateFeed(
                new Mock(
                    (q, c) =>
                    {
                        requests++;
                        return Redirect(target);
                    }
                )
            );
            await Reject<InvalidDataException>(() => feed.DownloadAsync(setup, CancellationToken.None));
            Require(requests == 1, "untrusted target was not contacted");
        }
        Pass();
        {
            int requests = 0;
            using var feed = new AppUpdateFeed(
                new Mock(
                    (q, c) =>
                    {
                        requests++;
                        return Redirect(cdn);
                    }
                )
            );
            await Reject<InvalidDataException>(() => feed.DownloadAsync(setup, CancellationToken.None));
            Require(requests == 6, "redirect cap");
        }
        Pass();
        using (var feed = new AppUpdateFeed(new Mock((q, c) => Ok(Bytes[..^1]))))
            await Reject<InvalidDataException>(() => feed.DownloadAsync(setup, CancellationToken.None));
        using (var feed = new AppUpdateFeed(new Mock((q, c) => Ok(Bytes[..^1], noLength: true))))
            await Reject<InvalidDataException>(() => feed.DownloadAsync(setup, CancellationToken.None));
        using (var feed = new AppUpdateFeed(new Mock((q, c) => Ok([.. Bytes, 0], noLength: true))))
            await Reject<InvalidDataException>(() => feed.DownloadAsync(setup, CancellationToken.None));
        Pass();
        using (var feed = new AppUpdateFeed(new Mock((q, c) => Ok([.. Bytes[..^1], 0]))))
            await Reject<InvalidDataException>(() => feed.DownloadAsync(setup, CancellationToken.None));
        Pass();
        var wrongChecksum = Encoding.ASCII.GetBytes(Hash + "  " + new string('x', Setup.Length) + "\r\n");
        using (var feed = new AppUpdateFeed(new Mock((q, c) => Ok(wrongChecksum))))
            await Reject<InvalidDataException>(() => feed.DownloadAsync(fallback, CancellationToken.None));
        Pass();
        using (var feed = new AppUpdateFeed(new Mock((q, c) => Ok(Bytes))))
        using (var aborted = new CancellationTokenSource())
        {
            aborted.Cancel();
            await Reject<OperationCanceledException>(() => feed.DownloadAsync(setup, aborted.Token));
        }
        Pass();
        Console.WriteLine($"Update feed QA: {cases}/{cases} groups passed, no external HTTP.");
    }

    static async Task DownloadAndVerify(AppUpdateFeed feed, AppUpdateOffer offer)
    {
        var item = await feed.DownloadAsync(offer, CancellationToken.None);
        try
        {
            Require(
                Path.IsPathFullyQualified(item.Path)
                    && Path.GetFileName(item.Path) == offer.FileName
                    && item.Sha256 == Hash
                    && (await File.ReadAllBytesAsync(item.Path)).SequenceEqual(Bytes)
                    && !File.Exists(Path.Combine(Path.GetDirectoryName(item.Path)!, "payload.part")),
                "verified final bytes and expected filename"
            );
        }
        finally
        {
            File.Delete(item.Path);
            Directory.Delete(Path.GetDirectoryName(item.Path)!, false);
        }
    }

    static string Release(
        object[] assets,
        bool draft = false,
        bool prerelease = false,
        string tag = Tag,
        string? releaseUrl = null
    ) =>
        JsonSerializer.Serialize(
            new
            {
                tag_name = tag,
                draft,
                prerelease,
                html_url = releaseUrl ?? $"{RepoUrl}/releases/tag/{tag}",
                assets,
            }
        );

    static object Asset(string name, long size, string? digest, string? url = null, string state = "uploaded") =>
        new
        {
            name,
            size,
            state,
            digest,
            browser_download_url = url ?? DownloadUrl(name),
        };

    static HttpResponseMessage Ok(byte[] value, bool noLength = false) =>
        new(HttpStatusCode.OK)
        {
            Content = noLength ? new StreamContent(new NoLengthStream(value)) : new ByteArrayContent(value),
        };

    sealed class NoLengthStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    static HttpResponseMessage Redirect(string target)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Redirect);
        response.Headers.Location = new Uri(target);
        return response;
    }

    static async Task Reject<T>(Func<Task> act)
        where T : Exception
    {
        try
        {
            await act();
        }
        catch (T)
        {
            return;
        }
        throw new InvalidOperationException("Accepted input expected to be rejected as " + typeof(T).Name);
    }

    static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    sealed class Mock(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            Require(
                request.Headers.Authorization is null && !request.Headers.Contains("Cookie"),
                "no credentials in updater traffic"
            );
            return Task.FromResult(respond(request, cancellationToken));
        }
    }
}
