namespace Gym.Infrastructure.Services;

/// <summary>
/// Shifts of a cash box (the tills and, since A1, the reception): open, close with the cash counted per currency, hand over
/// to the next one, and the summary. A person has one open shift per box. The expected cash is what the box holds at that
/// moment (<see cref="CashBook.BalanceAtAsync"/>), whoever's shift moved the money, so two shifts on one box are both
/// counted against the box, and a count that arrives late is compared with the balance at its own time.
/// </summary>
public sealed class ShiftService(GymDbContext db, GymClock clock, SettingsService settings, CurrencyService currencies)
{
    private readonly CashBook book = new(db, clock);

    /// <summary>Opens a shift on the cafeteria's box, or returns the cashier's shift that is already open there.</summary>
    public Task<ShiftDto> OpenAsync(OpenShiftRequest request, int cashierId, CancellationToken ct = default) =>
        OpenAsync(request, cashierId, AccountingIds.CafeteriaSection, ct);

    /// <summary>
    /// Opens a shift, or returns the cashier's shift that is already open on the box. The box is the one asked for, else the
    /// section's. With an opening counted per currency (A1) a difference with what the box held is recorded; one amount from
    /// an older app only says what a box holds that was never counted, otherwise the shift starts with what the box holds.
    /// </summary>
    /// <param name="refuseBox">Online: 403 <c>box_not_allowed</c> for a box this login may not use (a station's shift goes to the section's).</param>
    public async Task<ShiftDto> OpenAsync(OpenShiftRequest request, int cashierId, int sectionId, CancellationToken ct = default, bool refuseBox = false)
    {
        ArgumentNullException.ThrowIfNull(request);
        var station = Guard.Required(request.Station, "Station", CheckIn.StationMaxLength);
        var currency = await settings.GetInputCurrencyAsync(ct);
        var counted = request.Opening is { } typed ? CashBook.Check(typed, "Opening cash") : null;
        var openingCash = CurrencyRules.CheckAmount(request.OpeningCash, currency, "Opening cash");
        await using var transaction = await Transactions.BeginAsync(db, ct);
        await LockCashierAsync(db, cashierId, ct);
        var box = await book.TillBoxAsync(request.CashBoxId, cashierId, sectionId, ct);
        if (refuseBox && request.CashBoxId is { } wanted && wanted != box)
        {
            throw await db.CashBoxes.AnyAsync(b => b.Id == wanted, ct)
                ? new ForbiddenException("box_not_allowed", "The manager has not allowed this cash box for this login.")
                : new NotFoundException("cash_box_not_found", $"Cash box {wanted} does not exist.");
        }

        var shift = await db.Shifts.FirstOrDefaultAsync(s => s.CashierId == cashierId && s.ClosedAt == null && (s.CashBoxId == box || s.CashBoxId == null), ct);
        if (shift is null)
        {
            await LockBoxAsync(box, ct);
            var now = clock.UtcNow;
            var held = await book.BalanceAtAsync(box, now, ct: ct);
            var opening = counted ?? held;

            // An app from before A1 on a box that was never counted: its amount says what is in there.
            var onlyAmount = counted is null && openingCash > 0 && !await book.WasCountedAsync(box, currency, ct: ct);
            shift = new Shift
            {
                CashierId = cashierId,
                Station = station,
                OpeningCash = onlyAmount ? openingCash : Worth(opening, await currencies.ConverterAsync(currency, ct), now),
                CashCurrency = currency,
                OpenedAt = now,
                CashBoxId = box,
                OpeningUsd = onlyAmount ? null : opening.Usd,
                OpeningSyp = onlyAmount ? null : opening.Syp,
                OpeningCounted = counted is not null,
            };
            if (counted is not null && db.Scope == ModelScope.Server)
            {
                await CountOpeningAsync(shift, box, counted.Minus(held), cashierId, ct);
            }
            else
            {
                db.Shifts.Add(shift);
            }

            await HoldAsync(box, cashierId, ct);
            await db.SaveChangesOrConflictAsync(ct);
        }

        await transaction.CommitAsync(ct);
        return await GetAsync(shift.Id, ct);
    }

    /// <summary>The shift of a first sale without one: it starts with what the box holds. Its cash is in the currency of the prices.</summary>
    internal static async Task<Shift> StartAsync(CashBook book, CurrencyService currencies, int cashierId, string station, int boxId, Currency currency, DateTime now, CancellationToken ct)
    {
        var opening = await book.BalanceAtAsync(boxId, now, ct: ct);
        return new Shift
        {
            CashierId = cashierId,
            Station = station,
            OpenedAt = now,
            CashCurrency = currency,
            CashBoxId = boxId,
            OpeningUsd = opening.Usd,
            OpeningSyp = opening.Syp,
            OpeningCash = opening.IsZero ? 0 : Worth(opening, await currencies.ConverterAsync(currency, ct), now),
        };
    }

    /// <summary>Locks the cashier's staff row until the transaction ends (serializes his shift opening; rows that point to him can still be added).</summary>
    internal static Task LockCashierAsync(GymDbContext db, int cashierId, CancellationToken ct) =>
        Locks.IsPostgres(db)
            ? db.Database.ExecuteSqlAsync($"SELECT 1 FROM staff WHERE id = {cashierId} FOR NO KEY UPDATE", ct)
            : Task.CompletedTask;

    /// <summary>Counts of a box run one after the other, and wait for the movements that are being saved.</summary>
    private Task LockBoxAsync(int boxId, CancellationToken ct) =>
        Locks.IsPostgres(db)
            ? db.Database.ExecuteSqlAsync($"SELECT 1 FROM cash_boxes WHERE id = {boxId} FOR NO KEY UPDATE", ct)
            : Task.CompletedTask;

    /// <summary>The cashier's open shift on a box (null: on any box, the newest one).</summary>
    public async Task<ShiftDto?> GetCurrentAsync(int cashierId, int? cashBoxId = null, CancellationToken ct = default) =>
        (await ListAsync(
            db.Shifts.AsNoTracking()
                .Where(s => s.CashierId == cashierId && s.ClosedAt == null && (cashBoxId == null || s.CashBoxId == cashBoxId || s.CashBoxId == null))
                .OrderByDescending(s => s.OpenedAt).ThenByDescending(s => s.Id),
            ct)).FirstOrDefault();

    public async Task<ShiftDto> GetAsync(int id, CancellationToken ct = default) =>
        (await ListAsync(db.Shifts.AsNoTracking().Where(s => s.Id == id), ct)).SingleOrDefault()
        ?? throw new NotFoundException("shift_not_found", $"Shift {id} does not exist.");

    /// <summary>Closes a shift online: a cashier closes his own shift; an admin can close any. The server records it now.</summary>
    public Task<ShiftSummaryDto> CloseAsync(int id, CloseShiftRequest request, int staffId, bool isAdmin, CancellationToken ct = default) =>
        CloseAsync(id, request, staffId, isAdmin, null, ct);

    /// <summary>
    /// Closes a shift at this clock's time. <paramref name="options"/> (H2, the outbox op <c>shift.close</c>): made offline
    /// on a cafeteria PC, and when the server got it (null on the PC itself: not sent yet). Without options: an online close,
    /// recorded at once.
    /// </summary>
    public async Task<ShiftSummaryDto> CloseAsync(int id, CloseShiftRequest request, int staffId, bool isAdmin, ShiftCloseOptions? options, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await Transactions.BeginAsync(db, ct);
        var shift = await db.Shifts.FindAsync([id], ct) ?? throw new NotFoundException("shift_not_found", $"Shift {id} does not exist.");
        EnsureCanSee(shift.CashierId, staffId, isAdmin);
        if (request.Note is { Length: > Shift.NoteMaxLength })
        {
            throw new DomainException("validation", $"Note can be at most {Shift.NoteMaxLength} characters.");
        }

        if (request.HandToStaffId is { } next && !await db.Staff.AnyAsync(s => s.Id == next, ct))
        {
            throw new NotFoundException("staff_not_found", $"Staff member {next} does not exist.");
        }

        if (shift.CashBoxId is { } locked)
        {
            await LockBoxAsync(locked, ct);
        }

        // A1: what was counted per currency (an app from before A1 sends one amount), against what the box holds now.
        var now = clock.UtcNow;
        var typed = request.Counted is { } amounts ? CashBook.Check(amounts, "The closing cash") : null;
        var before = await GetSummaryAsync(id, staffId, isAdmin, now, ct);
        var expected = before.Cash!.Expected;
        var missing = await book.MissingAsync(shift, ct);
        shift.Close(request.ClosingCash ?? (typed is null ? (decimal?)null : await WorthAsync(typed, shift.CashCurrency, ct)), request.Note, now);
        var counted = typed ?? (request.ClosingCash is { } cash ? ShiftCashRules.CountedFrom(cash, before.ExpectedCash, shift.CashCurrency, expected) : null);
        shift.ClosingUsd = counted?.Usd;
        shift.ClosingSyp = counted?.Syp;
        shift.HandedToId = request.HandToStaffId;
        shift.StockCountId = await StockCountAsync(request.StockCountId, options, ct);
        shift.ClosedOffline = options?.Offline ?? false;
        shift.CloseSyncedAt = options is null ? shift.ClosedAt : options.SyncedAt;
        if (shift.CashBoxId is { } box)
        {
            (shift.ExpectedUsd, shift.ExpectedSyp) = (expected.Usd, expected.Syp);
            if (counted is not null && db.Scope == ModelScope.Server)
            {
                await CountAsync(shift, box, missing, counted.Minus(expected), staffId, ct);
            }

            if (request.HandToStaffId is { } holder)
            {
                await HoldAsync(box, holder, ct);
            }
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetSummaryAsync(id, staffId, isAdmin, ct);
    }

    /// <summary>The stock count of a handover: online it must exist; a station's close is never refused for it.</summary>
    private async Task<int?> StockCountAsync(int? id, ShiftCloseOptions? options, CancellationToken ct)
    {
        if (id is null || db.Scope != ModelScope.Server || await db.StockCounts.AnyAsync(c => c.Id == id, ct))
        {
            return id;
        }

        if (options is null)
        {
            throw new NotFoundException("stock_count_not_found", $"Stock count {id} does not exist.");
        }

        return null;
    }

    /// <summary>
    /// The count of a close, on the server: <paramref name="difference"/> with what the box held is a visible movement at the
    /// time of the close. The first count ever of a box in a currency sets its opening balance instead: what an older app
    /// typed at the opening (<paramref name="missing"/>), else the whole difference.
    /// </summary>
    private async Task CountAsync(Shift shift, int boxId, CurrencyAmounts missing, CurrencyAmounts difference, int staffId, CancellationToken ct)
    {
        foreach (var currency in CashBook.Currencies)
        {
            var rest = missing.In(currency) + difference.In(currency);
            if (!shift.OpeningCounted && !await book.WasCountedAsync(boxId, currency, shift.Id, ct))
            {
                var first = missing.In(currency) != 0 ? missing.In(currency) : rest;
                rest -= first;
                if (first != 0)
                {
                    await book.AddAsync(
                        boxId, CashMovementType.OpeningBalance, currency, first, staffId, clock.ToLocalDate(shift.OpenedAt), shiftId: shift.Id, at: shift.OpenedAt, ct: ct);
                }
            }

            if (rest != 0)
            {
                await book.AddAsync(
                    boxId, CashMovementType.CountDifference, currency, rest, staffId, shiftId: shift.Id, at: shift.ClosedAt, countOf: shift.Id, ct: ct);
            }
        }
    }

    /// <summary>
    /// A shift opened with a count per currency, on the server: the box holds what was counted (the first time ever as its
    /// opening balance, later with a visible difference). Saves the shift.
    /// </summary>
    private async Task CountOpeningAsync(Shift shift, int boxId, CurrencyAmounts difference, int staffId, CancellationToken ct)
    {
        var types = new Dictionary<Currency, CashMovementType>();
        foreach (var currency in CashBook.Currencies.Where(c => difference.In(c) != 0))
        {
            types[currency] = await book.WasCountedAsync(boxId, currency, ct: ct) ? CashMovementType.CountDifference : CashMovementType.OpeningBalance;
        }

        db.Shifts.Add(shift);
        await db.SaveChangesOrConflictAsync(ct);
        foreach (var (currency, type) in types)
        {
            await book.AddAsync(
                boxId, type, currency, difference.In(currency), staffId, clock.ToLocalDate(shift.OpenedAt), shiftId: shift.Id, at: shift.OpenedAt, countOf: shift.Id, ct: ct);
        }
    }

    /// <summary>The box is on this person's name now.</summary>
    private async Task HoldAsync(int boxId, int staffId, CancellationToken ct)
    {
        if (await db.CashBoxes.FirstOrDefaultAsync(b => b.Id == boxId, ct) is { } box)
        {
            box.HolderId = staffId;
        }
    }

    /// <summary>Both currencies as one amount in <paramref name="currency"/>.</summary>
    private async Task<decimal> WorthAsync(CurrencyAmounts amounts, Currency currency, CancellationToken ct) =>
        Worth(amounts, await currencies.ConverterAsync(currency, ct), clock.UtcNow);

    private static decimal Worth(CurrencyAmounts amounts, MoneyConverter money, DateTime at) =>
        money.Amount(Currency.Usd, amounts.Usd, null, at) + money.Amount(Currency.Syp, amounts.Syp, null, at);

    /// <summary>
    /// The shift a close operation means (H2): <paramref name="shiftId"/> when it is a server shift (above 0), otherwise the
    /// cashier's open shift (one opened on a cafeteria PC while offline has no server id yet), the one on the PC's box
    /// (<paramref name="cashBoxId"/>) first.
    /// </summary>
    public async Task<int> ShiftToCloseAsync(int? shiftId, int cashierId, int? cashBoxId = null, CancellationToken ct = default)
    {
        if (shiftId is { } given && given > 0)
        {
            return given;
        }

        return await db.Shifts.AsNoTracking()
                   .Where(s => s.CashierId == cashierId && s.ClosedAt == null)
                   .OrderByDescending(s => s.CashBoxId == cashBoxId).ThenByDescending(s => s.OpenedAt)
                   .Select(s => (int?)s.Id)
                   .FirstOrDefaultAsync(ct)
               ?? throw new NotFoundException("no_open_shift", "This cashier has no open shift to close.");
    }

    /// <summary>
    /// The shift's figures in its cash currency. A sale recorded in the other currency (the input currency changed while
    /// the shift was open) counts at what it is worth in the shift's currency (<see cref="MoneyConverter"/>). The box:
    /// expected = what it holds now (kept at the close), in and out = everything that moved in it during the shift, opening =
    /// what it held before that.
    /// </summary>
    public Task<ShiftSummaryDto> GetSummaryAsync(int id, int staffId, bool isAdmin, CancellationToken ct = default) =>
        GetSummaryAsync(id, staffId, isAdmin, clock.UtcNow, ct);

    private async Task<ShiftSummaryDto> GetSummaryAsync(int id, int staffId, bool isAdmin, DateTime now, CancellationToken ct)
    {
        var shift = await GetAsync(id, ct);
        EnsureCanSee(shift.CashierId, staffId, isAdmin);

        // A reception PC has no sales (its shifts take subscriptions).
        var hasSales = db.Scope != ModelScope.Reception;

        // A close made offline before a sale the server already had in the shift: the sale is not in the count.
        var sales = !hasSales ? [] : await db.Sales.AsNoTracking()
            .Where(s => s.ShiftId == id && (s.Shift!.ExpectedUsd == null || s.At <= s.Shift.ClosedAt))
            .Select(s => new ShiftSale(
                s.Id, s.At, s.Total, s.PriceCurrency, s.Currency, s.PaidAmount, s.ExchangeRate, s.CashBoxId, s.DebtorName != null, s.PaymentMethodId))
            .ToListAsync(ct);
        var lines = !hasSales ? [] : await db.SaleLines.AsNoTracking()
            .Where(l => l.Sale!.ShiftId == id && (l.Sale.Shift!.ExpectedUsd == null || l.Sale.At <= l.Sale.Shift.ClosedAt))
            .Select(l => new ShiftSaleLine(l.Id, l.SaleId, l.ProductId, l.Product!.NameEn, l.Product.NameAr, l.Quantity * l.PackQuantity, l.LineTotal, l.Product.Unit))
            .ToListAsync(ct);
        var row = await db.Shifts.AsNoTracking().SingleAsync(s => s.Id == id, ct);
        var (openedAt, closedAt, end) = (row.OpenedAt, row.ClosedAt, row.ClosedAt ?? now);

        // What moved in the box during the shift, in any shift; not its own counts, and not what came in after a count that had
        // it. The difference found when the boxes were emptied during the shift (A2) is no count of the shift: it is a line, and
        // a sale that came in after that count shows together with the equal difference that keeps the count.
        var movements = row.CashBoxId is not { } boxId ? [] : await db.CashMovements.AsNoTracking()
            .Where(m => m.CashBoxId == boxId && m.Type != CashMovementType.OpeningBalance && (m.AdjustsId == null || m.CollectionId != null)
                        && !db.CashMovements.Any(a => a.AdjustsId == m.Id && (a.CollectionId == null || a.At > end))
                        && (m.ShiftId == id
                            ? (m.Type != CashMovementType.CountDifference || m.CollectionId != null) && m.At <= end
                            : m.At > openedAt && (closedAt == null ? m.At <= end : m.At < closedAt)))
            .Select(m => new ShiftMovement(m.Type, m.Currency, m.Amount, m.ExchangeRate, m.At, m.SaleId, m.ReversesId != null))
            .ToListAsync(ct);
        var money = sales.Any(s => s.PriceCurrency != shift.CashCurrency) || movements.Any(m => m.Currency != shift.CashCurrency)
            ? await currencies.ConverterAsync(shift.CashCurrency, ct)
            : new MoneyConverter(shift.CashCurrency);
        var values = sales.ToDictionary(
            s => s.Id,
            s => (Sale: s, Value: money.Payment(s.PriceCurrency, s.Total, s.Currency, s.PaidAmount, s.ExchangeRate, s.At)));
        var products = lines
            .GroupBy(l => l.SaleId)
            .SelectMany(g =>
            {
                var own = g.OrderBy(l => l.Id).ToList();
                return own.Zip(PurchaseMath.LineValues(own.Select(l => l.LineTotal).ToList(), values[g.Key].Value, money.Target), (line, value) => (Line: line, Value: value));
            })
            .GroupBy(l => l.Line.ProductId)
            .Select(g => new ProductSalesDto(g.Key, g.First().Line.NameEn, g.First().Line.NameAr, QuantityRules.Trim(g.Sum(l => l.Line.Goods)), g.Sum(l => l.Value), g.First().Line.Unit))
            .OrderByDescending(p => p.Total).ThenBy(p => p.NameEn)
            .ToList();

        var salesTotal = values.Values.Sum(v => v.Value);

        // A1: only cash is in the drawer. A sale from before A1 has no box: it was cash unless it had another payment method.
        var nonCashMethods = sales.Any(s => s.CashBoxId is null && !s.OnAccount && s.PaymentMethodId is not null)
            ? (await db.PaymentMethods.AsNoTracking().Where(m => m.Code != PaymentMethodCodes.Cash).Select(m => m.Id).ToListAsync(ct)).ToHashSet()
            : [];
        bool Unboxed(ShiftSale s) => !s.OnAccount && s.CashBoxId is null && !(s.PaymentMethodId is { } method && nonCashMethods.Contains(method));
        bool InDrawer(ShiftSale s) => Unboxed(s) || (!s.OnAccount && s.CashBoxId is { } b && b == shift.CashBoxId);
        var drawer = sales.Where(InDrawer).ToDictionary(s => s.Id);
        var onAccount = sales.Where(s => s.OnAccount).Sum(s => values[s.Id].Value);
        var cashSales = drawer.Keys.Sum(k => values[k].Value);

        // The other cash of the shift: subscriptions, vouchers, transfers, refunds, other shifts' sales in this box.
        var moving = movements.Where(m => m is { Type: CashMovementType.Sale, Reverses: false, SaleId: not null }).Select(m => m.SaleId!.Value).ToHashSet();
        var others = movements
            .Where(m => m.Type != CashMovementType.Sale || m.Reverses || m.SaleId is not { } saleId || !drawer.ContainsKey(saleId))
            .Sum(m => money.Amount(m.Currency, m.Amount, m.Rate, m.At));
        var ownSales = drawer.Values.Where(s => Unboxed(s) || moving.Contains(s.Id)).Sum(s => values[s.Id].Value);
        var moved = movements.Select(m => (m.Type, m.Currency, m.Amount))
            .Concat(sales.Where(Unboxed).Select(s => (CashMovementType.Sale, s.Currency, s.PaidAmount)))
            .ToList();
        var typed = shift.Opening ?? CurrencyAmounts.Of(shift.CashCurrency, shift.OpeningCash);
        var (inShift, cashLines) = ShiftCashRules.Of(CurrencyAmounts.Zero, moved, null, withCounts: true);
        var expected = CashBook.Expected(row)
                       ?? (row.ClosedAt is null && row.CashBoxId is { } open
                           ? (await book.BalanceAtAsync(open, now, ct: ct)).Plus(await book.MissingAsync(row, ct))
                           : typed.Plus(inShift.Expected)); // closed before A1
        var opening = expected.Minus(inShift.Expected);
        var expectedCash = (opening == typed ? shift.OpeningCash : await WorthAsync(opening, shift.CashCurrency, ct)) + ownSales + others;
        var counted = shift.Counted;
        if (counted is null && shift.ClosingCash is { } closing)
        {
            counted = ShiftCashRules.CountedFrom(closing, expectedCash, shift.CashCurrency, expected);
        }

        var cash = new ShiftCashDto(
            opening, inShift.In, inShift.Out, expected, counted, counted?.Minus(expected), await OpeningDifferenceAsync(row, ct),
            db.Scope != ModelScope.Server && (row.ClosedAt is null || row.CloseSyncedAt is null));
        var paid = CurrencyTotals.Of(values.Values.Where(v => !v.Sale.OnAccount).Select(v => (v.Sale.Currency, v.Sale.PaidAmount, v.Value)));
        return new ShiftSummaryDto(
            shift, sales.Count, salesTotal, expectedCash, shift.ClosingCash - expectedCash, products, paid, cash, cashLines, salesTotal - cashSales - onAccount, onAccount);
    }

    /// <summary>What was counted at the opening less what the box held then (null: the same, or not counted).</summary>
    private async Task<CurrencyAmounts?> OpeningDifferenceAsync(Shift shift, CancellationToken ct)
    {
        if (!shift.OpeningCounted || shift.ClosedAt == shift.OpenedAt)
        {
            return null;
        }

        var rows = await db.CashMovements.AsNoTracking()
            .Where(m => m.ShiftId == shift.Id && m.Type == CashMovementType.CountDifference && m.AdjustsId == null && m.CollectionId == null && m.At == shift.OpenedAt)
            .Select(m => new { m.Currency, m.Amount })
            .ToListAsync(ct);
        var difference = CurrencyAmounts.Sum(rows.Select(m => (m.Currency, m.Amount)));
        if (rows.Count == 0 && db.Scope != ModelScope.Server && shift is { Id: <= 0, CashBoxId: { } box } && CashBook.Opening(shift) is var opening)
        {
            // Opened offline (A2): the server has not recorded the count yet, so it is what this PC knows (provisional).
            var held = await book.BalanceAtAsync(box, shift.OpenedAt, shift.Id, ct);
            foreach (var currency in CashBook.Currencies)
            {
                if (await book.WasCountedAsync(box, currency, shift.Id, ct))
                {
                    difference = difference.Plus(CurrencyAmounts.Of(currency, opening.In(currency) - held.In(currency)));
                }
            }
        }

        return difference.IsZero ? null : difference;
    }

    private sealed record ShiftSale(
        long Id, DateTime At, decimal Total, Currency PriceCurrency, Currency Currency, decimal PaidAmount, decimal? ExchangeRate, int? CashBoxId, bool OnAccount,
        int? PaymentMethodId);

    private sealed record ShiftSaleLine(long Id, long SaleId, int ProductId, string NameEn, string NameAr, decimal Goods, decimal LineTotal, ProductUnit Unit);

    private sealed record ShiftMovement(CashMovementType Type, Currency Currency, decimal Amount, decimal? Rate, DateTime At, long? SaleId, bool Reverses);

    public async Task<IReadOnlyList<ShiftDto>> ListAsync(DateOnly from, DateOnly to, int? cashierId, CancellationToken ct = default)
    {
        var (start, end) = clock.UtcRange(from, to);
        var query = db.Shifts.AsNoTracking().Where(s => s.OpenedAt >= start && s.OpenedAt < end);
        if (cashierId is { } id)
        {
            query = query.Where(s => s.CashierId == id);
        }

        return await ListAsync(query.OrderByDescending(s => s.OpenedAt).ThenByDescending(s => s.Id), ct);
    }

    private static void EnsureCanSee(int cashierId, int staffId, bool isAdmin)
    {
        if (!isAdmin && cashierId != staffId)
        {
            throw new ForbiddenException("not_your_shift", "This is another cashier's shift.");
        }
    }

    private async Task<List<ShiftDto>> ListAsync(IQueryable<Shift> query, CancellationToken ct) =>
        (await query
            .Select(s => new { Shift = s, CashierName = s.Cashier!.FullName, HandedTo = db.Staff.Where(x => x.Id == s.HandedToId).Select(x => x.FullName).FirstOrDefault() })
            .ToListAsync(ct))
        .Select(r => new ShiftDto(
            r.Shift.Id, r.Shift.CashierId, r.CashierName, r.Shift.Station, r.Shift.OpenedAt, r.Shift.ClosedAt, r.Shift.OpeningCash, r.Shift.ClosingCash, r.Shift.Note,
            r.Shift.CashCurrency, r.Shift.ClosedOffline, r.Shift.CloseSyncedAt, r.Shift.CashBoxId, CashBook.Opening(r.Shift), CashBook.Counted(r.Shift),
            r.Shift.HandedToId, r.HandedTo, r.Shift.StockCountId))
        .ToList();
}

/// <summary>How a shift close came (H2): made offline on a cafeteria PC; when the server got it (null on the PC itself).</summary>
public sealed record ShiftCloseOptions(bool Offline, DateTime? SyncedAt);
