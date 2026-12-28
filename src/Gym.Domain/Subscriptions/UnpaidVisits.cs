namespace Gym.Domain;

/// <summary>
/// The days a member came after his membership ended, without renewing (owner, 2026-12-27): his check-ins refused as
/// <see cref="CheckInResult.Expired"/>, counted as local days (several scans in one day are one day). Computed from the
/// recorded check-ins, never stored, so a station and the server find the same days once they hold the same rows, also
/// when a scan arrives late from another PC. A renewal clears them: the new end date is later.
/// </summary>
/// <param name="First">The first day he came: a renewal starts here (<see cref="SubscriptionRules"/>).</param>
/// <param name="Last">The last day he came.</param>
/// <param name="Days">How many different days.</param>
public sealed record UnpaidVisits(DateOnly First, DateOnly Last, int Days)
{
    /// <summary>The unpaid days, or null when there is none (still valid, never had a membership, or he did not come).</summary>
    /// <param name="membershipEnd">The latest membership end date, or null when he never had one.</param>
    /// <param name="expiredScanDays">The local days of his scans refused as expired; any order, repeats allowed.</param>
    public static UnpaidVisits? Of(DateOnly? membershipEnd, DateOnly today, IEnumerable<DateOnly> expiredScanDays)
    {
        ArgumentNullException.ThrowIfNull(expiredScanDays);
        if (membershipEnd is not { } end || end >= today)
        {
            return null;
        }

        var days = expiredScanDays.Where(d => d > end && d <= today).ToHashSet();
        return days.Count == 0 ? null : new UnpaidVisits(days.Min(), days.Max(), days.Count);
    }
}
