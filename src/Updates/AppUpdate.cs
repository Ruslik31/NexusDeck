using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Win32;

internal enum AppUpdateMode
{
    Manual,
    Installed,
    Portable,
}

internal static class AppUpdatePolicy
{
    internal const string RegistryKey = @"Software\Nexus Deck";

    internal static AppUpdateMode Detect(string application, string? registeredPath)
    {
        if (DeckStorage.PortableDownloads(application) is not null)
            return AppUpdateMode.Portable;
        if (string.IsNullOrWhiteSpace(registeredPath))
            return AppUpdateMode.Manual;
        try
        {
            static string PathKey(string p) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
            return string.Equals(PathKey(application), PathKey(registeredPath), StringComparison.OrdinalIgnoreCase)
                ? AppUpdateMode.Installed
                : AppUpdateMode.Manual;
        }
        catch (ArgumentException)
        {
            return AppUpdateMode.Manual;
        }
    }

    internal static bool MayApply(bool busy, bool synchronizing, bool sessionOpen, bool transferActive) =>
        !busy && !synchronizing && !sessionOpen && !transferActive;

    internal static void StartVerifiedSetup(string file, string sha256, string application, string locale)
    {
        if (
            !Path.IsPathFullyQualified(file)
            || !file.EndsWith("-win-x64-Setup.exe", StringComparison.Ordinal)
            || sha256.Length != 64
            || !Path.IsPathFullyQualified(application)
        )
            throw new InvalidDataException();
        using var read = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(read), Convert.FromHexString(sha256)))
            throw new InvalidDataException();
        var start = new ProcessStartInfo(file)
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(file)!,
        };
        // Keep the installed destination (including a non-default directory).
        foreach (
            var flag in new[]
            {
                "/SP-",
                "/SILENT",
                "/NOCANCEL",
                "/NORESTART",
                "/DECKUPDATE",
                "/LANG=" + (locale == "ru" ? "russian" : "english"),
                "/DIR=" + Path.TrimEndingDirectorySeparator(application),
            }
        )
            start.ArgumentList.Add(flag);
        using var installer = Process.Start(start) ?? throw new InvalidOperationException();
    }
}

sealed partial class Deck
{
    bool TestAppUpdate => args.Contains("--test-update-1.6.3", StringComparer.Ordinal);
    const string LastAppUpdateCheck = "app-update-check.json";
    readonly AppUpdateFeed appUpdateFeed = new();
    readonly CancellationTokenSource appUpdateLifetime = new();
    readonly Version appUpdateVersion = Version.Parse(AppVersion);
    AppUpdateOffer? appUpdateOffer;
    bool appUpdateChecking,
        appUpdateManual,
        appUpdateAutoStarted,
        appUpdateShuttingDown;
    (string Path, string Sha256)? pendingSetup;

    internal Action? TakeSetupLaunch()
    {
        if (pendingSetup is not { } item)
            return null;
        pendingSetup = null;
        var folder = AppContext.BaseDirectory;
        var locale = InterfaceCulture.Name;
        return () => AppUpdatePolicy.StartVerifiedSetup(item.Path, item.Sha256, folder, locale);
    }

    AppUpdateMode CurrentAppUpdateMode()
    {
        try
        {
            using var registration = Registry.CurrentUser.OpenSubKey(AppUpdatePolicy.RegistryKey);
            return AppUpdatePolicy.Detect(
                AppContext.BaseDirectory,
                registration?.GetValue("InstallLocation") as string
            );
        }
        catch (System.Security.SecurityException)
        {
            return AppUpdatePolicy.Detect(AppContext.BaseDirectory, null);
        }
    }

    void SendAppUpdateState() => Send(new { type = "appUpdate", version = appUpdateOffer?.Version.ToString(3) });

    void StartAppUpdateAutoCheck()
    {
        SendAppUpdateState();
        // A test run is explicitly requested and checks only on demand.
        if (appUpdateAutoStarted || TestAppUpdate)
            return;
        appUpdateAutoStarted = true;
        var timer = new System.Windows.Forms.Timer { Interval = 1_800_000 };
        timer.Tick += (_, _) => _ = CheckAppUpdateInBackground();
        FormClosed += (_, _) =>
        {
            timer.Dispose();
            appUpdateLifetime.Cancel();
            appUpdateFeed.Dispose();
        };
        timer.Start();
        _ = CheckAppUpdateInBackground();
    }

    async Task CheckAppUpdateInBackground()
    {
        var cancel = appUpdateLifetime.Token;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(7), cancel);
            var last = Read(LastAppUpdateCheck, DateTimeOffset.MinValue);
            if (last <= DateTimeOffset.UtcNow && DateTimeOffset.UtcNow - last < TimeSpan.FromHours(12))
                return;
            if (appUpdateManual || appUpdateChecking)
                return;
            try
            {
                Save(LastAppUpdateCheck, DateTimeOffset.UtcNow);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            await CheckAppUpdateAsync(cancel);
        }
        catch (Exception e)
            when (e
                    is IOException
                        or HttpRequestException
                        or InvalidOperationException
                        or OperationCanceledException
                        or System.Text.Json.JsonException
                        or FormatException
                        or UnauthorizedAccessException
            ) { }
    }

    async Task CheckAppUpdateAsync(CancellationToken cancel)
    {
        if (appUpdateChecking)
            return;
        appUpdateChecking = true;
        try
        {
            appUpdateOffer = await appUpdateFeed.CheckAsync(
                appUpdateVersion,
                CurrentAppUpdateMode() == AppUpdateMode.Portable,
                cancel,
                testRelease: TestAppUpdate
            );
            if (!IsDisposed)
                SendAppUpdateState();
        }
        finally
        {
            appUpdateChecking = false;
        }
    }

    bool CanApplyAppUpdate() =>
        AppUpdatePolicy.MayApply(busy, autoSyncRunning, session is not null, transfers.Any(QueueActive));

    static void DiscardVerifiedPackage(string path)
    {
        try
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(path));
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (
                folder is null
                || !string.Equals(Path.GetDirectoryName(folder), local, StringComparison.OrdinalIgnoreCase)
                || !System.Text.RegularExpressions.Regex.IsMatch(
                    Path.GetFileName(folder),
                    @"\ANexusDeck-Update-[0-9a-f]{32}\z"
                )
                || (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0
            )
                return;
            File.Delete(path);
            Directory.Delete(folder, false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    async Task ShowAppUpdateAsync()
    {
        if (appUpdateManual || appUpdateShuttingDown)
            return;
        if (appUpdateChecking)
        {
            Notice(L("Checking for Nexus Deck updates…"));
            return;
        }
        appUpdateManual = true;
        var lifetime = appUpdateLifetime.Token;
        try
        {
            if (appUpdateOffer is null)
            {
                Notice(L("Checking for Nexus Deck updates…"));
                await CheckAppUpdateAsync(lifetime);
            }
            if (IsDisposed)
                return;
            if (appUpdateOffer is not { } offer)
            {
                Notice(L("You have the latest version of Nexus Deck ({0}).", AppVersion));
                return;
            }
            var mode = CurrentAppUpdateMode();
            string title = L("Nexus Deck update");
            var available = L("Version {0} is available.", offer.Version.ToString(3));
            if (mode == AppUpdateMode.Manual)
            {
                if (
                    MessageBox.Show(
                        this,
                        available + "\n\n" + L("Open the release page?"),
                        title,
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Information
                    ) == DialogResult.Yes
                )
                    Open(offer.ReleaseUrl.AbsoluteUri);
                return;
            }
            if (!CanApplyAppUpdate())
            {
                Notice(L("Finish your downloads and close the sign-in window first."));
                return;
            }
            var question =
                mode == AppUpdateMode.Portable
                    ? L("Download the ZIP, update the app files, and restart?")
                    : L("Download the update and restart Nexus Deck?");
            if (
                MessageBox.Show(
                    this,
                    available + "\n\n" + question,
                    title,
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question
                ) != DialogResult.Yes
            )
                return;
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
            using var progress = new Form
            {
                Text = title,
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                ClientSize = new(430, 115),
                MinimizeBox = false,
                MaximizeBox = false,
                ShowInTaskbar = false,
                BackColor = BackColor,
                ForeColor = Color.Gainsboro,
            };
            var bar = new ProgressBar
            {
                Style = ProgressBarStyle.Marquee,
                MarqueeAnimationSpeed = 28,
                Width = 395,
                Height = 15,
                Location = new Point(16, 44),
            };
            var caption = new Label
            {
                Text = L("Downloading and verifying the update…"),
                AutoSize = true,
                Location = new Point(16, 14),
            };
            var stop = new Button
            {
                Text = L("Cancel"),
                AutoSize = true,
                Location = new Point(16, 76),
                FlatStyle = FlatStyle.Flat,
            };
            string? discardablePackage = null;
            bool finished = false;
            progress.FormClosed += (_, _) =>
            {
                if (!finished)
                    cancel.Cancel();
            };
            stop.Click += (_, _) =>
            {
                if (!finished)
                    cancel.Cancel();
            };
            progress.Controls.AddRange([caption, bar, stop]);
            progress.CancelButton = stop;
            ApplyDarkCaption(progress);
            progress.Show(this);
            try
            {
                var package = await appUpdateFeed.DownloadAsync(offer, cancel.Token);
                discardablePackage = package.Path;
                cancel.Token.ThrowIfCancellationRequested();
                if (IsDisposed)
                    return;
                if (!CanApplyAppUpdate())
                {
                    Notice(L("Finish your downloads and close the sign-in window first."));
                    return;
                }
                appUpdateShuttingDown = true; // No new commands should begin while handing off to the updater.
                if (mode == AppUpdateMode.Portable)
                    await PortableAppUpdate.PrepareAndStartAsync(
                        package.Path,
                        AppContext.BaseDirectory,
                        Environment.ProcessId,
                        cancel.Token,
                        expectedSha256: package.Sha256
                    );
                else
                {
                    pendingSetup = package;
                    discardablePackage = null;
                }
                finished = true;
                progress.Close();
                Close();
            }
            finally
            {
                finished = true;
                if (!progress.IsDisposed)
                    progress.Close();
                if (discardablePackage is not null)
                    DiscardVerifiedPackage(discardablePackage);
            }
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed)
                Notice(L("Update canceled."));
        }
        catch (Exception e)
            when (e
                    is IOException
                        or HttpRequestException
                        or InvalidOperationException
                        or UnauthorizedAccessException
                        or System.Text.Json.JsonException
                        or FormatException
                        or System.ComponentModel.Win32Exception
                        or TimeoutException
            )
        {
            if (!IsDisposed)
                Notice(L("Could not update Nexus Deck. You can download the new release from GitHub."));
        }
        finally
        {
            appUpdateManual = false;
            if (!IsDisposed)
                appUpdateShuttingDown = false;
        }
    }
}
