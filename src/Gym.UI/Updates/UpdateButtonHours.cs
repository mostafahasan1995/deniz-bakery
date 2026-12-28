using Gym.Contracts;

namespace Gym.UI.Updates;

/// <summary>
/// The hours of the update button in an open app: the server says whether the button shows now and in how many seconds
/// that changes, so it comes and goes on time between two answers, also when the server is away or this PC's clock is wrong.
/// </summary>
internal sealed class UpdateButtonHours
{
    public UpdateStatusDto? Status { get; private set; }

    /// <summary>When the button comes or goes (this PC's clock, UTC); null: not known, or never.</summary>
    public DateTime? ChangesAt { get; private set; }

    public void Take(UpdateStatusDto? status, DateTime utcNow)
    {
        Status = status;
        ChangesAt = status?.HoursChangeInSeconds is { } seconds ? utcNow.AddSeconds(seconds) : null;
    }

    /// <summary>True when the hours just began or ended; <see cref="Status"/> then says so, until the server's next answer.</summary>
    public bool Turn(DateTime utcNow)
    {
        if (Status is not { } status || ChangesAt is not { } at || utcNow < at)
        {
            return false;
        }

        ChangesAt = null;
        Status = status with { IsOutsideHours = !status.IsOutsideHours, HoursChangeInSeconds = null };
        return true;
    }

    /// <summary>While a release waits, in the hours; and while it is installed, also after them.</summary>
    public static bool Shows(UpdateStatusDto? status) =>
        status is { IsInstalling: true } or { AvailableVersion: not null, IsOutsideHours: false };
}
