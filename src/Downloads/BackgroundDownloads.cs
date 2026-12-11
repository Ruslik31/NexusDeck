using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

sealed partial class Deck
{
    const string ApiRoot = "https://api.nexusmods.com/v1/";
    readonly SemaphoreSlim oneTransfer = new(1, 1);
    readonly DownloadQueue downloads = new();
    IReadOnlyList<Transfer> transfers => downloads.Items;
    bool nativeTesting => args.Contains("--qa-native");

    static bool TryNxm(string text, out Nxm? link, bool requireAuthorization = true) =>
        DownloadRules.TryNxm(text, out link, requireAuthorization);

    static bool CdnAllowed(Uri u) => DownloadRules.CdnAllowed(u);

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
        Send(new { type = "transfers", rows = downloads.Rows() });
        if (CollectionBatchIsActive)
            BroadcastCollectionDownloads();
    }

    void CancelTransfer(string id) => downloads.Cancel(id);

    void OpenTransfersFolder()
    {
        var path = TargetFolder();
        Directory.CreateDirectory(path);
        Open(path);
    }

    static string SafeArchiveName(string raw, string fallback) => DownloadRules.SafeArchiveName(raw, fallback);

    static Task<long> CopyDownload(
        Stream from,
        Stream to,
        long? expected,
        Action<long> report,
        CancellationToken cancel
    ) => CdnDownloader.CopyAsync(from, to, expected, report, cancel);

    Task<(Uri Uri, string? name)> GetOfficialLink(Entry mod, int fileId, Nxm? link, CancellationToken cancel) =>
        cdnDownloader.GetOfficialLinkAsync(mod, fileId, link, cancel);

    Task<HttpResponseMessage> OpenCdn(Uri url, CancellationToken cancel) => cdnDownloader.OpenAsync(url, cancel);

    async Task DownloadFromCdnResponse(
        HttpResponseMessage response,
        Uri uri,
        NexusFile file,
        Transfer job,
        CancellationToken cancel
    )
    {
        await cdnDownloader.SaveAsync(response, uri, file, job, BroadcastDownloads, cancel);
        if (job.CollectionFolder is null)
            Notice(L("Downloaded: {0}", job.Message));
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
        var job = downloads.TryAdd(uid, file, manager, collection?.folder, queueLimit, out var refusal);
        if (job is null)
        {
            Notice(refusal);
            return;
        }
        collection?.attached(job);
        using var registration = (collection?.cancel ?? default).Register(() => job.Cancel.Cancel());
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
