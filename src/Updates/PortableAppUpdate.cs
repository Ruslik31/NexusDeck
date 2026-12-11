using System.Diagnostics;
using System.IO.Compression;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;

internal static class PortableAppUpdate
{
    const string HelperMode = "--portable-update-helper",
        CleanupMode = "--portable-update-cleanup";
    const string Launcher = "NexusDeck.exe",
        Marker = "NexusDeck.portable",
        Pending = "NexusDeck.update-pending";
    const string StagePrefix = ".nexusdeck-update-";
    const int MaxEntries = 2000;
    const long MaxArchive = 512L * 1024 * 1024,
        MaxEntry = 256L * 1024 * 1024,
        MaxExpanded = 1024L * 1024 * 1024;
    static readonly StringComparer WindowsNames = StringComparer.OrdinalIgnoreCase;
    static readonly Regex Segment = new(@"\A[A-Za-z0-9._ -]+\z", RegexOptions.CultureInvariant);
    static readonly Regex Reserved = new(
        @"\A(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])\z",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase
    );
    static readonly Regex CultureResource = new(
        @"\A[a-z]{2,3}(?:-[a-z]{2,8}){0,2}/[A-Za-z0-9._-]+\.resources\.dll\z",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase
    );
    static readonly Regex RuntimeLibrary = new(
        @"\Aruntimes/(?:win(?:-x86|-x64|-arm64)?)/(?:native|lib/[A-Za-z0-9._-]+)/[A-Za-z0-9._-]+\.dll\z",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase
    );
    static readonly HashSet<string> Required = new(
        [
            Launcher,
            Marker,
            "NexusDeck.dll",
            "NexusDeck.runtimeconfig.json",
            "NexusDeck.deps.json",
            "coreclr.dll",
            "hostfxr.dll",
            "hostpolicy.dll",
            "ui/index.html",
            "ui/locales/available.json",
        ],
        WindowsNames
    );
    static readonly HashSet<string> RootExtras = new(
        [Launcher, Marker, "createdump.exe", "NexusDeck.deps.json", "NexusDeck.runtimeconfig.json", "LICENSE"],
        WindowsNames
    );
    static readonly HashSet<string> Helpers = new(
        ["history.js", "manifest.json", "popup.css", "popup.html", "popup.js", "КАК ИСПОЛЬЗОВАТЬ.txt"],
        WindowsNames
    );
    static readonly HashSet<string> LocaleSet = new(
        [
            "available",
            "ar",
            "cs",
            "de",
            "en",
            "es",
            "fr",
            "it",
            "ja",
            "ko",
            "nl",
            "pl",
            "pt-BR",
            "ru",
            "tr",
            "uk",
            "vi",
            "zh-CN",
            "zh-TW",
        ],
        WindowsNames
    );
    static readonly HashSet<string> UiTypes = new(
        [".html", ".js", ".css", ".png", ".ico", ".svg", ".webp", ".woff2"],
        WindowsNames
    );

    // Fail closed on an interrupted replacement instead of launching a partially updated app.
    internal static bool IsApplicationUpdateBlocked(string applicationDirectory) =>
        File.Exists(Path.Combine(applicationDirectory, Pending))
        || Directory.Exists(Path.Combine(applicationDirectory, Pending));

    internal static async Task PrepareAndStartAsync(
        string verifiedZip,
        string applicationDirectory,
        int processId,
        CancellationToken cancel,
        string? expectedSha256 = null
    )
    {
        cancel.ThrowIfCancellationRequested();
        using var parent = Process.GetCurrentProcess();
        var root = Root(applicationDirectory);
        if (
            processId != parent.Id
            || !Same(parent.MainModule?.FileName, Path.Combine(root, Launcher))
            || !Same(AppContext.BaseDirectory, root)
        )
            throw new InvalidOperationException("The update target is not the running portable installation.");
        ValidateInstallation(root);
        if (IsApplicationUpdateBlocked(root))
            throw new IOException("An earlier portable update requires recovery.");
        var token = Guid.NewGuid().ToString("N");
        var stage = Inside(root, StagePrefix + token);
        Process? helper = null;
        var handedOff = false;
        var stageCreated = false;
        try
        {
            CreatePrivateStage(root, stage);
            stageCreated = true;
            var payload = Inside(stage, "payload");
            Directory.CreateDirectory(payload);
            using (var zip = new FileStream(verifiedZip, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (zip.Length <= 0 || zip.Length > MaxArchive)
                    throw new InvalidDataException("Invalid portable ZIP size.");
                if (expectedSha256 is not null)
                {
                    if (
                        !Regex.IsMatch(expectedSha256, @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant)
                        || !CryptographicOperations.FixedTimeEquals(
                            await SHA256.HashDataAsync(zip, cancel),
                            Convert.FromHexString(expectedSha256)
                        )
                    )
                        throw new InvalidDataException("The portable ZIP checksum has changed.");
                    zip.Position = 0;
                }
                await Task.Run(() => Extract(zip, payload, cancel), cancel);
            }
            ValidateInstallation(payload);
            if (ReadVersion(Path.Combine(payload, Launcher)) <= ReadVersion(Path.Combine(root, Launcher)))
                throw new InvalidDataException("The portable package is not newer than this installation.");
            // Any cancellation after handoff would strand the helper; do not throw after observing readiness.
            cancel.ThrowIfCancellationRequested();
            var start = new ProcessStartInfo(Path.Combine(payload, Launcher))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = payload,
            };
            foreach (
                var argument in new[]
                {
                    HelperMode,
                    token,
                    processId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    parent
                        .StartTime.ToUniversalTime()
                        .Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture),
                }
            )
                start.ArgumentList.Add(argument);
            helper = Process.Start(start) ?? throw new IOException("Could not start the portable update helper.");
            var wait = Stopwatch.StartNew();
            do
            {
                if (File.Exists(Inside(stage, "ready")))
                {
                    handedOff = true;
                    return;
                }
                if (helper.HasExited)
                    throw new IOException("The portable update helper refused the package or target.");
                await Task.Delay(100, cancel);
            } while (wait.Elapsed < TimeSpan.FromSeconds(15));
            throw new IOException("The portable update helper did not become ready.");
        }
        finally
        {
            if (!handedOff)
            {
                // At this point the caller is still running and no replacement may have started.
                try
                {
                    if (helper is not null && !helper.HasExited)
                    {
                        helper.Kill();
                        helper.WaitForExit(3000);
                    }
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
                if (stageCreated && (helper is null || helper.HasExited))
                    TryCleanStage(root, token, requireCompleted: false);
            }
            helper?.Dispose();
        }
    }

    internal static bool TryRunHelper(string[] args)
    {
        if (args.Length == 4 && args[0] == CleanupMode)
        {
            try
            {
                var cleanupRoot = Root(AppContext.BaseDirectory);
                ValidateInstallation(cleanupRoot);
                if (
                    Guid.TryParseExact(args[1], "N", out _)
                    && int.TryParse(args[2], out var pid)
                    && long.TryParse(args[3], out var started)
                )
                {
                    using var process = ExistingProcess(pid);
                    if (
                        process is not null
                        && process.StartTime.ToUniversalTime().Ticks == started
                        && !process.WaitForExit(6000)
                    )
                        return false;
                    TryCleanStage(cleanupRoot, args[1], requireCompleted: true);
                }
            }
            catch (Exception e)
                when (e
                        is IOException
                            or UnauthorizedAccessException
                            or InvalidOperationException
                            or ArgumentException
                            or System.ComponentModel.Win32Exception
                ) { }
            return false;
        }
        if (args.Length == 0 || args[0] != HelperMode)
            return false;
        string? root = null,
            stage = null;
        var statusCreated = false;
        var completed = false;
        var mayRestart = false;
        try
        {
            if (
                args.Length != 4
                || !Guid.TryParseExact(args[1], "N", out _)
                || !int.TryParse(args[2], out var pid)
                || !long.TryParse(args[3], out var started)
            )
                return true;
            var token = args[1];
            var payload = Root(AppContext.BaseDirectory);
            var stageInfo = Directory.GetParent(payload);
            if (
                stageInfo?.Parent is null
                || !WindowsNames.Equals(Path.GetFileName(payload), "payload")
                || stageInfo.Name != StagePrefix + token
            )
                return true;
            root = Root(stageInfo.Parent.FullName);
            stage = Inside(root, StagePrefix + token);
            if (!Same(stage, stageInfo.FullName) || !Same(Environment.ProcessPath, Path.Combine(payload, Launcher)))
                return true;
            ValidateInstallation(root);
            ValidateInstallation(payload);
            // A bad argument must not acquire permission to edit an unrelated folder or a reused PID.
            using var parent = ExistingProcess(pid);
            if (
                parent is null
                || parent.StartTime.ToUniversalTime().Ticks != started
                || !Same(parent.MainModule?.FileName, Inside(root, Launcher))
                || ReadVersion(Path.Combine(payload, Launcher)) <= ReadVersion(Path.Combine(root, Launcher))
            )
                return true;
            if (IsApplicationUpdateBlocked(root))
                return true;
            WriteExclusive(Inside(stage, "ready"), token);
            if (!parent.WaitForExit(120000))
                return true;
            using (var gate = DeckInstance.Start(portableApplication: root))
            {
                if (gate is null)
                    throw new IOException("Portable Nexus Deck was already restarted.");
                ValidateInstallation(root);
                var pending = Inside(root, Pending);
                WriteExclusive(pending, token);
                statusCreated = true;
                Apply(root, stage);
                File.Delete(pending);
                statusCreated = false;
                completed = true;
                mayRestart = true;
            }
        }
        catch (RolledBackUpdateException ex)
        {
            if (stage is not null)
                TryLog(stage, ex);
            try
            {
                if (statusCreated && root is not null && stage is not null)
                    File.Delete(Inside(root, Pending));
                statusCreated = false;
                mayRestart = true;
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                if (stage is not null)
                    TryLog(stage, cleanup);
            }
        }
        catch (Exception e)
        {
            if (stage is not null)
                TryLog(stage, e);
        }
        if (root is not null && stage is not null && mayRestart)
        {
            try
            {
                var start = new ProcessStartInfo(Inside(root, Launcher))
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = root,
                };
                if (completed && args.Length >= 2)
                {
                    WriteExclusive(Inside(stage, "completed"), args[1]);
                    using var current = Process.GetCurrentProcess();
                    foreach (
                        var argument in new[]
                        {
                            CleanupMode,
                            args[1],
                            current.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                            current
                                .StartTime.ToUniversalTime()
                                .Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        }
                    )
                        start.ArgumentList.Add(argument);
                }
                using var reopened = Process.Start(start);
            }
            catch (Exception e)
            {
                TryLog(stage, e);
            }
        }
        return true;
    }

    static void ValidateInstallation(string root)
    {
        CheckPath(root, true);
        CheckPath(Inside(root, Launcher), false);
        var marker = Inside(root, Marker);
        CheckPath(marker, false);
        var data = new FileInfo(marker);
        if (data.Length > 64 || File.ReadAllText(marker).Trim() != "Nexus Deck portable")
            throw new IOException("No valid Nexus Deck portable marker was found.");
    }

    static Version ReadVersion(string path)
    {
        var raw = FileVersionInfo.GetVersionInfo(path).ProductVersion?.Split('+', 2)[0] ?? "";
        if (!Version.TryParse(raw, out var version) || version.Build < 0)
            throw new InvalidDataException("Invalid portable executable version.");
        return version;
    }

    static string Root(string path)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (
            !Path.IsPathFullyQualified(root)
            || WindowsNames.Equals(root, Path.GetPathRoot(root))
            || root.StartsWith(@"\\", StringComparison.Ordinal)
        )
            throw new IOException("The portable updater requires a local application subfolder.");
        return root;
    }

    static bool Same(string? left, string right) =>
        left is not null
        && WindowsNames.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(right))
        );

    static string Inside(string root, string relative)
    {
        var full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("A portable update path escapes its folder.");
        return full;
    }

    static void CheckPath(string path, bool directory, bool missingOk = false)
    {
        // Check all parents as well, including pre-existing junctions under the portable folder.
        var parts = new Stack<string>();
        for (var current = Path.GetFullPath(path); current is not null; current = Path.GetDirectoryName(current))
            parts.Push(current);
        while (parts.TryPop(out var part))
        {
            FileAttributes a;
            try
            {
                a = File.GetAttributes(part);
            }
            catch (FileNotFoundException) when (missingOk)
            {
                return;
            }
            catch (DirectoryNotFoundException) when (missingOk)
            {
                return;
            }
            if ((a & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Links are not supported in portable update paths.");
            if (((a & FileAttributes.Directory) != 0) != (parts.Count > 0 || directory))
                throw new IOException("A portable update path is occupied by a different kind of file or folder.");
        }
    }

    static bool ValidName(string relative)
    {
        if (
            relative.Length is 0 or > 220
            || relative.Contains('\\')
            || relative.Contains(':')
            || relative.StartsWith('/')
        )
            return false;
        var parts = relative.Split('/');
        foreach (var s in parts)
        {
            if (
                s.Length is 0 or > 120
                || s is "." or ".."
                || s.EndsWith('.')
                || s.EndsWith(' ')
                || Reserved.IsMatch(s.Split('.')[0].TrimEnd())
                || (!Segment.IsMatch(s) && !(parts.Length == 2 && parts[0] == "browser-helper" && Helpers.Contains(s)))
            )
                return false;
        }
        if (parts.Length == 1)
            return RootExtras.Contains(relative) || relative.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
        if (parts.Length == 2 && WindowsNames.Equals(parts[0], "browser-helper"))
            return Helpers.Contains(parts[1]);
        if (parts.Length == 3 && WindowsNames.Equals(parts[0], "ui") && WindowsNames.Equals(parts[1], "locales"))
            return WindowsNames.Equals(Path.GetExtension(parts[2]), ".json")
                && LocaleSet.Contains(Path.GetFileNameWithoutExtension(parts[2]));
        if (WindowsNames.Equals(parts[0], "ui"))
            return UiTypes.Contains(Path.GetExtension(relative));
        return CultureResource.IsMatch(relative) || RuntimeLibrary.IsMatch(relative);
    }

    static List<(ZipArchiveEntry entry, string name)> ValidateArchive(ZipArchive zip)
    {
        if (zip.Entries.Count is 0 or > MaxEntries)
            throw new InvalidDataException("Invalid number of portable ZIP entries.");
        var seen = new HashSet<string>(WindowsNames);
        var dirs = new Dictionary<string, string>(WindowsNames);
        var selected = new List<(ZipArchiveEntry, string)>();
        long total = 0;
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName;
            var attrs = entry.ExternalAttributes;
            var posix = (attrs >> 16) & 0xf000;
            if (
                !ValidName(name)
                || !seen.Add(name)
                || (attrs & (int)(FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0
                || posix is not (0 or 0x8000)
                || entry.Length < 0
                || entry.Length > MaxEntry
                || (total += entry.Length) > MaxExpanded
            )
                throw new InvalidDataException("The portable ZIP contains an unexpected, duplicate or unsafe entry.");
            var slash = name.LastIndexOf('/');
            while (slash >= 0)
            {
                var dir = name[..slash];
                if (dirs.TryGetValue(dir, out var existing) && !string.Equals(existing, dir, StringComparison.Ordinal))
                    throw new InvalidDataException("The portable ZIP has ambiguous folder names.");
                dirs.TryAdd(dir, dir);
                slash = dir.LastIndexOf('/');
            }
            selected.Add((entry, name));
        }
        if (!Required.IsSubsetOf(seen) || dirs.Keys.Any(seen.Contains))
            throw new InvalidDataException("The portable ZIP is missing required files or has conflicting paths.");
        return selected;
    }

    static void Extract(Stream zipStream, string payload, CancellationToken cancel)
    {
        using var zip = new ZipArchive(zipStream, ZipArchiveMode.Read, leaveOpen: true);
        var selected = ValidateArchive(zip);
        var buffer = new byte[128 * 1024];
        foreach (var (entry, name) in selected)
        {
            cancel.ThrowIfCancellationRequested();
            var file = Inside(payload, name);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            using var source = entry.Open();
            using var dest = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            long copied = 0;
            for (int n; (n = source.Read(buffer, 0, buffer.Length)) > 0; )
            {
                cancel.ThrowIfCancellationRequested();
                if ((copied += n) > entry.Length)
                    throw new InvalidDataException("Unexpected file size in the portable ZIP.");
                dest.Write(buffer, 0, n);
            }
            if (copied != entry.Length)
                throw new InvalidDataException("Incomplete portable ZIP entry.");
        }
    }

    static void CreatePrivateStage(string root, string stage)
    {
        CheckPath(root, true);
        if (Directory.Exists(stage) || File.Exists(stage))
            throw new IOException("The update temporary folder already exists.");
        using var who = WindowsIdentity.GetCurrent();
        var user = who.User ?? throw new UnauthorizedAccessException();
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(true, false);
        acl.AddAccessRule(
            new FileSystemAccessRule(
                user,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow
            )
        );
        new DirectoryInfo(stage).Create(acl);
        CheckPath(stage, true);
    }

    static void WriteExclusive(string path, string content)
    {
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        file.Write(Encoding.UTF8.GetBytes(content));
        file.Flush(flushToDisk: true);
    }

    static Process? ExistingProcess(int pid)
    {
        try
        {
            return Process.GetProcessById(pid);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    static List<string> WalkSafe(string root)
    {
        CheckPath(root, true);
        var files = new List<string>();
        var folders = new Stack<string>();
        folders.Push(root);
        while (folders.TryPop(out var folder))
        {
            foreach (var child in Directory.EnumerateFileSystemEntries(folder))
            {
                var a = File.GetAttributes(child);
                if ((a & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("The portable package contains an unexpected link.");
                if ((a & FileAttributes.Directory) != 0)
                    folders.Push(child);
                else
                    files.Add(Path.GetRelativePath(root, child).Replace('\\', '/'));
            }
        }
        return files;
    }

    static bool SameContents(string source, string target)
    {
        using var have = File.OpenRead(target);
        using var next = File.OpenRead(source);
        return have.Length == next.Length && SHA256.HashData(have).AsSpan().SequenceEqual(SHA256.HashData(next));
    }

    sealed record Change(string source, string target, string backup, bool existed);

    sealed class RolledBackUpdateException(Exception cause)
        : IOException("The portable update could not be completed. All changed program files were restored.", cause);

    static void Apply(string root, string stage)
    {
        var payload = Inside(stage, "payload");
        var incoming = Inside(stage, "incoming");
        var backup = Inside(stage, "backup");
        Directory.CreateDirectory(incoming);
        Directory.CreateDirectory(backup);
        var changes = new List<Change>();
        var createdFolders = new List<string>();
        var attempted = new List<Change>();
        try
        {
            var files = WalkSafe(payload);
            if (files.Count > MaxEntries || files.Any(n => !ValidName(n)) || !Required.IsSubsetOf(files))
                throw new InvalidDataException("Invalid staged portable files.");
            foreach (
                var name in files
                    .Where(n => !WindowsNames.Equals(n, Marker))
                    .OrderBy(n => WindowsNames.Equals(n, Launcher))
            )
            {
                var target = Inside(root, name);
                CheckPath(target, false, missingOk: true);
                var bundleFile = Inside(payload, name);
                bool exists = File.Exists(target);
                if (exists && SameContents(bundleFile, target))
                    continue;
                var source = Inside(incoming, name);
                var saved = Inside(backup, name);
                Directory.CreateDirectory(Path.GetDirectoryName(source)!);
                Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
                File.Copy(bundleFile, source);
                changes.Add(new(source, target, saved, exists));
            }
            foreach (var change in changes)
            {
                var dir = Path.GetDirectoryName(change.target)!;
                if (!Directory.Exists(dir))
                {
                    var missing = new Stack<string>();
                    for (var parent = dir; !Directory.Exists(parent); parent = Path.GetDirectoryName(parent)!)
                        missing.Push(parent);
                    while (missing.TryPop(out var folder))
                    {
                        CheckPath(folder, true, missingOk: true);
                        Directory.CreateDirectory(folder);
                        createdFolders.Add(folder);
                    }
                }
                CheckPath(change.target, false, missingOk: !change.existed);
                if (change.existed != File.Exists(change.target))
                    throw new IOException("The portable folder changed during the update.");
                attempted.Add(change);
                if (change.existed)
                    File.Replace(change.source, change.target, change.backup, ignoreMetadataErrors: false);
                else
                    File.Move(change.source, change.target);
            }
        }
        catch (Exception ex)
        {
            var restoreErrors = new List<Exception>();
            foreach (var c in attempted.AsEnumerable().Reverse())
            {
                try
                {
                    CheckPath(c.target, false, missingOk: true);
                    if (File.Exists(c.backup))
                        File.Move(c.backup, c.target, overwrite: true);
                    else if (!c.existed && !File.Exists(c.source) && File.Exists(c.target))
                        File.Delete(c.target);
                    else if (c.existed && !File.Exists(c.target))
                        throw new IOException("The original program file could not be restored.");
                }
                catch (Exception e)
                {
                    restoreErrors.Add(e);
                }
            }
            foreach (var dir in createdFolders.AsEnumerable().Reverse())
            {
                try
                {
                    if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                        Directory.Delete(dir);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            if (restoreErrors.Count > 0)
                throw new AggregateException(
                    "The portable update requires manual recovery. Do not remove the update folder.",
                    new[] { ex }.Concat(restoreErrors)
                );
            throw new RolledBackUpdateException(ex);
        }
    }

    static void TryCleanStage(string root, string token, bool requireCompleted)
    {
        if (!Guid.TryParseExact(token, "N", out _))
            return;
        try
        {
            var stage = Inside(root, StagePrefix + token);
            if (!Directory.Exists(stage))
                return;
            WalkSafe(stage);
            if (requireCompleted)
            {
                var marker = Inside(stage, "completed");
                if (!File.Exists(marker) || new FileInfo(marker).Length != 32 || File.ReadAllText(marker) != token)
                    return;
            }
            // Explicit local subtree check, and no recursion through filesystem reparse points.
            Directory.Delete(stage, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { }
    }

    static void TryLog(string stage, Exception e)
    {
        try
        {
            CheckPath(stage, true);
            WriteExclusive(Inside(stage, "error.txt"), e.ToString());
        }
        catch (Exception err) when (err is IOException or UnauthorizedAccessException) { }
    }
}
