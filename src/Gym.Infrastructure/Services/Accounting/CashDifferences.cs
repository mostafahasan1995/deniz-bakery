namespace Gym.Infrastructure.Services;

/// <summary>What a count found more (+) or less (−) than the box should hold, in the reports' currency; the box's section (null: General).</summary>
internal sealed record CashDifference(DateOnly Day, int? SectionId, decimal Value);

/// <summary>
/// The cash differences of the profit: every count difference of the boxes on its own day (a correction of a count on the day of
/// the count, a cancelled count on the day of the cancel), so each amount counts once whatever reached the server later.
/// <para>
/// What the first count of a box found is its opening balance and no difference. That holds as long as nobody typed an opening
/// balance in that currency: then everything up to the first count that stands is left out.
/// </para>
/// </summary>
internal static class CashDifferences
{
    public static async Task<List<CashDifference>> ValuesAsync(GymDbContext db, GymClock clock, DateOnly from, DateOnly to, MoneyConverter money, CancellationToken ct)
    {
        // A row that takes a difference back belongs to the count that found it, also when it was written later.
        var rows = await db.CashMovements.AsNoTracking()
            .Where(m => m.Type == CashMovementType.CountDifference && m.Day >= from && m.Day <= to)
            .Select(m => new
            {
                m.CashBoxId,
                m.Currency,
                m.Day,
                m.Amount,
                m.At,
                ReversedAt = db.CashMovements.Where(r => r.Id == m.ReversesId).Select(r => (DateTime?)r.At).FirstOrDefault(),
            })
            .ToListAsync(ct);
        if (rows.Count == 0)
        {
            return [];
        }

        var typed = await TypedOpeningsAsync(db, ct);
        var sections = await db.CashBoxes.AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.SectionId, ct);
        var book = new CashBook(db, clock);
        var firstCounts = new Dictionary<int, DateTime?>();
        foreach (var box in rows.Select(r => r.CashBoxId).Distinct())
        {
            firstCounts[box] = (await book.NextCountAsync(box, DateTime.UnixEpoch, ct: ct))?.At;
        }

        var rates = await db.ExchangeRates.AsNoTracking().OrderBy(r => r.EnteredAt).ThenBy(r => r.Id).Select(r => new { r.Date, r.EnteredAt, r.SypPerUsd }).ToListAsync(ct);
        var result = new List<CashDifference>();
        foreach (var count in rows.GroupBy(r => (r.CashBoxId, r.Currency, At: r.ReversedAt ?? r.At, r.Day)))
        {
            var (box, currency, at, day) = count.Key;
            var amount = count.Sum(r => r.Amount);
            if (amount == 0 || (!typed.Contains((box, currency)) && !(at > firstCounts[box])))
            {
                continue;
            }

            // One count has one value: at the rate in use when it was made, whatever the rows of its corrections were saved with.
            var countedOn = clock.ToLocalDate(at);
            var rate = rates.LastOrDefault(r => r.Date <= countedOn && r.EnteredAt <= at)?.SypPerUsd ?? await book.RateOnAsync(countedOn, ct);
            result.Add(new CashDifference(day, sections.GetValueOrDefault(box), money.Amount(currency, amount, rate, countedOn, at)));
        }

        return result;
    }

    /// <summary>
    /// The boxes and currencies whose opening balance somebody typed (a manager, or an app from before A1 as the one amount of a
    /// shift), not found by a count.
    /// </summary>
    private static async Task<HashSet<(int BoxId, Currency Currency)>> TypedOpeningsAsync(GymDbContext db, CancellationToken ct) =>
        (await db.CashMovements.AsNoTracking()
            .Where(m => m.Type == CashMovementType.OpeningBalance && m.ReversesId == null && m.CollectionId == null && !db.CashMovements.Any(r => r.ReversesId == m.Id)
                        && (db.CashMovements.Any(a => a.AdjustsId == m.Id)
                            || !db.Shifts.Any(s => s.Id == m.ShiftId && s.OpenedAt == m.At && (s.OpeningUsd != null || s.OpeningSyp != null || s.OpeningCash == 0))))
            .Select(m => new { m.CashBoxId, m.Currency })
            .Distinct()
            .ToListAsync(ct))
        .Select(m => (m.CashBoxId, m.Currency))
        .ToHashSet();
}
