namespace Gym.Api.Updates;

/// <summary>Section "Updates". The gym's own choices (time, addresses) are in <c>update-settings.json</c>, not here.</summary>
internal sealed class UpdateOptions
{
    public const string SectionName = "Updates";

    /// <summary>The daily look for a new release (off in the tests).</summary>
    public bool ScheduleEnabled { get; set; } = true;

    /// <summary>The program folder. Empty: the parent of this program's folder (<c>C:\Program Files\TitanFit</c>).</summary>
    public string? AppPath { get; set; }

    /// <summary>The running version, x.y.z. Empty: this program's.</summary>
    public string? Version { get; set; }

    /// <summary>The apps are told this long before the server stops.</summary>
    public int StartDelaySeconds { get; set; } = 30;

    public TimeSpan StartupDelay { get; set; } = TimeSpan.FromSeconds(20);

    public string ResolvedAppPath => string.IsNullOrWhiteSpace(AppPath)
        ? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."))
        : Path.GetFullPath(AppPath);
}
