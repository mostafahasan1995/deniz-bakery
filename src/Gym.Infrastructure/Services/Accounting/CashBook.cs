namespace Gym.Infrastructure.Services;

/// <summary>
/// The cash movements (A1): which box an amount goes to, the shift it belongs to, the rows themselves and the balances.
/// The same rules on the server and on a station. It adds rows to the context; the caller saves them.
/// <para>
/// What a box holds is the one truth: a count at a time is compared with <see cref="BalanceAtAsync"/> that time, whoever's
/// shift moved the money. A movement that reaches the server after a count it was made before was already in the counted
/// cash: a linked count difference takes it out again (<see cref="CashMovement.AdjustsId"/>), so the box keeps what was counted.
/// </para>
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
    /// The box a till or a reception PC works on: the one it names, else its section's. A login without any accounting
    /// permission uses only the drawers of the sections (active cash boxes): another box is replaced by the section's (the
    /// money is never refused), and the caller can tell the admin (<see cref="GymDbContext.CashNotices"/>).
    /// </summary>
    public async Task<int> TillBoxAsync(int? wanted, int staffId, int sectionId, CancellationToken ct = default)
    {
        var own = await BoxOfSectionAsync(sectionId, ct);
        if (wanted is not { } id || id == own || await db.CashBoxes.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct) is not { } box)
        {
            return own;
        }

        if (await MayUseAsync(box, staffId, ct))
        {
            return id;
        }

        db.CashNotices.Add(new CashNotice(AlertKinds.CashBoxReplaced, id, UsedBoxId: own));
        return own;
    }

    /// <summary>True for a drawer of a section, and for every box when the login has any accounting permission.</summary>
    public async Task<bool> MayUseAsync(CashBox box, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(box);
        return box is { IsActive: true, Kind: CashBoxKind.Cash, SectionId: not null } || await HasAccountingAsync(staffId, ct);
    }

    /// <summary>
    /// The login has any <c>accounting.*</c> permission besides bills and vouchers: every cashier of Deniz has those two, and
    /// a cashier still sells into the drawers of the sections only and sees no other box's balance.
    /// </summary>
    public async Task<bool> HasAccountingAsync(int staffId, CancellationToken ct = default) =>
        PermissionRules.KeepsAccounts(await new PermissionService(db, clock).AccessAsync(staffId, ct));

    /// <summary>
    /// The boxes of a login that is no accountant (<see cref="HasAccountingAsync"/>): of his section, held by him, or of his open
    /// shift. He sees only their balances and pays a voucher or a bill only out of them. Null: an accountant, every box.
    /// </summary>
    public async Task<IReadOnlyList<int>?> OwnBoxesAsync(int staffId, CancellationToken ct = default)
    {
        if (await HasAccountingAsync(staffId, ct))
        {
            return null;
        }

        var section = await db.Staff.AsNoTracking().Where(s => s.Id == staffId).Select(s => s.SectionId).FirstOrDefaultAsync(ct);
        var working = await db.Shifts.AsNoTracking().Where(s => s.CashierId == staffId && s.ClosedAt == null && s.CashBoxId != null).Select(s => s.CashBoxId!.Value).ToListAsync(ct);
        return await db.CashBoxes.AsNoTracking()
            .Where(b => (section != null && b.SectionId == section) || b.HolderId == staffId || working.Contains(b.Id))
            .Select(b => b.Id)
            .ToListAsync(ct);
    }

    /// <summary>Refuses a payment out of a box that is not the login's own (Deniz, owner 2026-12-29: a cashier pays from his box only).</summary>
    public async Task EnsureMayPayAsync(int boxId, int staffId, CancellationToken ct = default)
    {
        if (await OwnBoxesAsync(staffId, ct) is { } own && !own.Contains(boxId))
        {
            throw new ForbiddenException("not_own_box", "A payment leaves only your own box: the one of your open shift.");
        }
    }

    /// <summary>Where a payment goes: another method than cash into its bank box, never a drawer; cash into <paramref name="boxId"/>.</summary>
    public async Task<int> BoxOfPaymentAsync(int? paymentMethodId, int boxId, CancellationToken ct = default)
    {
        if (paymentMethodId is not { } methodId
            || await db.PaymentMethods.AsNoTracking().Where(m => m.Id == methodId).Select(m => new { m.Code, m.CashBoxId }).FirstOrDefaultAsync(ct) is not { } method
            || method.Code == PaymentMethodCodes.Cash)
        {
            return boxId;
        }

        return method.CashBoxId is { } bank && await db.CashBoxes.AnyAsync(b => b.Id == bank && b.Kind == CashBoxKind.Bank, ct) ? bank : AccountingIds.BankBox;
    }

    /// <summary>
    /// The open shift an amount in a box belongs to: one that was open at its time, the person's own first, else the newest
    /// one there, else none.
    /// </summary>
    public Task<int?> ShiftOnAsync(int boxId, int staffId, DateTime at, CancellationToken ct = default) =>
        db.Shifts.AsNoTracking()
            .Where(s => s.CashBoxId == boxId && s.ClosedAt == null && s.OpenedAt <= at)
            .OrderByDescending(s => s.CashierId == staffId).ThenByDescending(s => s.OpenedAt)
            .Select(s => (int?)s.Id)
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// Adds one movement (amount in +, out −), made at <paramref name="at"/> (null: now), counted on <paramref name="day"/>
    /// (null: today). On the server, a box that was counted after it keeps what was counted (<see cref="KeepCountAsync"/>);
    /// <paramref name="countOf"/>: the shift whose own count this row is.
    /// </summary>
    public async Task<CashMovement> AddAsync(
        int boxId, CashMovementType type, Currency currency, decimal amount, int staffId, DateOnly? day = null, decimal? rate = null, string? note = null,
        int? shiftId = null, DateTime? at = null, int? countOf = null, CancellationToken ct = default)
    {
        await WaitForCountAsync(boxId, ct);
        var made = at ?? clock.UtcNow;
        var movement = new CashMovement
        {
            CashBoxId = boxId,
            Day = day ?? clock.Today,
            At = made,
            Type = type,
            Currency = currency,
            Amount = amount,
            ExchangeRate = rate ?? await RateOnAsync(day ?? clock.Today, ct),
            StaffId = staffId,
            Note = note is { Length: > CashMovement.NoteMaxLength } ? note[..CashMovement.NoteMaxLength] : note,
            ShiftId = shiftId ?? await ShiftOnAsync(boxId, staffId, made, ct),
        };
        db.CashMovements.Add(movement);
        if (db.Scope == ModelScope.Server && type != CashMovementType.OpeningBalance)
        {
            await KeepCountAsync(movement, countOf, ct);
        }

        return movement;
    }

    /// <summary>Waits for a count of this box that is being saved (a count waits for the movements).</summary>
    public async Task WaitForCountAsync(int boxId, CancellationToken ct = default)
    {
        if (Locks.IsPostgres(db))
        {
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM cash_boxes WHERE id = {boxId} FOR SHARE", ct);
        }
    }

    /// <summary>
    /// The box was counted after this movement was made, before it came here: the counted cash already had it. An equal and
    /// opposite count difference at the first such count keeps the balance at what was counted (then and at every later count).
    /// </summary>
    private async Task KeepCountAsync(CashMovement movement, int? countOf, CancellationToken ct)
    {
        var (boxId, at) = (movement.CashBoxId, movement.At);
        var cameLater = clock.ArrivedAt > at;
        var ownOpened = movement.ShiftId is { } own ? await db.Shifts.Where(s => s.Id == own).Select(s => (DateTime?)s.OpenedAt).FirstOrDefaultAsync(ct) : null;

        // At the very time of a close: before it, unless it belongs to a shift that started then.
        if (await NextCountAsync(boxId, at, atClose: cameLater && !(ownOpened >= at), countOf, ct) is not { } count)
        {
            return;
        }

        db.CashMovements.Add(KeepsCount(movement, -movement.Amount, count, clock.ToLocalDate(count.At)));
        if (movement.Type != CashMovementType.CountDifference)
        {
            db.CashNotices.Add(new CashNotice(AlertKinds.CashAfterCount, boxId, movement.Currency, movement.Amount, count.At));
        }
    }

    /// <summary>The count difference that keeps a later count of the box as it was, linked to what changed before it.</summary>
    internal static CashMovement KeepsCount(CashMovement movement, decimal amount, (DateTime At, int? CollectionId) count, DateOnly day) => new()
    {
        CashBoxId = movement.CashBoxId,
        Day = day,
        At = count.At,
        Type = CashMovementType.CountDifference,
        Currency = movement.Currency,
        Amount = amount,
        ExchangeRate = movement.ExchangeRate,
        StaffId = movement.StaffId,
        ShiftId = movement.ShiftId,
        CollectionId = count.CollectionId,
        Adjusts = movement,
    };

    /// <summary>The first time a box was counted after <paramref name="at"/> (and the collection that did it), or null.</summary>
    /// <param name="atClose">Also a shift that was closed at that very time.</param>
    /// <param name="countOf">Without the counts of this shift.</param>
    public async Task<(DateTime At, int? CollectionId)?> NextCountAsync(int boxId, DateTime at, bool atClose = false, int? countOf = null, CancellationToken ct = default)
    {
        var closed = await db.Shifts.AsNoTracking()
            .Where(s => s.CashBoxId == boxId && s.Id != countOf && s.ClosingUsd != null && (s.ClosedAt > at || (atClose && s.ClosedAt == at)))
            .MinAsync(s => s.ClosedAt, ct);
        var opened = await db.Shifts.AsNoTracking()
            .Where(s => s.CashBoxId == boxId && s.Id != countOf && s.OpeningCounted && s.OpenedAt > at)
            .MinAsync(s => (DateTime?)s.OpenedAt, ct);

        // A2: also counted when the boxes were emptied and somebody typed what was in it. The difference belongs to that collection, so a cancel takes it back too.
        var collected = await db.CashCollectionLines.AsNoTracking()
            .Where(l => l.CashBoxId == boxId && l.WasCounted && l.Collection!.CancelledAt == null && l.Collection.At > at)
            .OrderBy(l => l.Collection!.At).ThenBy(l => l.CollectionId)
            .Select(l => new { l.Collection!.At, l.CollectionId })
            .FirstOrDefaultAsync(ct);
        var inShift = closed is null || opened < closed ? opened : closed;
        var collection = collected is not null && (inShift is null || collected.At < inShift) ? collected : null;
        return (collection?.At ?? inShift) is { } counted ? (counted, collection?.CollectionId) : null;
    }

    /// <summary>
    /// Takes back the movements given (those not taken back yet), now, with the reason. What a count found (a difference, a first
    /// balance) is taken back at its own time, and a later count of the box keeps what it counted: it did not change by that.
    /// </summary>
    /// <param name="onItsDay">A correction: the reversal counts on the movement's own day, so an old statement never shows both amounts.</param>
    public async Task ReverseAsync(IQueryable<CashMovement> movements, int staffId, string reason, bool onItsDay = false, CancellationToken ct = default)
    {
        var rows = await movements
            .AsNoTracking()
            .Where(m => m.ReversesId == null && !db.CashMovements.Any(r => r.ReversesId == m.Id))
            .OrderBy(m => m.Id)
            .ToListAsync(ct);
        foreach (var box in rows.Where(FoundByCount).Select(r => r.CashBoxId).Distinct().Order())
        {
            await WaitForCountAsync(box, ct);
        }

        foreach (var row in rows)
        {
            // An opening balance typed again was there before every count, also before the one that found the first balance.
            var typedAgain = onItsDay && row.Type == CashMovementType.OpeningBalance;
            if (FoundByCount(row) && await NextCountAsync(row.CashBoxId, typedAgain ? DateTime.UnixEpoch : row.At, ct: ct) is { } count)
            {
                var back = row.Reversal(staffId, reason, onItsDay ? row.Day : clock.Today, typedAgain ? count.At : row.At, row.ShiftId);
                db.CashMovements.Add(back);
                db.CashMovements.Add(KeepsCount(back, row.Amount, count, onItsDay ? await CountDayAsync(count.At, row.Day, ct) : back.Day));
                continue;
            }

            db.CashMovements.Add(row.Reversal(
                staffId, reason, onItsDay ? row.Day : clock.Today, clock.UtcNow, await ShiftOnAsync(row.CashBoxId, staffId, clock.UtcNow, ct)));
        }
    }

    /// <summary>
    /// An opening balance: what the box had before it was ever counted. A box that was counted already keeps what the first count
    /// found (both at the time of that count).
    /// </summary>
    public async Task AddOpeningAsync(int boxId, Currency currency, decimal amount, int staffId, DateOnly day, string? note, CancellationToken ct = default)
    {
        await WaitForCountAsync(boxId, ct);
        var first = await NextCountAsync(boxId, DateTime.UnixEpoch, ct: ct);
        var movement = await AddAsync(boxId, CashMovementType.OpeningBalance, currency, amount, staffId, day, note: note, at: first?.At, ct: ct);
        if (first is { } count)
        {
            db.CashMovements.Add(KeepsCount(movement, -amount, count, await CountDayAsync(count.At, day, ct)));
        }
    }

    /// <summary>The day a correction before a count shows on: the count's (its month must be open), never before the day corrected.</summary>
    private async Task<DateOnly> CountDayAsync(DateTime countedAt, DateOnly corrected, CancellationToken ct)
    {
        var counted = clock.ToLocalDate(countedAt);
        var day = counted > corrected ? counted : corrected;
        await MonthGuard.EnsureOpenAsync(db, ct, day);
        return day;
    }

    private static bool FoundByCount(CashMovement row) => row.Type is CashMovementType.CountDifference or CashMovementType.OpeningBalance;

    /// <summary>What a box holds: the sum of its movements per currency (a station: only before the box's first shift).</summary>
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

    /// <summary>The rate in use on a day: the newest one entered for it or before, else (a day before all rates) the first day's.</summary>
    public async Task<decimal?> RateOnAsync(DateOnly day, CancellationToken ct = default) =>
        await db.ExchangeRates.AsNoTracking()
            .OrderByDescending(r => r.Date <= day)
            .ThenBy(r => r.Date <= day ? null : (DateOnly?)r.Date)
            .ThenByDescending(r => r.EnteredAt).ThenByDescending(r => r.Id)
            .Select(r => (decimal?)r.SypPerUsd)
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// What a box held at a time: every movement made until then, whoever's shift it is in (an opening balance is what the
    /// box had before all of them). A station has the shifts and what moved in the drawers, but not the differences of its own
    /// counts until the server made them, so it starts from the last count or opening it knows; the server confirms its figure.
    /// </summary>
    /// <param name="exceptShiftId">Without this shift's own movements (a station: and as if it had not opened).</param>
    public async Task<CurrencyAmounts> BalanceAtAsync(int boxId, DateTime at, int? exceptShiftId = null, CancellationToken ct = default)
    {
        if (db.Scope == ModelScope.Server)
        {
            return CurrencyAmounts.Sum((await db.CashMovements.AsNoTracking()
                    .Where(m => m.CashBoxId == boxId && (m.At <= at || m.Type == CashMovementType.OpeningBalance) && (exceptShiftId == null || m.ShiftId != exceptShiftId))
                    .GroupBy(m => m.Currency)
                    .Select(g => new { Currency = g.Key, Amount = g.Sum(m => m.Amount) })
                    .ToListAsync(ct))
                .Select(b => (b.Currency, b.Amount)));
        }

        var opened = await db.Shifts.AsNoTracking()
            .Where(s => s.CashBoxId == boxId && s.OpenedAt <= at && s.Id != exceptShiftId)
            .OrderByDescending(s => s.OpenedAt).ThenByDescending(s => s.ClosedAt == null).ThenByDescending(s => s.ClosedAt)
            .FirstOrDefaultAsync(ct);
        var closed = await db.Shifts.AsNoTracking()
            .Where(s => s.CashBoxId == boxId && s.ClosedAt <= at && s.Id != exceptShiftId && (s.ClosingUsd != null || s.ExpectedUsd != null))
            .OrderByDescending(s => s.ClosedAt).ThenByDescending(s => s.OpenedAt)
            .FirstOrDefaultAsync(ct);
        if (opened is not null && (closed is null || opened.OpenedAt > closed.ClosedAt || (opened.OpenedAt == closed.ClosedAt && opened.Id != closed.Id)))
        {
            var (from, id) = (opened.OpenedAt, opened.Id);
            var moved = await db.CashMovements.AsNoTracking()
                .Where(m => m.CashBoxId == boxId && m.At <= at && (exceptShiftId == null || m.ShiftId != exceptShiftId)
                            && (m.At > from || (m.At == from && m.ShiftId == id && m.Type != CashMovementType.OpeningBalance && m.Type != CashMovementType.CountDifference)))
                .Select(m => new { m.Currency, m.Amount })
                .ToListAsync(ct);
            return Opening(opened).Plus(CurrencyAmounts.Sum(moved.Select(m => (m.Currency, m.Amount)))).Plus(await UnboxedAsync(opened, ct));
        }

        if (closed is null)
        {
            // No shift yet: all the drawer's movements, an opening balance the manager typed included.
            return await BalanceAsync(boxId, ct);
        }

        var since = await db.CashMovements.AsNoTracking()
            .Where(m => m.CashBoxId == boxId && m.At <= at && m.At > closed.ClosedAt && (exceptShiftId == null || m.ShiftId != exceptShiftId))
            .Select(m => new { m.Currency, m.Amount })
            .ToListAsync(ct);
        return (Counted(closed) ?? Expected(closed)!).Plus(CurrencyAmounts.Sum(since.Select(m => (m.Currency, m.Amount))));
    }

    /// <summary>
    /// What a never counted box also holds because the opening of <paramref name="shift"/> was typed as one amount in an app
    /// from before A1: that amount (and the sales of before A1 in the shift) less what the box held then. It becomes the
    /// box's opening balance at the close.
    /// </summary>
    public async Task<CurrencyAmounts> MissingAsync(Shift shift, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(shift);
        if (db.Scope != ModelScope.Server || shift.OpeningUsd is not null || shift.CashBoxId is not { } boxId)
        {
            return CurrencyAmounts.Zero;
        }

        var missing = Opening(shift).Minus(await BalanceAtAsync(boxId, shift.OpenedAt, shift.Id, ct)).Plus(await UnboxedAsync(shift, ct));
        return new CurrencyAmounts(
            await WasCountedAsync(boxId, Currency.Usd, shift.Id, ct) ? 0 : missing.Usd, await WasCountedAsync(boxId, Currency.Syp, shift.Id, ct) ? 0 : missing.Syp);
    }

    /// <summary>The cash sales of a shift from before A1 (they have no movement and no box).</summary>
    private async Task<CurrencyAmounts> UnboxedAsync(Shift shift, CancellationToken ct)
    {
        if (shift.OpeningUsd is not null || db.Scope == ModelScope.Reception)
        {
            return CurrencyAmounts.Zero;
        }

        var sales = await db.Sales.AsNoTracking()
            .Where(s => s.ShiftId == shift.Id && s.CashBoxId == null && s.DebtorName == null
                        && (s.PaymentMethodId == null || db.PaymentMethods.Any(m => m.Id == s.PaymentMethodId && m.Code == PaymentMethodCodes.Cash)))
            .Select(s => new { s.Currency, s.PaidAmount })
            .ToListAsync(ct);
        return CurrencyAmounts.Sum(sales.Select(s => (s.Currency, s.PaidAmount)));
    }

    /// <summary>
    /// The box has an opening balance in the currency, or was counted: in a shift (other than <paramref name="exceptShiftId"/>)
    /// or when the boxes were emptied (a line without a typed count and a cancelled collection are no count).
    /// </summary>
    public async Task<bool> WasCountedAsync(int boxId, Currency currency, int? exceptShiftId = null, CancellationToken ct = default) =>
        await db.CashMovements.AnyAsync(
            m => m.CashBoxId == boxId && m.Currency == currency && m.Type == CashMovementType.OpeningBalance
                 && (m.CollectionId == null || (m.ReversesId == null && !db.CashMovements.Any(r => r.ReversesId == m.Id))), ct)
        || (db.Scope == ModelScope.Server && await db.CashCollectionLines.AnyAsync(l => l.CashBoxId == boxId && l.WasCounted && l.Collection!.CancelledAt == null, ct))
        || await db.Shifts.AnyAsync(s => s.CashBoxId == boxId && (exceptShiftId == null || s.Id != exceptShiftId) && (s.ClosingUsd != null || s.OpeningCounted), ct);

    /// <summary>The last closed shift of a box that was counted, or null.</summary>
    public Task<Shift?> LastCountAsync(int boxId, CancellationToken ct = default) =>
        db.Shifts.AsNoTracking()
            .Where(s => s.CashBoxId == boxId && s.ClosedAt != null && s.ClosingUsd != null)
            .OrderByDescending(s => s.ClosedAt).ThenByDescending(s => s.Id)
            .FirstOrDefaultAsync(ct);

    /// <summary>What stayed in a box the last time it was counted when the boxes were emptied (server), or null.</summary>
    public async Task<(DateTime At, int StaffId, CurrencyAmounts Left)?> LastCollectionAsync(int boxId, CancellationToken ct = default)
    {
        if (db.Scope != ModelScope.Server)
        {
            return null;
        }

        var last = await db.CashCollectionLines.AsNoTracking()
            .Where(l => l.CashBoxId == boxId && l.WasCounted && l.Collection!.CancelledAt == null)
            .OrderByDescending(l => l.Collection!.At).ThenByDescending(l => l.CollectionId)
            .Select(l => new { l.Collection!.At, l.Collection.TakenById, Usd = l.CountedUsd - l.TakenUsd, Syp = l.CountedSyp - l.TakenSyp })
            .FirstOrDefaultAsync(ct);
        return last is null ? null : (last.At, last.TakenById, new CurrencyAmounts(last.Usd, last.Syp));
    }

    public static CurrencyAmounts? Counted(Shift shift)
    {
        ArgumentNullException.ThrowIfNull(shift);
        return shift.ClosingUsd is null && shift.ClosingSyp is null ? null : new CurrencyAmounts(shift.ClosingUsd ?? 0, shift.ClosingSyp ?? 0);
    }

    /// <summary>What the box should have held at the close (null: open, or closed before A1).</summary>
    public static CurrencyAmounts? Expected(Shift shift)
    {
        ArgumentNullException.ThrowIfNull(shift);
        return shift.ExpectedUsd is null && shift.ExpectedSyp is null ? null : new CurrencyAmounts(shift.ExpectedUsd ?? 0, shift.ExpectedSyp ?? 0);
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

/// <summary>
/// Something the admin should know about cash that was recorded (an <see cref="AlertKinds"/> kind). Collected on the context
/// (<see cref="GymDbContext.CashNotices"/>) while an operation of a station is applied; the sync makes the alert.
/// </summary>
public sealed record CashNotice(string Kind, int BoxId, Currency? Currency = null, decimal Amount = 0, DateTime? CountedAt = null, int? UsedBoxId = null);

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

/// <summary>A document sent twice (a second click, an answer that was lost) is recorded once (A1).</summary>
internal static class Requests
{
    /// <summary>
    /// The document already made with this request id, or null. Call it first in the transaction: the same id sent twice at
    /// once waits for the first one.
    /// </summary>
    public static async Task<int?> FirstAsync<T>(GymDbContext db, Guid? requestId, CancellationToken ct)
        where T : class, IRequested
    {
        if (requestId is not { } id)
        {
            return null;
        }

        var key = id.ToString();
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(7303, hashtext({key}))", ct);
        return await db.Set<T>().AsNoTracking().Where(r => r.RequestId == id).Select(r => (int?)r.Id).FirstOrDefaultAsync(ct);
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
    public const int CashCollections = 10;
    public const int CakeOrders = 11;
}
