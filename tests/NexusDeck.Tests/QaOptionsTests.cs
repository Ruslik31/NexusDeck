public class QaOptionsTests
{
    [Fact]
    public void NoSwitchesIsANormalStart()
    {
        var options = new QaOptions(["nxm://skyrimspecialedition/mods/1/files/2"]);
        Assert.False(options.Testing);
        Assert.False(options.IsolatedProfile);
        Assert.False(options.DemoData);
        Assert.Empty(options.Unknown);
        Assert.False(options.Has("--qa-catalog"));
    }

    [Fact]
    public void SuiteRunsIsolatedOnDemoData()
    {
        var options = new QaOptions(["--qa-catalog"]);
        Assert.True(options.Testing);
        Assert.True(options.IsolatedProfile);
        Assert.True(options.DemoData);
        Assert.True(options.Has("--qa-catalog"));
        Assert.False(options.Has("--qa-sync"));
    }

    [Fact]
    public void VerifyUsesTheRealProfile()
    {
        var options = new QaOptions(["--verify-tracked-mods"]);
        Assert.True(options.Testing);
        Assert.False(options.IsolatedProfile);
        Assert.False(options.DemoData);
    }

    [Fact]
    public void SmokeProbeIsIsolatedButNotDemo()
    {
        var options = new QaOptions(["--qa-storage"]);
        Assert.True(options.IsolatedProfile);
        Assert.False(options.DemoData);
    }

    [Fact]
    public void UpdatePreviewIsNotATestRun()
    {
        var options = new QaOptions(["--test-update-1.6.3"]);
        Assert.False(options.Testing);
        Assert.True(options.Has("--test-update-1.6.3"));
    }

    [Fact]
    public void MistypedSwitchIsReported()
    {
        var options = new QaOptions(["--qa-translation", "--verify-nothing", "--qa-sync"]);
        Assert.Equal(["--qa-translation", "--verify-nothing"], options.Unknown);
        Assert.True(options.Has("--qa-sync"));
    }

    [Fact]
    public void AskingForAnUnlistedSwitchIsABug()
    {
        Assert.Throws<ArgumentException>(() => new QaOptions([]).Has("--qa-typo"));
    }

    [Fact]
    public void WindowsLanguageOverride()
    {
        var options = new QaOptions(["--qa-localization", "--windows-ui=de-DE", "--all-locales"]);
        Assert.Equal("de-DE", options.WindowsUi);
        Assert.True(options.Has("--all-locales"));
        Assert.Empty(options.Unknown);
    }

    [Fact]
    public void UnknownReportNamesTheSwitches()
    {
        var folder = Directory.CreateTempSubdirectory("qa-options-").FullName;
        try
        {
            new QaOptions(["--qa-typo"]).WriteUnknownReport(folder);
            Assert.Contains("--qa-typo", File.ReadAllText(Path.Combine(folder, "qa-error.json")));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
