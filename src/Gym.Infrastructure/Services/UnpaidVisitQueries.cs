namespace Gym.Infrastructure.Services;

/// <summary>
/// Who came after his membership ended, without renewing (<see cref="UnpaidVisits"/>), from the recorded check-ins: the same
/// queries on the server and on a reception PC's copy. Shared by the renewal, the check-in card, the list and the dashboard.
/// </summary>
internal static class UnpaidVisitQueries
{
    /// <summary>One member's unpaid days, or null. <paramref name="membershipEnd"/>: his latest membership end date.</summary>
    public static async Task<UnpaidVisits?> OfMemberAsync(GymDbContext db, GymClock clock, Guid memberId, DateOnly? membershipEnd, CancellationToken ct)
    {
        var today = clock.Today;
        if (membershipEnd is not { } end || end >= today)
        {
            return null;
        }

        var from = clock.StartOfDayUtc(end.AddDays(1));
        var scans = await db.CheckIns.AsNoTracking()
            .Where(c => c.MemberId == memberId && c.At >= from && c.Result == CheckInResult.Expired)
            .Select(c => c.At)
            .ToListAsync(ct);
        return UnpaidVisits.Of(end, today, scans.Select(clock.ToLocalDate));
    }

    /// <summary>All of them (deleted members left out): most days first, then the last one who came, then the number.</summary>
    public static async Task<IReadOnlyList<UnpaidMemberDto>> ListAsync(GymDbContext db, GymClock clock, CancellationToken ct)
    {
        var today = clock.Today;
        var members = (await db.Members.AsNoTracking()
                .Where(m => m.DeletedAt == null)
                .WhereMembershipStatus(SubscriptionStatus.Expired, today, 0)
                .Where(m => db.CheckIns.Any(c => c.MemberId == m.Id && c.Result == CheckInResult.Expired))
                .Select(m => new
                {
                    m.Id,
                    m.MemberNo,
                    m.FirstName,
                    m.FatherName,
                    m.LastName,
                    m.Phone,
                    m.PhotoFile,
                    End = m.Subscriptions.Where(s => s.Kind == SubscriptionKind.Membership).Max(s => (DateOnly?)s.EndDate),
                })
                .ToListAsync(ct))
            .Where(m => m.End is not null)
            .ToList();
        if (members.Count == 0)
        {
            return [];
        }

        var from = clock.StartOfDayUtc(members.Min(m => m.End!.Value).AddDays(1));
        var scans = (await db.CheckIns.AsNoTracking()
                .Where(c => c.At >= from && c.Result == CheckInResult.Expired && c.MemberId != null)
                .Select(c => new { MemberId = c.MemberId!.Value, c.At })
                .ToListAsync(ct))
            .ToLookup(c => c.MemberId, c => clock.ToLocalDate(c.At));
        return members
            .Select(m => (Member: m, Visits: UnpaidVisits.Of(m.End, today, scans[m.Id])))
            .Where(x => x.Visits is not null)
            .OrderByDescending(x => x.Visits!.Days).ThenByDescending(x => x.Visits!.Last).ThenBy(x => x.Member.MemberNo)
            .Select(x => new UnpaidMemberDto(
                x.Member.Id,
                x.Member.MemberNo,
                MemberNumber.Format(x.Member.MemberNo),
                Member.JoinNames(x.Member.FirstName, x.Member.FatherName, x.Member.LastName),
                x.Member.Phone,
                Dto.PhotoUrl(x.Member.Id, x.Member.PhotoFile),
                x.Member.End!.Value,
                x.Visits!.First,
                x.Visits.Last,
                x.Visits.Days))
            .ToList();
    }

    public static UnpaidVisitsDto? ToDto(this UnpaidVisits? visits) =>
        visits is null ? null : new UnpaidVisitsDto(visits.First, visits.Last, visits.Days);
}
