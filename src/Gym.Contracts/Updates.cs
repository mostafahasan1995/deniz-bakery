namespace Gym.Contracts;

/// <summary>How the last update of the server ended.</summary>
public enum UpdateOutcomeKind
{
    Succeeded,

    /// <summary>Stopped before anything was changed.</summary>
    Cancelled,

    /// <summary>The new version did not work: the old one is back with all its data.</summary>
    RolledBack,

    /// <summary>The old version could not be put back completely: somebody has to look at the server PC.</summary>
    RollbackFailed,
}

/// <summary>The last update of the server; <see cref="ErrorCode"/> (<c>update_...</c>) and <see cref="Error"/> (English) say why it did not work.</summary>
public sealed record UpdateResultDto(string From, string To, UpdateOutcomeKind Outcome, DateTime At, string? ErrorCode, string? Error);

/// <summary>
/// The gym's version and the release that waits. <see cref="AvailableVersion"/> is set only when a newer release is on the
/// server PC, complete, with a good signature: then the apps show the update button. <see cref="IsOn"/> false: this
/// installation cannot look for updates (a development copy, or built without the owner's key). Times in UTC.
/// <see cref="NotApprovedVersion"/>: a newer release is out, but the owner's switch is off: it is not downloaded, or not
/// offered any more. <see cref="Download"/>: a newer release is being downloaded now. <see cref="UnfinishedVersion"/>: its
/// download began and is not complete; the server goes on with it at <see cref="NextCheckAt"/>, the next look by itself.
/// </summary>
public sealed record UpdateStatusDto(
    string CurrentVersion,
    string? AvailableVersion,
    bool IsOn,
    bool IsChecking,
    bool IsInstalling,
    DateTime? LastCheckAt,
    DateTime? LastGoodCheckAt,
    string? CheckError,
    UpdateResultDto? LastResult,
    string? NotApprovedVersion = null,
    UpdateDownloadDto? Download = null,
    string? UnfinishedVersion = null,
    DateTime? NextCheckAt = null);

/// <summary>A running download: the bytes of both setups together that are here (also from an earlier try), and all of them.</summary>
public sealed record UpdateDownloadDto(string Version, long Received, long Total);

/// <summary>
/// The server downloads a new release: at most one event a second, and a last one with <see cref="IsOver"/> when it ended,
/// complete or not (the status says which).
/// </summary>
public sealed record UpdateDownloadEvent(string Version, long Received, long Total, bool IsOver);

/// <summary>
/// When the server looks for a new release; <see cref="SecondTime"/>: once more when the first look did not work. Where it
/// looks is only in the settings file on the server PC and never sent to the apps.
/// </summary>
public sealed record UpdateSettingsDto(TimeOnly Time, TimeOnly SecondTime);

/// <summary>Saves the times of the looks. A second time that is left out stays as it is.</summary>
public sealed record SaveUpdateSettingsRequest(TimeOnly Time, TimeOnly? SecondTime = null);

/// <summary>Moves the gym to this version: the one the button showed.</summary>
public sealed record StartUpdateRequest(string Version);

/// <summary>The server restarts with a new version in <see cref="Seconds"/> seconds.</summary>
public sealed record UpdateStartingEvent(string Version, int Seconds);
