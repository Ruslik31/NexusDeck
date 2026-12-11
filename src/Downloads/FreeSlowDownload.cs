using System.Diagnostics;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

sealed partial class Deck
{
    const string InstantScript = "instant-download.js";
    const string SlowScript = "slow-download.js";

    // Called as "(script)(args)": drop a trailing ';' a formatter may add.
    string LoadInstantScript() =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ui", InstantScript)).TrimEnd().TrimEnd(';');

    string LoadSlowScript() => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ui", SlowScript));

    sealed record InstantResult(string? status, string? url, int? code, string? message);

    static bool IsNexusFilePage(Uri url, Entry mod, int fileId)
    {
        if (url.Scheme != "https" || url.Host != "www.nexusmods.com" || !url.IsDefaultPort || url.UserInfo.Length != 0)
            return false;
        string raw = url.AbsolutePath.TrimEnd('/');
        if (raw != $"/{mod.game}/mods/{mod.modId}" && raw != $"/games/{mod.game}/mods/{mod.modId}")
            return false;
        return System.Web.HttpUtility.ParseQueryString(url.Query)["file_id"] == fileId.ToString();
    }

    async Task DownloadStandardFree(
        Entry mod,
        NexusFile file,
        Transfer job,
        CancellationToken cancel,
        bool manager = false
    )
    {
        int fileId = file.id;
        string gameId = "";
        try
        {
            if (!manager)
                gameId = await ResolveGameId(mod, cancel);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { }
        var dir = manager ? "" : job.CollectionFolder ?? TargetFolder();
        if (!manager)
        {
            Directory.CreateDirectory(dir);
            if (job.CollectionFolder is not null)
                RequireRealCollectionDir(dir);
        }
        var temp = manager ? "" : Path.Combine(dir, "." + job.Id + ".part");
        WebView2? hidden = new()
        {
            Bounds = new Rectangle(0, 0, Math.Max(900, ClientSize.Width), Math.Max(650, ClientSize.Height)),
        };
        CoreWebView2DownloadOperation? operation = null;
        var finished = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool domReady = false,
            allowedClick = false,
            clicked = false,
            started = false,
            linkResolved = false,
            directWebDownload = false;
        int navGen = 0,
            instantTriedGen = -1;
        void DisposeHidden()
        {
            if (hidden is null)
                return;
            Controls.Remove(hidden);
            hidden.Dispose();
            hidden = null;
        }
        try
        {
            Controls.Add(hidden);
            hidden.SendToBack();
            var env = await CoreWebView2Environment
                .CreateAsync(null, ProfileAt("nexus-session"))
                .WaitAsync(TimeSpan.FromSeconds(15), cancel);
            await hidden.EnsureCoreWebView2Async(env).WaitAsync(TimeSpan.FromSeconds(15), cancel);
            var web = hidden.CoreWebView2;
            web.Settings.IsWebMessageEnabled = false;
            web.Settings.AreHostObjectsAllowed = false;
            web.Settings.AreDevToolsEnabled = false;
            web.Settings.AreDefaultContextMenusEnabled = false;
            web.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            web.NewWindowRequested += (_, e) => e.Handled = true;
            if (manager)
                web.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
            web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.Image);
            web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.Media);
            web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.Font);
            web.WebResourceRequested += (_, e) =>
            {
                if (
                    Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var ru)
                    && (
                        ru.Host.Equals("challenges.cloudflare.com", StringComparison.OrdinalIgnoreCase)
                        || ru.Host.EndsWith(".cloudflare.com", StringComparison.OrdinalIgnoreCase)
                    )
                )
                    return;
                e.Response = env.CreateWebResourceResponse(Stream.Null, 404, "Blocked", "");
            };
            web.NavigationStarting += (_, e) =>
            {
                navGen++;
                domReady = false;
                allowedClick = false;
                if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var next) || !CdnAllowed(next))
                {
                    e.Cancel = true;
                    if (!started && !linkResolved)
                        finished.TrySetException(
                            new InvalidOperationException(
                                L("Nexus requires sign-in. Open Import History and sign in to Nexus inside Deck.")
                            )
                        );
                }
            };
            web.DOMContentLoaded += (_, _) =>
            {
                domReady = true;
            };
            web.NavigationCompleted += (_, e) =>
            {
                domReady = true;
                allowedClick = e.IsSuccess && e.HttpStatusCode is >= 200 and < 400;
                if (!allowedClick && !clicked && !started && !linkResolved)
                    finished.TrySetException(
                        new InvalidOperationException(
                            L("Nexus didn't open the page in Deck. Check your sign-in through Import History.")
                        )
                    );
            };
            web.DownloadStarting += (_, e) =>
            {
                e.Handled = true;
                if (
                    manager
                    || !(clicked || directWebDownload)
                    || started
                    || !Uri.TryCreate(e.DownloadOperation.Uri, UriKind.Absolute, out var u)
                    || !CdnAllowed(u)
                )
                {
                    e.Cancel = true;
                    return;
                }
                started = true;
                operation = e.DownloadOperation;
                string name = SafeArchiveName(
                    Path.GetFileName(e.ResultFilePath),
                    job.Name + (job.Version.Length > 0 ? " " + job.Version : "")
                );
                e.ResultFilePath = temp;
                job.Status = "active";
                job.Message = directWebDownload ? L("Direct Nexus download") : L("Standard Nexus download");
                if (operation.TotalBytesToReceive is ulong total && total <= long.MaxValue)
                    job.Expected = (long)total;
                BroadcastDownloads();
                operation.BytesReceivedChanged += (_, _) =>
                {
                    job.Loaded = operation.BytesReceived;
                    if (!IsDisposed)
                        BroadcastDownloads();
                };
                void Report()
                {
                    if (operation.State == CoreWebView2DownloadState.Completed)
                        finished.TrySetResult(name);
                    if (operation.State == CoreWebView2DownloadState.Interrupted)
                        finished.TrySetException(
                            new InvalidOperationException(
                                L("Nexus stopped the download: {0}.", operation.InterruptReason)
                            )
                        );
                }
                operation.StateChanged += (_, _) => Report();
                Report();
            };
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            budget.CancelAfter(TimeSpan.FromSeconds(manager ? 18 : 50));
            web.Navigate(
                $"https://www.nexusmods.com/{mod.game}/mods/{mod.modId}?tab=files&file_id={fileId}"
                    + (manager ? "&nmm=1" : "")
            );
            var instantScript = LoadInstantScript();
            var slowScript = manager ? "" : LoadSlowScript();
            job.Message = L("Getting a direct link in the background…");
            BroadcastDownloads();
            Uri? directUri = null;
            Stopwatch? challengeWatch = null;
            while (directUri is null && !started && !finished.Task.IsCompleted)
            {
                await Task.Delay(80, budget.Token);
                if (!domReady || !Uri.TryCreate(web.Source, UriKind.Absolute, out var page))
                    continue;
                if (page.Host == "users.nexusmods.com")
                    throw new InvalidOperationException(
                        L("Sign in to Nexus through Import History. Your Firefox sign-in doesn't carry over to Deck.")
                    );
                if (!IsNexusFilePage(page, mod, fileId))
                    continue;
                if (instantTriedGen != navGen)
                {
                    int currentGen = navGen;
                    InstantResult? instant = null;
                    try
                    {
                        var expr =
                            $"({instantScript})({fileId}, {JsonSerializer.Serialize(gameId)}{(manager ? ", true" : "")})";
                        var raw = await web.CallDevToolsProtocolMethodAsync(
                                "Runtime.evaluate",
                                JsonSerializer.Serialize(
                                    new
                                    {
                                        expression = expr,
                                        awaitPromise = true,
                                        returnByValue = true,
                                    }
                                )
                            )
                            .WaitAsync(budget.Token);
                        using var doc = JsonDocument.Parse(raw);
                        if (
                            !doc.RootElement.TryGetProperty("exceptionDetails", out _)
                            && doc.RootElement.TryGetProperty("result", out var resEl)
                            && resEl.TryGetProperty("value", out var valEl)
                        )
                            instant = valEl.Deserialize<InstantResult>(json);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception e)
                    {
                        DeckLog.Warn("Instant download check failed", e);
                    }
                    if (currentGen != navGen)
                        continue;
                    if (instant?.status == "login")
                        throw new InvalidOperationException(
                            L("Nexus requires sign-in. Open Import History and try again.")
                        );
                    if (instant?.status == "challenge")
                    {
                        challengeWatch ??= Stopwatch.StartNew();
                        if (challengeWatch.Elapsed > TimeSpan.FromSeconds(8))
                            throw new InvalidOperationException(
                                L("Nexus requested browser verification. Open Import History and try again.")
                            );
                        await Task.Delay(350, budget.Token);
                        continue;
                    }
                    challengeWatch = null;
                    if (manager)
                    {
                        if (
                            instant is { status: "ok", url: { } raw }
                            && TryNxm(raw, out var nxm, false)
                            && nxm is not null
                            && string.Equals(nxm.game, mod.game, StringComparison.OrdinalIgnoreCase)
                            && nxm.mod == mod.modId
                            && nxm.file == fileId
                        )
                        {
                            try
                            {
                                Open(raw);
                            }
                            catch (System.ComponentModel.Win32Exception)
                            {
                                throw new InvalidOperationException(L("Set a default app for NXM links in Windows."));
                            }
                            job.Status = "handedOff";
                            job.Message = L("The link was sent to the mod manager.");
                            Notice(job.Message);
                            return;
                        }
                        await Task.Delay(350, budget.Token);
                        continue;
                    }
                    if (
                        instant?.status == "ok"
                        && Uri.TryCreate(instant.url, UriKind.Absolute, out var candidate)
                        && CdnAllowed(candidate)
                    )
                    {
                        directUri = candidate;
                        linkResolved = true;
                        break;
                    }
                    if (instant?.status == "http_error" && instant.code is 401 or 403)
                        throw new InvalidOperationException(
                            L(
                                "Nexus rejected the link request (HTTP {0}). Open Import History and try again.",
                                instant.code
                            )
                        );
                    if (instant?.status == "http_error" && instant.code == 429)
                        throw new InvalidOperationException(
                            L("Nexus is temporarily rate-limiting requests (HTTP 429). Try again later.")
                        );
                    instantTriedGen = currentGen;
                }
                if (instantTriedGen == navGen && allowedClick && !clicked)
                {
                    // Fallback to the regular page Slow button if GenerateDownloadUrl did not return a link.
                    clicked = true;
                    var state = await web.ExecuteScriptAsync(slowScript).WaitAsync(budget.Token);
                    if (state == "\"challenge\"" || state == "\"login\"")
                        throw new InvalidOperationException(
                            L("Nexus requires sign-in or verification. Open Import History and try again.")
                        );
                    clicked = state is "\"clicked\"" or "\"already\"";
                    if (clicked)
                    {
                        job.Message = L("Using Slow Download as a fallback. Waiting for the standard Nexus timer.");
                        BroadcastDownloads();
                    }
                }
            }
            if (directUri is not null)
            {
                HttpResponseMessage? cdnResponse = null;
                try
                {
                    cdnResponse = await OpenCdn(directUri, cancel);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    cdnResponse?.Dispose();
                    cdnResponse = null;
                }
                if (cdnResponse is not null)
                {
                    using (cdnResponse)
                    {
                        DisposeHidden();
                        await DownloadFromCdnResponse(cdnResponse, directUri, file, job, cancel);
                        return;
                    }
                }
                directWebDownload = true;
                job.Message = L("Direct Nexus download");
                BroadcastDownloads();
                web.Navigate(directUri.AbsoluteUri);
            }
            var filename = await finished.Task.WaitAsync(started ? cancel : budget.Token);
            if (!File.Exists(temp) || new FileInfo(temp).Length <= 0)
                throw new IOException(L("The downloaded file is empty."));
            string path = Path.Combine(dir, filename);
            for (int suffix = 2; File.Exists(path); suffix++)
                path = Path.Combine(
                    dir,
                    $"{Path.GetFileNameWithoutExtension(filename)} ({suffix}){Path.GetExtension(filename)}"
                );
            File.Move(temp, path);
            job.Status = "complete";
            job.Message = Path.GetFileName(path);
            if (job.CollectionFolder is null)
                Notice(L("Downloaded: {0}", job.Message));
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            if (manager)
                throw new InvalidOperationException(
                    L("Nexus did not provide a manager link. Open the selected file on Nexus Mods.")
                );
            throw new InvalidOperationException(
                L("Nexus didn't start the download. Sign in through Import History if needed, or use an NXM link.")
            );
        }
        finally
        {
            if (operation?.State == CoreWebView2DownloadState.InProgress)
                operation.Cancel();
            DisposeHidden();
            if (!manager && File.Exists(temp))
                try
                {
                    File.Delete(temp);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    DeckLog.Warn("Could not remove a temporary download", e);
                }
        }
    }
}
