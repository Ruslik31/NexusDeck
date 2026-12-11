public class SyncScheduleTests
{
    static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NewInstallIsDueForBoth()
    {
        var sync = new SyncSchedule();
        sync.Load(new SyncOptions(), new SyncTimes());
        Assert.Equal((true, true), sync.Due(Now, false));
        Assert.Equal("idle", sync.HistoryState);
    }

    [Fact]
    public void SavedTimesSetTheNextRuns()
    {
        var sync = new SyncSchedule();
        sync.Load(new SyncOptions(), new SyncTimes(Now, Now));
        Assert.Equal((false, false), sync.Due(Now.AddMinutes(19), false));
        Assert.Equal((true, false), sync.Due(Now.AddMinutes(20), false));
        Assert.Equal((true, true), sync.Due(Now.AddMinutes(30), false));
        Assert.Equal((true, true), sync.Due(Now, true));
    }

    [Fact]
    public void DisabledSyncsAreNeverDueEvenWhenForced()
    {
        var sync = new SyncSchedule();
        sync.Load(new SyncOptions(history: false, mods: false), new SyncTimes());
        Assert.Equal((false, false), sync.Due(Now, true));
    }

    [Fact]
    public void TurningASyncOnMakesItDue()
    {
        var sync = new SyncSchedule();
        sync.Load(new SyncOptions(history: false), new SyncTimes(Now, Now));
        Assert.True(sync.SetPreference("history", "true"));
        Assert.Equal((true, false), sync.Due(Now, false));
        Assert.False(sync.SetPreference("mods", "False"));
        Assert.False(sync.ModsAuto);
        Assert.Equal(new SyncOptions(true, false), sync.Options);
    }

    [Theory]
    [InlineData("other", "true")]
    [InlineData("history", "yes")]
    public void UnknownPreferencesAreIgnored(string name, string value)
    {
        var sync = new SyncSchedule();
        Assert.Null(sync.SetPreference(name, value));
        Assert.Equal(new SyncOptions(), sync.Options);
    }

    [Fact]
    public void AutomaticRunMovesTheScheduleAndRecordsTimes()
    {
        var sync = new SyncSchedule();
        sync.HistoryStarted(Now);
        sync.HistoryRead(Now.AddSeconds(5));
        sync.CheckStarted(Now);
        sync.CheckFinished(Now.AddSeconds(9));
        Assert.Equal("ready", sync.HistoryState);
        Assert.Equal(new SyncTimes(Now.AddSeconds(5), Now.AddSeconds(9)), sync.Times);
        Assert.Equal(Now.AddMinutes(20), sync.NextHistory);
        Assert.Equal(Now.AddMinutes(30), sync.NextCheck);
    }

    [Fact]
    public void FailedCheckIsRetriedAfterTenMinutes()
    {
        var sync = new SyncSchedule();
        sync.CheckStarted(Now);
        sync.Failed(import: true, check: true, Now);
        Assert.Equal(Now.AddMinutes(10), sync.NextCheck);
        Assert.Equal("unavailable", sync.HistoryState);
    }

    [Fact]
    public void FailureKeepsAKnownHistoryState()
    {
        var sync = new SyncSchedule();
        sync.HistoryRead(Now);
        sync.Failed(import: true, check: false, Now);
        Assert.Equal("ready", sync.HistoryState);
        Assert.Equal(DateTimeOffset.MinValue, sync.NextCheck);
    }

    [Fact]
    public void UserImportPostponesBothSyncs()
    {
        var sync = new SyncSchedule();
        sync.ImportedByUser(Now);
        Assert.Equal("ready", sync.HistoryState);
        Assert.Equal(Now, sync.LastImportedAt);
        Assert.Equal((false, false), sync.Due(Now.AddMinutes(19), false));
        sync.Checked(Now.AddMinutes(1));
        Assert.Equal(Now.AddMinutes(31), sync.NextCheck);
    }

    [Fact]
    public void ResetMakesBothDueAndForgetsTimes()
    {
        var sync = new SyncSchedule();
        sync.Load(new SyncOptions(), new SyncTimes(Now, Now));
        sync.HistoryRead(Now);
        sync.Reset();
        Assert.Equal(new SyncTimes(), sync.Times);
        Assert.Equal("idle", sync.HistoryState);
        Assert.Equal((true, true), sync.Due(Now, false));
    }

    static readonly Entry Known = new(
        "101",
        "Original",
        "skyrimspecialedition",
        101,
        updated: "2025-03-07T01:00:00Z",
        downloaded: "2025-03-10T01:00:00Z",
        changed: true
    );

    [Fact]
    public void StaleApiDateCannotOverwriteTheSavedOne() =>
        Assert.Equal(
            (Known.downloaded, true),
            LibraryStore.ChooseRefreshBaseline(Known, "2025-02-01T01:00:00Z", "2025-03-07T01:00:00Z", false)
        );

    [Fact]
    public void NewerApiDateBringsTheServerStatus() =>
        Assert.Equal(
            ("2025-04-01T01:00:00Z", false),
            LibraryStore.ChooseRefreshBaseline(Known, "2025-04-01T01:00:00Z", "2025-04-05T01:00:00Z", false)
        );

    [Fact]
    public void KnownUpdateSurvivesAMissingDate() =>
        Assert.True(LibraryStore.ChooseRefreshBaseline(Known, "", "2025-03-07T01:00:00Z", null).changed);

    [Fact]
    public void StatusIsKeptOnlyForTheSamePublication()
    {
        var current = Known with { changed = false };
        Assert.False(LibraryStore.ChooseRefreshBaseline(current, "", "2025-03-07T01:00:00Z", null).changed);
        Assert.Null(LibraryStore.ChooseRefreshBaseline(current, "", "2025-03-08T01:00:00Z", null).changed);
    }
}
