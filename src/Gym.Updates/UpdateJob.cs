namespace Gym.Updates;

/// <summary>Where an update is. Written to the disk before each step, so a restart goes on from the right place.</summary>
public enum UpdatePhase
{
    /// <summary>Nothing changed yet: the setup is checked, the server stops, the database is copied.</summary>
    Prepared,

    /// <summary>The new setup runs, then the new version is checked. The old version can still come back.</summary>
    Installing,

    /// <summary>The new version works and stays.</summary>
    Committed,

    /// <summary>The old setup is installed again and the database copy restored.</summary>
    RollingBack,

    Finished,
}

public sealed record UpdateJob
{
    public required string Id { get; init; }

    public required SetupRole Role { get; init; }

    /// <summary>The installed version, x.y.z.</summary>
    public required string From { get; init; }

    public required string To { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public UpdatePhase Phase { get; set; }

    public int PrepareRuns { get; set; }

    public int InstallRuns { get; set; }

    public int RollbackRuns { get; set; }

    /// <summary>The database copy made after the server stopped.</summary>
    public string? DatabaseCopy { get; set; }

    public bool DatabaseRestored { get; set; }

    /// <summary>Why the update did not work.</summary>
    public string? Error { get; set; }

    public string? Message { get; set; }

    /// <summary>The apps to open again.</summary>
    public List<RunningApp> Apps { get; set; } = [];
}

/// <summary>One of our apps that ran when the update started.</summary>
public sealed record RunningApp
{
    /// <summary>Relative to the program folder.</summary>
    public required string Exe { get; init; }

    public required string Arguments { get; init; }

    /// <summary>The Windows session (the signed-in user) it ran in.</summary>
    public required int Session { get; init; }
}

public enum UpdateOutcome
{
    Succeeded,

    /// <summary>Stopped before anything was changed.</summary>
    Cancelled,

    /// <summary>The old version runs again, with its data.</summary>
    RolledBack,

    /// <summary>The old version could not be put back completely: somebody has to look at this PC.</summary>
    RollbackFailed,
}

public sealed record UpdateResult
{
    public required string From { get; init; }

    public required string To { get; init; }

    public required UpdateOutcome Outcome { get; init; }

    public required DateTimeOffset At { get; init; }

    public string? Error { get; init; }

    public string? Message { get; init; }

    /// <summary>The database copy from before the update.</summary>
    public string? DatabaseCopy { get; init; }
}
