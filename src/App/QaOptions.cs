using System.Text.Json;

/// <summary>
/// The test and verification switches (--qa*, --verify-*, and their modifiers), parsed once.
/// Every switch the code asks about is listed here; <see cref="Has"/> throws for any other name.
/// A test switch this build doesn't know makes Main write qa-error.json and exit, so a typo or a
/// suite that is only in Debug can't pass as a clean run.
/// </summary>
sealed class QaOptions
{
    /// <summary>Accepted in Release too: the smoke probes installer/Test-*.ps1 run, and the update preview.</summary>
    static readonly string[] Release = ["--qa-storage", "--qa-startup-window", "--test-update-1.6.3"];

    /// <summary>Suites that start on the demo library instead of the user's data.</summary>
    static readonly string[] DemoSuites =
    [
        "--qa",
        "--qa-catalog",
        "--qa-catalog-authors",
        "--qa-catalog-filters",
        "--qa-collections-ui",
        "--qa-deck-links",
        "--qa-deck-translation",
        "--qa-dependencies",
        "--qa-files",
        "--qa-game-order",
        "--qa-layout",
        "--qa-localization",
        "--qa-login",
        "--qa-mod-media",
        "--qa-mod-relations",
        "--qa-native",
        "--qa-native-sections",
        "--qa-nla-media",
        "--qa-section-speed",
        "--qa-storage-ui",
        "--qa-sync",
        "--qa-translation-long",
        "--qa-view-history",
    ];

    /// <summary>Checks against the user's own data or account, and switches that adjust a suite.</summary>
    static readonly string[] Other =
    [
        "--qa-history-import",
        "--verify-catalog-viewer",
        "--verify-entitlement",
        "--verify-refresh",
        "--verify-tracked-games",
        "--verify-tracked-mods",
        "--verify-window-chrome",
        "--all-locales",
        "--translations-first",
    ];

    const string WindowsUiPrefix = "--windows-ui=";

    static readonly HashSet<string> Known = new([.. Release, .. DemoSuites, .. Other], StringComparer.Ordinal);
#if QA
    static readonly HashSet<string> Accepted = Known;
#else
    static readonly HashSet<string> Accepted = new(Release, StringComparer.Ordinal);
#endif

    readonly HashSet<string> flags = new(StringComparer.Ordinal);
    readonly List<string> unknown = [];

    public QaOptions(IEnumerable<string> args)
    {
        foreach (var arg in args)
        {
            if (arg.StartsWith(WindowsUiPrefix, StringComparison.Ordinal))
                WindowsUi = arg[WindowsUiPrefix.Length..];
            else if (!IsSwitch(arg)) { }
            else if (Accepted.Contains(arg))
                flags.Add(arg);
            else
                unknown.Add(arg);
        }
        Testing = flags.Any(IsTestMode);
        IsolatedProfile = flags.Any(f => f.StartsWith("--qa", StringComparison.Ordinal));
        DemoData = DemoSuites.Any(flags.Contains);
    }

    static bool IsSwitch(string arg) =>
        IsTestMode(arg) || Known.Contains(arg) || arg.StartsWith("--test-update-", StringComparison.Ordinal);

    static bool IsTestMode(string arg) =>
        arg.StartsWith("--qa", StringComparison.Ordinal) || arg.StartsWith("--verify-", StringComparison.Ordinal);

    /// <summary>Any --qa* or --verify-* switch: no single-instance lock, a fixed interface language.</summary>
    public bool Testing { get; }

    /// <summary>Any --qa* switch: a throwaway profile instead of the user's data folder.</summary>
    public bool IsolatedProfile { get; }

    /// <summary>A suite that runs on the demo library and must not read or write the user's files.</summary>
    public bool DemoData { get; }

    /// <summary>--windows-ui=xx-YY: the Windows display language a test pretends to have.</summary>
    public string? WindowsUi { get; }

    /// <summary>Test switches this build doesn't know.</summary>
    public IReadOnlyList<string> Unknown => unknown;

    public bool Has(string flag) =>
        Known.Contains(flag)
            ? flags.Contains(flag)
            : throw new ArgumentException($"{flag} is not a known switch; list it in QaOptions.", nameof(flag));

    /// <summary>Writes qa-error.json next to the app so a test runner sees why no report appeared.</summary>
    public void WriteUnknownReport(string folder) =>
        File.WriteAllText(
            Path.Combine(folder, "qa-error.json"),
            JsonSerializer.Serialize(
                new { unknownSwitches = unknown, accepted = Accepted.Order(StringComparer.Ordinal) }
            )
        );
}
