namespace Gym.Infrastructure.Services;

/// <summary>
/// The cash movements (A1): which box an amount goes to, the shift it belongs to, the rows themselves and the balances.
/// The same rules on the server and on a station. It adds rows to the context; the caller saves them.
/// </summary>
public sealed class CashBook(GymDbContext db, GymClock clock)
{
    /// <summary>The two currencies a box holds.</summary>
    public static IReadOnlyList<Currency> Currencies { get; } = [Currency.Usd, Currency.Syp];

    /// <summary>The cash box of a section: its first active one, else the main box.</summary>
    public async Task<int> BoxOfSectionAsync(int sectionId, CancellationToken ct = default)
    {
        var own = await db.CashBoxes.AsNoTracking()
            .Where(b => b.SectionId == sectionId && b.IsActive && b.Kind == CashBoxKind.Cash)
            .OrderBy(b => b.Id)
            .Select(b => (int?)b.Id)
            .FirstOrDefaultAsync(ct);
        if (own is { } id)
        {
            return id;
        }

        // A station that was just updated and has not downloaded the boxes yet: the built-in ones.
        return await db.CashBoxes.AnyAsync(ct)
            ? AccountingIds.MainBox
            : sectionId switch
            {
                AccountingIds.ReceptionSection => AccountingIds.ReceptionBox,
                AccountingIds.BarSection => AccountingIds.BarBox,
                AccountingIds.CafeteriaSection => AccountingIds.CafeteriaBox,
                _ => AccountingIds.MainBox,
            };
    }

    /// <summary>
    /// Where a payment goes: another method than cash into its bank box, never the drawer; cash into the box the till
    /// names, else the box of the person's shift, else the section's. An unknown box never blocks a sale.
    /// </summary>
    public async Task<int> BoxOfPaymentAsync(int? paymentMethodId, int? cashBoxId, int? shiftBoxId, int sectionId, CancellationToken ct = default)
    {
        if (paymentMethodId is { } methodId
            && await db.PaymentMethods.AsNoTracking().Where(m => m.Id == methodId).Select(m => new { m.Code, m.CashBoxId }).FirstOrDefaultAsync(ct) is { } method
            && method.Code != PaymentMethodCodes.Cash)
        {
            return method.CashBoxId ?? AccountingIds.BankBox;
        }

        return cashBoxId is { } wanted && await db.CashBoxes.AnyAsync(b => b.Id == wanted, ct)
            ? wanted
            : shiftBoxId ?? await BoxOfSectionAsync(sectionId, ct);
    }

    /// <summary>The open shift an amount in a box belongs to: the person's own on that box, else the newest one there, else none.</summary>
    public Task<int?> ShiftOnAsync(int boxId, int staffId, CancellationToken ct = default) =>
        db.Shifts.AsNoTracking()
            .Where(s => s.CashBoxId == boxId && s.ClosedAt == null)
            .OrderByDescending(s => s.CashierId == staffId).ThenByDescending(s => s.OpenedAt)
            .Select(s => (int?)s.Id)
            .FirstOrDefaultAsync(ct);

    /// <summary>Adds one movement (amount in +, out −), made now, counted on <paramref name="day"/> (null: today).</summary>
    public async Task<CashMovement> AddAsync(
        int boxId, CashMovementType type, Currency currency, decimal amount, int staffId, DateOnly? day = null, decimal? rate = null, string? note = null,
        int? shiftId = null, CancellationToken ct = default)
    {
        var movement = new CashMovement
        {
            CashBoxId = boxId,
            Day = day ?? clock.Today,
            At = clock.UtcNow,
            Type = type,
            Currency = currency,
            Amount = amount,
            ExchangeRate = rate ?? await RateOnAsync(day ?? clock.Today, ct),
            StaffId = staffId,
            Note = note is { Length: > CashMovement.NoteMaxLength } ? note[..CashMovement.NoteMaxLength] : note,
            ShiftId = shiftId ?? await ShiftOnAsync(boxId, staffId, ct),
        };
        db.CashMovements.Add(movement);
        return movement;
    }

    /// <summary>Takes back the movements given (those not taken back yet), now, with the reason.</summary>
    public async Task ReverseAsync(IQueryable<CashMovement> movements, int staffId, string reason, CancellationToken ct = default)
    {
        var rows = await movements
            .AsNoTracking()
            .Where(m => m.ReversesId == null && !db.CashMovements.Any(r => r.ReversesId == m.Id))
            .OrderBy(m => m.Id)
            .ToListAsync(ct);
        foreach (var row in rows)
        {
            db.CashMovements.Add(row.Reversal(staffId, reason, clock.Today, clock.UtcNow, await ShiftOnAsync(row.CashBoxId, staffId, ct)));
        }
    }

    /// <summary>What a box holds: the sum of its movements per currency (server only: a station has only the shifts' ones).</summary>
    public async Task<CurrencyAmounts> BalanceAsync(int boxId, CancellationToken ct = default) =>
        CurrencyAmounts.Sum((await db.CashMovements.AsNoTracking()
                .Where(m => m.CashBoxId == boxId)
                .GroupBy(m => m.Currency)
                .Select(g => new { Currency = g.Key, Amount = g.Sum(m => m.Amount) })
                .ToListAsync(ct))
            .Select(b => (b.Currency, b.Amount)));

    /// <summary>A warning when the box now holds less than zero in the currency (nothing is blocked).</summary>
    public async Task<IReadOnlyList<AccountingWarningDto>> WarningsAsync(int boxId, Currency currency, CancellationToken ct = default)
    {
        var balance = (await BalanceAsync(boxId, ct)).In(currency);
        if (balance >= 0)
        {
            return [];
        }

        var box = await FindBoxAsync(boxId, ct);
        return [new(AccountingWarningKind.BoxBelowZero, box.NameEn, box.NameAr, balance, currency, box.Id)];
    }

    public async Task<CashBox> FindBoxAsync(int id, CancellationToken ct = default) =>
        await db.CashBoxes.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct)
        ?? throw new NotFoundException("cash_box_not_found", $"Cash box {id} does not exist.");

    /// <summary>The rate in use on a day: the newest one entered for it or before, else the newest one.</summary>
    public async Task<decimal?> RateOnAsync(DateOnly day, CancellationToken ct = default) =>
        await db.ExchangeRates.AsNoTracking()
            .OrderByDescending(r => r.Date <= day).ThenByDescending(r => r.EnteredAt).ThenByDescending(r => r.Id)
            .Select(r => (decimal?)r.SypPerUsd)
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// What should be in a box when a shift starts: what the last shift counted, and what came in or went out since. Nothing
    /// was ever counted, or another shift is open on it: zero.
    /// </summary>
    public async Task<CurrencyAmounts> CarriedAsync(int boxId, CancellationToken ct = default)
    {
        var last = await LastCountAsync(boxId, ct);
        if (last is null || await db.Shifts.AnyAsync(s => s.CashBoxId == boxId && s.ClosedAt == null, ct))
        {
            return CurrencyAmounts.Zero;
        }

        var since = await db.CashMovements.AsNoTracking()
            .Where(m => m.CashBoxId == boxId && m.At > last.ClosedAt && m.ShiftId != last.Id)
            .Select(m => new { m.Type, m.Currency, m.Amount })
            .ToListAsync(ct);
        return Counted(last)!.Plus(CurrencyAmounts.Sum(since.Where(m => ShiftCashRules.IsShiftCash(m.Type)).Select(m => (m.Currency, m.Amount))));
    }

    /// <summary>The last closed shift of a box that was counted, or null.</summary>
    public Task<Shift?> LastCountAsync(int boxId, CancellationToken ct = default) =>
        db.Shifts.AsNoTracking()
            .Where(s => s.CashBoxId == boxId && s.ClosedAt != null && s.ClosingUsd != null)
            .OrderByDescending(s => s.ClosedAt).ThenByDescending(s => s.Id)
            .FirstOrDefaultAsync(ct);

    public static CurrencyAmounts? Counted(Shift shift)
    {
        ArgumentNullException.ThrowIfNull(shift);
        return shift.ClosingUsd is null && shift.ClosingSyp is null ? null : new CurrencyAmounts(shift.ClosingUsd ?? 0, shift.ClosingSyp ?? 0);
    }

    public static CurrencyAmounts Opening(Shift shift)
    {
        ArgumentNullException.ThrowIfNull(shift);
        return shift.OpeningUsd is null && shift.OpeningSyp is null
            ? CurrencyAmounts.Of(shift.CashCurrency, shift.OpeningCash)
            : new CurrencyAmounts(shift.OpeningUsd ?? 0, shift.OpeningSyp ?? 0);
    }

    /// <summary>A typed amount per currency: not negative, rounded like every amount.</summary>
    public static CurrencyAmounts Check(CurrencyAmounts amounts, string field)
    {
        ArgumentNullException.ThrowIfNull(amounts);
        return new CurrencyAmounts(CurrencyRules.CheckAmount(amounts.Usd, Currency.Usd, field), CurrencyRules.CheckAmount(amounts.Syp, Currency.Syp, field));
    }

    /// <summary>An amount on a document: more than 0.</summary>
    public static decimal CheckPositive(decimal amount, Currency currency, string field)
    {
        var rounded = CurrencyRules.CheckAmount(amount, Guard.Defined(currency, "Currency"), field);
        return rounded > 0 ? rounded : throw new DomainException("invalid_amount", "The amount must be above 0.");
    }
}

/// <summary>The month close (A1): what a closed month refuses. Work from the stations is never refused (the admin gets an alert).</summary>
public static class MonthGuard
{
    public static Task<bool> IsClosedAsync(GymDbContext db, DateOnly day, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.Scope != ModelScope.Server
            ? Task.FromResult(false)
            : db.MonthCloses.AsNoTracking().AnyAsync(m => m.IsClosed && m.Year == day.Year && m.Month == day.Month, ct);
    }

    /// <summary>Refuses a dated money record in a closed month (<c>month_closed</c>).</summary>
    public static async Task EnsureOpenAsync(GymDbContext db, CancellationToken ct, params DateOnly[] days)
    {
        ArgumentNullException.ThrowIfNull(days);
        foreach (var day in days.Distinct())
        {
            if (await IsClosedAsync(db, day, ct))
            {
                throw new ConflictException("month_closed", "This month is closed: use a day of an open month, or open it again.");
            }
        }
    }
}

/// <summary>The numbers of the documents (A1): 1, 2, 3, … per series, without holes; two requests never get the same one.</summary>
internal static class DocumentNumbers
{
    /// <param name="series">A stable number of the series (the advisory lock).</param>
    public static async Task<long> NextAsync(GymDbContext db, int series, IQueryable<long> used, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({LockSpace}, {series})", ct);
        return (await used.OrderByDescending(n => n).Select(n => (long?)n).FirstOrDefaultAsync(ct) ?? 0) + 1;
    }

    private const int LockSpace = 7_301;

    public const int ReceiptVouchers = 1;
    public const int PaymentVouchers = 2;
    public const int CashTransfers = 3;
    public const int PurchaseBills = 4;
    public const int PurchaseReturns = 5;
    public const int StockTransfers = 6;
    public const int StockIssues = 7;
    public const int StockWaste = 8;
    public const int Refunds = 9;
}
