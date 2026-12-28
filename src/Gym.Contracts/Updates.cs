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
    UpdateResultDto? LastResult);

/// <summary>When the server looks for a new release, and where, in this order. <see cref="DefaultAddresses"/> came with this version.</summary>
public sealed record UpdateSettingsDto(TimeOnly Time, IReadOnlyList<string> Addresses, IReadOnlyList<string> DefaultAddresses);

/// <summary>
/// Saves the update settings. One to five http(s) addresses (<c>update_address_invalid</c>: no login and no query in them);
/// an empty list goes back to the default ones.
/// </summary>
public sealed record SaveUpdateSettingsRequest(TimeOnly Time, IReadOnlyList<string> Addresses);

/// <summary>Moves the gym to this version: the one the button showed.</summary>
public sealed record StartUpdateRequest(string Version);

/// <summary>The server restarts with a new version in <see cref="Seconds"/> seconds.</summary>
public sealed record UpdateStartingEvent(string Version, int Seconds);
