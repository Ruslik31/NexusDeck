using System.Net;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

// Only this feed creates offers; the UI receives metadata, never a configurable URL.
sealed class AppUpdateOffer(
    Version version,
    string fileName,
    Uri releaseUrl,
    Uri downloadUrl,
    long size,
    string? sha256,
    Uri? checksumUrl,
    long checksumSize
)
{
    internal Version Version { get; } = version;
    internal string FileName { get; } = fileName;
    internal Uri ReleaseUrl { get; } = releaseUrl;
    internal Uri DownloadUrl { get; } = downloadUrl;
    internal long Size { get; } = size;
    internal string? Sha256 { get; } = sha256;
    internal Uri? ChecksumUrl { get; } = checksumUrl;
    internal long ChecksumSize { get; } = checksumSize;
}

sealed class AppUpdateFeed : IDisposable
{
    const string Repo = "/Ruslik31/NexusDeck";
    static readonly Uri Latest = new("https://api.github.com/repos" + Repo + "/releases/latest");
    const string TestTag = "v1.6.3";
    static readonly Uri TestRelease = new("https://api.github.com/repos" + Repo + "/releases/tags/" + TestTag);
    static readonly Regex TagSyntax = new(
        @"\Av(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking
    );
    static readonly Regex ShaSyntax = new(
        @"\A[0-9a-fA-F]{64}\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking
    );
    const int MetadataLimit = 1024 * 1024,
        ChecksumLimit = 4096,
        MaxRedirects = 5;
    const long MaxDownloadSize = 512L * 1024 * 1024;
    readonly HttpClient http;

    internal AppUpdateFeed()
        : this(
            new HttpClientHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.None,
                UseCookies = false,
                UseDefaultCredentials = false,
            }
        ) { }

    internal AppUpdateFeed(HttpMessageHandler handler)
    {
        http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public void Dispose() => http.Dispose();

    internal async Task<AppUpdateOffer?> CheckAsync(
        Version current,
        bool portable,
        CancellationToken cancel,
        bool testRelease = false
    )
    {
        ArgumentNullException.ThrowIfNull(current);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        deadline.CancelAfter(TimeSpan.FromSeconds(25));
        using var request = new HttpRequestMessage(HttpMethod.Get, testRelease ? TestRelease : Latest);
        request.Headers.UserAgent.ParseAdd("NexusDeck-Updater/1.0");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token)
            .ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        RequireOk(response); // API requests never follow redirects, including repository transfers.
        byte[] raw = await ReadLimitedAsync(response, MetadataLimit, null, deadline.Token).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(raw, new JsonDocumentOptions { MaxDepth = 32 });
        return ParseOffer(doc.RootElement, current, portable, testRelease);
    }

    static AppUpdateOffer? ParseOffer(JsonElement release, Version current, bool portable, bool testRelease)
    {
        if (
            release.ValueKind != JsonValueKind.Object
            || !release.TryGetProperty("draft", out var draft)
            || draft.ValueKind != JsonValueKind.False
            || !release.TryGetProperty("prerelease", out var pre)
            || pre.ValueKind != (testRelease ? JsonValueKind.True : JsonValueKind.False)
        )
            return null;
        string? tag = StringOf(release, "tag_name");
        if (testRelease && tag != TestTag)
            return null;
        if (tag is null || tag.Length > 30 || !TagSyntax.IsMatch(tag) || !Version.TryParse(tag[1..], out var version))
            return null;
        var normalizedCurrent = new Version(
            current.Major,
            current.Minor,
            Math.Max(0, current.Build),
            Math.Max(0, current.Revision)
        );
        if (new Version(version.Major, version.Minor, version.Build, 0) <= normalizedCurrent)
            return null;
        var releaseUrl = new Uri("https://github.com" + Repo + "/releases/tag/" + tag);
        if (
            !SameCanonical(StringOf(release, "html_url"), releaseUrl)
            || !release.TryGetProperty("assets", out var assets)
            || assets.ValueKind != JsonValueKind.Array
        )
            return null;

        var prefix = "NexusDeck-" + version.ToString(3) + "-win-x64-";
        var fileName = prefix + (portable ? "Portable.zip" : "Setup.exe");
        var checksumName = portable ? fileName + ".sha256" : prefix + "Setup.sha256";
        Uri assetUrl = AssetUrl(tag, fileName);
        if (!TryAsset(assets, fileName, assetUrl, MaxDownloadSize, out var file, out var size))
            return null;

        if (file.TryGetProperty("digest", out var digest) && digest.ValueKind != JsonValueKind.Null)
        {
            if (digest.ValueKind != JsonValueKind.String)
                return null;
            var value = digest.GetString()!;
            if (
                value.Length != 71
                || !value.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                || !ShaSyntax.IsMatch(value[7..])
            )
                return null; // A present but invalid digest may not silently opt out of verification.
            return new AppUpdateOffer(version, fileName, releaseUrl, assetUrl, size, value[7..], null, 0);
        }

        Uri checksumUrl = AssetUrl(tag, checksumName);
        if (!TryAsset(assets, checksumName, checksumUrl, ChecksumLimit, out _, out var checksumSize))
            return null;
        return new AppUpdateOffer(version, fileName, releaseUrl, assetUrl, size, null, checksumUrl, checksumSize);
    }

    static string? StringOf(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static Uri AssetUrl(string tag, string filename) =>
        new("https://github.com" + Repo + "/releases/download/" + tag + "/" + filename);

    static bool SameCanonical(string? raw, Uri expected) =>
        string.Equals(raw, expected.AbsoluteUri, StringComparison.OrdinalIgnoreCase);

    static bool TryAsset(JsonElement assets, string name, Uri url, long maxSize, out JsonElement item, out long size)
    {
        item = default;
        size = 0;
        bool found = false;
        foreach (var asset in assets.EnumerateArray())
        {
            if (
                asset.ValueKind != JsonValueKind.Object
                || !string.Equals(StringOf(asset, "name"), name, StringComparison.Ordinal)
            )
                continue;
            if (
                found
                || StringOf(asset, "state") != "uploaded"
                || !SameCanonical(StringOf(asset, "browser_download_url"), url)
                || !asset.TryGetProperty("size", out var value)
                || value.ValueKind != JsonValueKind.Number
                || !value.TryGetInt64(out size)
                || size <= 0
                || size > maxSize
            )
                return false;
            item = asset;
            found = true;
        }
        return found;
    }

    internal async Task<(string Path, string Sha256)> DownloadAsync(AppUpdateOffer offer, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(offer);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        deadline.CancelAfter(TimeSpan.FromMinutes(15));
        var token = deadline.Token;
        token.ThrowIfCancellationRequested();

        string? verifiedHash = offer.Sha256;
        if (verifiedHash is null)
        {
            if (offer.ChecksumUrl is null || offer.ChecksumSize is <= 0 or > ChecksumLimit)
                throw new InvalidDataException("Release checksum is unavailable.");
            using var checksum = await FetchAssetAsync(offer.ChecksumUrl, token).ConfigureAwait(false);
            byte[] raw = await ReadLimitedAsync(checksum, ChecksumLimit, offer.ChecksumSize, token)
                .ConfigureAwait(false);
            // The release builder emits one GNU sha256sum-style line and no BOM.
            if (raw.Any(b => b > 127))
                throw new InvalidDataException("Invalid release checksum format.");
            string line = Encoding.ASCII.GetString(raw);
            if (line.EndsWith("\r\n", StringComparison.Ordinal))
                line = line[..^2];
            else if (line.EndsWith('\n'))
                line = line[..^1];
            if (
                line.Length < 66
                || !ShaSyntax.IsMatch(line[..64])
                || (line[64..66] is not ("  " or " *"))
                || !string.Equals(line[66..], offer.FileName, StringComparison.Ordinal)
            )
                throw new InvalidDataException("Release checksum does not match the advertised filename.");
            verifiedHash = line[..64];
        }

        if (
            !ShaSyntax.IsMatch(verifiedHash)
            || offer.Size is <= 0 or > MaxDownloadSize
            || !string.Equals(offer.FileName, Path.GetFileName(offer.FileName), StringComparison.Ordinal)
        )
            throw new InvalidDataException("Invalid release asset metadata.");

        using var response = await FetchAssetAsync(offer.DownloadUrl, token).ConfigureAwait(false);
        ValidateLength(response, offer.Size, offer.Size);
        var directory = CreatePrivateFolder();
        var staged = Path.Combine(directory, "payload.part");
        var final = Path.Combine(directory, offer.FileName);
        try
        {
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var incoming = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
            await using (
                var output = new FileStream(
                    staged,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    65536,
                    FileOptions.Asynchronous | FileOptions.SequentialScan
                )
            )
            {
                var buffer = new byte[65536];
                long total = 0;
                for (int n; (n = await incoming.ReadAsync(buffer, token).ConfigureAwait(false)) != 0; )
                {
                    total += n;
                    if (total > offer.Size)
                        throw new InvalidDataException("Release download exceeds its advertised size.");
                    hasher.AppendData(buffer.AsSpan(0, n));
                    await output.WriteAsync(buffer.AsMemory(0, n), token).ConfigureAwait(false);
                }
                if (total != offer.Size)
                    throw new InvalidDataException("Release download is incomplete.");
            }

            var actual = hasher.GetHashAndReset();
            if (!CryptographicOperations.FixedTimeEquals(actual, Convert.FromHexString(verifiedHash)))
                throw new InvalidDataException("Release download failed SHA-256 verification.");
            token.ThrowIfCancellationRequested();
            File.Move(staged, final, overwrite: false);
            return (final, Convert.ToHexString(actual));
        }
        catch
        {
            try
            {
                File.Delete(staged);
                Directory.Delete(directory, recursive: false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    static string CreatePrivateFolder()
    {
        // Use the per-user location rather than following an arbitrary shared TEMP setting.
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!Path.IsPathFullyQualified(local))
            throw new IOException("Per-user storage is unavailable.");
        var path = Path.Combine(local, "NexusDeck-Update-" + Guid.NewGuid().ToString("N"));
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User ?? throw new UnauthorizedAccessException("Could not identify current Windows user.");
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        acl.AddAccessRule(
            new FileSystemAccessRule(
                sid,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow
            )
        );
        var dir = new DirectoryInfo(path);
        dir.Create(acl);
        if ((dir.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Update folder is not a regular directory.");
        return dir.FullName;
    }

    async Task<HttpResponseMessage> FetchAssetAsync(Uri expected, CancellationToken cancel)
    {
        Uri url = expected;
        for (int i = 0; i <= MaxRedirects; i++)
        {
            if (!AllowedAssetUri(url, expected))
                throw new InvalidDataException("Unexpected release asset host or path.");
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd("NexusDeck-Updater/1.0");
            using var abort = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            abort.CancelAfter(TimeSpan.FromSeconds(25));
            var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, abort.Token)
                .ConfigureAwait(false);
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                using (response)
                {
                    if (
                        i == MaxRedirects
                        || response.Headers.Location is not Uri location
                        || !Uri.TryCreate(url, location, out var target)
                    )
                        throw new InvalidDataException("Too many or malformed release download redirects.");
                    url = target;
                }
                continue;
            }
            try
            {
                RequireOk(response);
                return response;
            }
            catch
            {
                response.Dispose();
                throw;
            }
        }
        throw new InvalidDataException("Too many release download redirects.");
    }

    static bool AllowedAssetUri(Uri target, Uri expected)
    {
        if (
            !target.IsAbsoluteUri
            || target.Scheme != Uri.UriSchemeHttps
            || !target.IsDefaultPort
            || target.UserInfo.Length != 0
            || target.Fragment.Length != 0
            || target.AbsoluteUri.Contains('\\')
        )
            return false;
        if (target.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
            return target.Query.Length == 0
                && target.AbsolutePath.Equals(expected.AbsolutePath, StringComparison.OrdinalIgnoreCase);
        return (target.Host is "release-assets.githubusercontent.com" or "objects.githubusercontent.com")
            && (
                target.AbsolutePath.StartsWith("/github-production-release-asset-", StringComparison.Ordinal)
                || target.AbsolutePath.StartsWith("/github-production-release-asset/", StringComparison.Ordinal)
            );
    }

    static void RequireOk(HttpResponseMessage response)
    {
        if (response.StatusCode != HttpStatusCode.OK)
            throw new HttpRequestException(
                $"GitHub returned HTTP {(int)response.StatusCode}.",
                null,
                response.StatusCode
            );
    }

    static void ValidateLength(HttpResponseMessage response, long max, long? expected)
    {
        if (
            response.Content.Headers.ContentEncoding.Count != 0
            || response.Content.Headers.ContentRange is not null
            || (
                response.Content.Headers.ContentLength is long length
                && (length <= 0 || length > max || (expected.HasValue && length != expected.Value))
            )
        )
            throw new InvalidDataException("Unexpected GitHub response length or encoding.");
    }

    static async Task<byte[]> ReadLimitedAsync(
        HttpResponseMessage response,
        int max,
        long? expected,
        CancellationToken cancel
    )
    {
        ValidateLength(response, max, expected);
        await using var stream = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        for (int n; (n = await stream.ReadAsync(buffer, cancel).ConfigureAwait(false)) != 0; )
        {
            if (output.Length + n > max || (expected.HasValue && output.Length + n > expected.Value))
                throw new InvalidDataException("GitHub response exceeds the expected size.");
            output.Write(buffer, 0, n);
        }
        if (expected.HasValue && output.Length != expected.Value)
            throw new InvalidDataException("Incomplete verification response.");
        return output.ToArray();
    }
}
