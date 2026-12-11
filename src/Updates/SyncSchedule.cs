/// <summary>Which automatic syncs are on (sync-preferences.json).</summary>
sealed record SyncOptions(bool history = true, bool mods = true);

/// <summary>When history was last imported and mods last checked (sync-times.json).</summary>
sealed record SyncTimes(DateTimeOffset? history = null, DateTimeOffset? mods = null);

/// <summary>
/// When Deck imports the download history (every 20 minutes) and checks mods for updates (every 30 minutes,
/// 10 minutes after a failure). Deck runs the syncs and saves the options and times; this class decides when.
/// </summary>
sealed class SyncSchedule
{
    public static readonly TimeSpan HistoryInterval = TimeSpan.FromMinutes(20);
    public static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(10);

    public bool HistoryAuto { get; private set; } = true;
    public bool ModsAuto { get; private set; } = true;
    public DateTimeOffset? LastImportedAt { get; private set; }
    public DateTimeOffset? LastCheckedAt { get; private set; }
    public DateTimeOffset NextHistory { get; private set; }
    public DateTimeOffset NextCheck { get; private set; }

    /// <summary>"idle" until the first history read, then "ready" or "unavailable".</summary>
    public string HistoryState { get; private set; } = "idle";

    public SyncOptions Options => new(HistoryAuto, ModsAuto);
    public SyncTimes Times => new(LastImportedAt, LastCheckedAt);

    public void Load(SyncOptions options, SyncTimes times)
    {
        HistoryAuto = options.history;
        ModsAuto = options.mods;
        LastImportedAt = times.history;
        LastCheckedAt = times.mods;
        NextHistory = LastImportedAt?.Add(HistoryInterval) ?? DateTimeOffset.MinValue;
        NextCheck = LastCheckedAt?.Add(CheckInterval) ?? DateTimeOffset.MinValue;
    }

    /// <summary>Forgets the times (account changed): both syncs are due.</summary>
    public void Reset()
    {
        NextHistory = NextCheck = DateTimeOffset.MinValue;
        LastImportedAt = LastCheckedAt = null;
        HistoryState = "idle";
    }

    /// <summary>
    /// Turns the "history" or "mods" sync on or off; turning one on makes it due now. Returns the new setting, or
    /// null for an unknown name or a value that isn't true/false.
    /// </summary>
    public bool? SetPreference(string name, string value)
    {
        if (name != "history" && name != "mods" || !bool.TryParse(value, out bool enabled))
            return null;
        if (name == "history")
        {
            HistoryAuto = enabled;
            if (enabled)
                NextHistory = DateTimeOffset.MinValue;
        }
        else
        {
            ModsAuto = enabled;
            if (enabled)
                NextCheck = DateTimeOffset.MinValue;
        }
        return enabled;
    }

    /// <summary>Which enabled syncs are due; <paramref name="force"/> makes every enabled one due.</summary>
    public (bool import, bool check) Due(DateTimeOffset now, bool force) =>
        (HistoryAuto && (force || NextHistory <= now), ModsAuto && (force || NextCheck <= now));

    public void HistoryStarted(DateTimeOffset now) => NextHistory = now + HistoryInterval;

    public void HistoryRead(DateTimeOffset at)
    {
        HistoryState = "ready";
        LastImportedAt = at;
    }

    public void HistoryUnavailable() => HistoryState = "unavailable";

    public void CheckStarted(DateTimeOffset now) => NextCheck = now + CheckInterval;

    public void CheckFinished(DateTimeOffset at) => LastCheckedAt = at;

    /// <summary>A check the user started: the next automatic one is a full interval later.</summary>
    public void Checked(DateTimeOffset at)
    {
        LastCheckedAt = at;
        NextCheck = at + CheckInterval;
    }

    /// <summary>A history import the user started: both automatic syncs wait a full interval.</summary>
    public void ImportedByUser(DateTimeOffset at)
    {
        LastImportedAt = at;
        NextHistory = at + HistoryInterval;
        HistoryState = "ready";
        NextCheck = at + CheckInterval;
    }

    /// <summary>A sync failed: a history read that never got an answer is "unavailable", and a check is retried
    /// sooner.</summary>
    public void Failed(bool import, bool check, DateTimeOffset now)
    {
        if (import && HistoryState == "idle")
            HistoryState = "unavailable";
        if (check)
            NextCheck = now + RetryAfterFailure;
    }
}
