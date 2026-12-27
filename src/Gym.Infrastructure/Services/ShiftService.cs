namespace Gym.Infrastructure.Services;

/// <summary>
/// Shifts of a cash box (the tills and, since A1, the reception): open, close with the cash counted per currency, hand over
/// to the next one, and the summary. The expected cash is the opening plus what went in and out of the shift's box.
/// </summary>
public sealed class ShiftService(GymDbContext db, GymClock clock, SettingsService settings, CurrencyService currencies)
{
    private readonly CashBook book = new(db, clock);

    /// <summary>Opens a shift on the cafeteria's box, or returns the cashier's shift that is already open.</summary>
    public Task<ShiftDto> OpenAsync(OpenShiftRequest request, int cashierId, CancellationToken ct = default) =>
        OpenAsync(request, cashierId, AccountingIds.CafeteriaSection, ct);

    /// <summary>
    /// Opens a shift, or returns the cashier's shift that is already open. The box is the one asked for, else the
    /// section's. With an opening counted per currency (A1) the box's balance follows the count.
    /// </summary>
    public async Task<ShiftDto> OpenAsync(OpenShiftRequest request, int cashierId, int sectionId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var station = Guard.Required(request.Station, "Station", CheckIn.StationMaxLength);
        var currency = await settings.GetInputCurrencyAsync(ct);
        var counted = request.Opening is { } typed ? CashBook.Check(typed, "Opening cash") : null;
        var openingCash = counted is null
            ? CurrencyRules.CheckAmount(request.OpeningCash, currency, "Opening cash")
            : await WorthAsync(counted, currency, ct);
        await using var transaction = await Transactions.BeginAsync(db, ct);
        await LockCashierAsync(db, cashierId, ct);
        var shift = await db.Shifts.FirstOrDefaultAsync(s => s.CashierId == cashierId && s.ClosedAt == null, ct);
        if (shift is null)
        {
            var box = await book.BoxOfPaymentAsync(null, request.CashBoxId, null, sectionId, ct);
            var opening = counted ?? CurrencyAmounts.Of(currency, openingCash);
            shift = new Shift
            {
                CashierId = cashierId,
                Station = station,
                OpeningCash = openingCash,
                CashCurrency = currency,
                OpenedAt = clock.UtcNow,
                CashBoxId = box,
                OpeningUsd = opening.Usd,
                OpeningSyp = opening.Syp,
            };
            db.Shifts.Add(shift);
            await db.SaveChangesOrConflictAsync(ct);
            await HoldAsync(box, cashierId, ct);
            if (counted is not null)
            {
                await AlignAsync(shift, counted, cashierId, ct);
            }

            await db.SaveChangesOrConflictAsync(ct);
        }

        await transaction.CommitAsync(ct);
        return await GetAsync(shift.Id, ct);
    }

    /// <summary>
    /// The shift of a first sale without one: it starts with what the last count left in the box. Its cash is in the
    /// currency of the prices.
    /// </summary>
    internal static async Task<Shift> StartAsync(CashBook book, CurrencyService currencies, int cashierId, string station, int boxId, Currency currency, DateTime now, CancellationToken ct)
    {
        var opening = await book.CarriedAsync(boxId, ct);
        opening = new CurrencyAmounts(Math.Max(0, opening.Usd), Math.Max(0, opening.Syp));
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

    /// <summary>Locks the cashier's staff row until the transaction ends (serializes his shift opening).</summary>
    internal static Task LockCashierAsync(GymDbContext db, int cashierId, CancellationToken ct) =>
        Locks.IsPostgres(db)
            ? db.Database.ExecuteSqlAsync($"SELECT 1 FROM staff WHERE id = {cashierId} FOR UPDATE", ct)
            : Task.CompletedTask;

    public async Task<ShiftDto?> GetCurrentAsync(int cashierId, CancellationToken ct = default) =>
        (await ListAsync(db.Shifts.AsNoTracking().Where(s => s.CashierId == cashierId && s.ClosedAt == null), ct)).FirstOrDefault();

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

        // A1: what was counted per currency (an app from before A1 sends one amount), against what the box should hold.
        var typed = request.Counted is { } amounts ? CashBook.Check(amounts, "The closing cash") : null;
        var before = await GetSummaryAsync(id, staffId, isAdmin, ct);
        var expected = before.Cash!.Expected;
        shift.Close(request.ClosingCash ?? (typed is null ? (decimal?)null : await WorthAsync(typed, shift.CashCurrency, ct)), request.Note, clock.UtcNow);
        var counted = typed ?? (request.ClosingCash is { } cash ? ShiftCashRules.CountedFrom(cash, before.ExpectedCash, shift.CashCurrency, expected) : null);
        shift.ClosingUsd = counted?.Usd;
        shift.ClosingSyp = counted?.Syp;
        shift.HandedToId = request.HandToStaffId;
        shift.StockCountId = request.StockCountId;
        shift.ClosedOffline = options?.Offline ?? false;
        shift.CloseSyncedAt = options is null ? shift.ClosedAt : options.SyncedAt;
        if (shift.CashBoxId is { } box)
        {
            if (counted is not null)
            {
                await CountAsync(shift, box, expected, counted, staffId, ct);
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

    /// <summary>
    /// The count of a close, on the server: the difference is a visible movement of the box. The first count of a box in a
    /// currency also sets what it had before its first movement (its opening balance).
    /// </summary>
    private async Task CountAsync(Shift shift, int boxId, CurrencyAmounts expected, CurrencyAmounts counted, int staffId, CancellationToken ct)
    {
        if (db.Scope != ModelScope.Server)
        {
            return;
        }

        var difference = counted.Minus(expected);
        var missing = expected.Minus(await book.BalanceAsync(boxId, ct));
        var alone = !await OthersOpenAsync(shift, boxId, ct);
        foreach (var currency in CashBook.Currencies)
        {
            if (alone && missing.In(currency) != 0 && !await HasOpeningAsync(boxId, currency, ct))
            {
                await AddOpeningAsync(shift, boxId, currency, missing.In(currency), staffId, ct);
            }

            if (difference.In(currency) != 0)
            {
                await book.AddAsync(boxId, CashMovementType.CountDifference, currency, difference.In(currency), staffId, shiftId: shift.Id, ct: ct);
            }
        }
    }

    /// <summary>A shift opened with a count per currency: the box's balance follows it (the first time as its opening balance).</summary>
    private async Task AlignAsync(Shift shift, CurrencyAmounts counted, int staffId, CancellationToken ct)
    {
        if (db.Scope != ModelScope.Server || shift.CashBoxId is not { } boxId || await OthersOpenAsync(shift, boxId, ct))
        {
            return;
        }

        var difference = counted.Minus(await book.BalanceAsync(boxId, ct));
        foreach (var currency in CashBook.Currencies.Where(c => difference.In(c) != 0))
        {
            if (await HasOpeningAsync(boxId, currency, ct))
            {
                await book.AddAsync(boxId, CashMovementType.CountDifference, currency, difference.In(currency), staffId, shiftId: shift.Id, ct: ct);
            }
            else
            {
                await AddOpeningAsync(shift, boxId, currency, difference.In(currency), staffId, ct);
            }
        }
    }

    private Task<bool> OthersOpenAsync(Shift shift, int boxId, CancellationToken ct) =>
        db.Shifts.AnyAsync(s => s.Id != shift.Id && s.CashBoxId == boxId && s.ClosedAt == null, ct);

    private Task<bool> HasOpeningAsync(int boxId, Currency currency, CancellationToken ct) =>
        db.CashMovements.AnyAsync(m => m.CashBoxId == boxId && m.Currency == currency && m.Type == CashMovementType.OpeningBalance, ct);

    private async Task AddOpeningAsync(Shift shift, int boxId, Currency currency, decimal amount, int staffId, CancellationToken ct)
    {
        var opening = await book.AddAsync(
            boxId, CashMovementType.OpeningBalance, currency, amount, staffId, clock.ToLocalDate(shift.OpenedAt), shiftId: shift.Id, ct: ct);
        opening.At = shift.OpenedAt;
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
    /// cashier's open shift (one opened on a cafeteria PC while offline has no server id yet).
    /// </summary>
    public async Task<int> ShiftToCloseAsync(int? shiftId, int cashierId, CancellationToken ct = default)
    {
        if (shiftId is { } given && given > 0)
        {
            return given;
        }

        return await db.Shifts.AsNoTracking()
                   .Where(s => s.CashierId == cashierId && s.ClosedAt == null)
                   .Select(s => (int?)s.Id)
                   .FirstOrDefaultAsync(ct)
               ?? throw new NotFoundException("no_open_shift", "This cashier has no open shift to close.");
    }

    /// <summary>
    /// The shift's figures in its cash currency. A sale recorded in the other currency (the input currency changed while
    /// the shift was open) counts at what it is worth in the shift's currency (<see cref="MoneyConverter"/>).
    /// </summary>
    public async Task<ShiftSummaryDto> GetSummaryAsync(int id, int staffId, bool isAdmin, CancellationToken ct = default)
    {
        var shift = await GetAsync(id, ct);
        EnsureCanSee(shift.CashierId, staffId, isAdmin);

        // A reception PC has no sales (its shifts take subscriptions).
        var hasSales = db.Scope != ModelScope.Reception;
        var sales = !hasSales ? [] : await db.Sales.AsNoTracking()
            .Where(s => s.ShiftId == id)
            .Select(s => new ShiftSale(
                s.Id, s.At, s.Total, s.PriceCurrency, s.Currency, s.PaidAmount, s.ExchangeRate, s.CashBoxId, s.DebtorName != null, s.PaymentMethodId))
            .ToListAsync(ct);
        var lines = !hasSales ? [] : await db.SaleLines.AsNoTracking()
            .Where(l => l.Sale!.ShiftId == id)
            .Select(l => new ShiftSaleLine(l.SaleId, l.ProductId, l.Product!.NameEn, l.Product.NameAr, l.Quantity, l.LineTotal))
            .ToListAsync(ct);
        var movements = shift.CashBoxId is not { } boxId ? [] : (await db.CashMovements.AsNoTracking()
                .Where(m => m.ShiftId == id && m.CashBoxId == boxId)
                .Select(m => new ShiftMovement(m.Type, m.Currency, m.Amount, m.ExchangeRate, m.At, m.SaleId, m.ReversesId != null))
                .ToListAsync(ct))
            .Where(m => ShiftCashRules.IsShiftCash(m.Type))
            .ToList();
        var money = sales.Any(s => s.PriceCurrency != shift.CashCurrency) || movements.Any(m => m.Currency != shift.CashCurrency)
            ? await currencies.ConverterAsync(shift.CashCurrency, ct)
            : new MoneyConverter(shift.CashCurrency);
        var values = sales.ToDictionary(
            s => s.Id,
            s => (Sale: s, Value: money.Payment(s.PriceCurrency, s.Total, s.Currency, s.PaidAmount, s.ExchangeRate, s.At)));
        var products = lines
            .GroupBy(l => l.ProductId)
            .Select(g => new ProductSalesDto(
                g.Key,
                g.First().NameEn,
                g.First().NameAr,
                g.Sum(l => l.Quantity),
                g.Sum(l =>
                {
                    var sale = values[l.SaleId].Sale;
                    return money.Amount(sale.PriceCurrency, l.LineTotal, sale.ExchangeRate, sale.At);
                })))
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

        // The other cash of the shift: subscriptions, vouchers, transfers, refunds, another till's sale paid into this box.
        var others = movements
            .Where(m => m.Type != CashMovementType.Sale || m.Reverses || m.SaleId is not { } saleId || !drawer.ContainsKey(saleId))
            .Sum(m => money.Amount(m.Currency, m.Amount, m.Rate, m.At));
        var expectedCash = shift.OpeningCash + cashSales + others;
        var opening = shift.Opening ?? CurrencyAmounts.Of(shift.CashCurrency, shift.OpeningCash);
        var moved = movements.Select(m => (m.Type, m.Currency, m.Amount))
            .Concat(sales.Where(Unboxed).Select(s => (CashMovementType.Sale, s.Currency, s.PaidAmount)))
            .ToList();
        var counted = shift.Counted;
        if (counted is null && shift.ClosingCash is { } closing)
        {
            counted = ShiftCashRules.CountedFrom(closing, expectedCash, shift.CashCurrency, ShiftCashRules.Of(opening, moved, null).Cash.Expected);
        }

        var (cash, cashLines) = ShiftCashRules.Of(opening, moved, counted);
        var paid = CurrencyTotals.Of(values.Values.Where(v => !v.Sale.OnAccount).Select(v => (v.Sale.Currency, v.Sale.PaidAmount, v.Value)));
        return new ShiftSummaryDto(
            shift, sales.Count, salesTotal, expectedCash, shift.ClosingCash - expectedCash, products, paid, cash, cashLines, salesTotal - cashSales - onAccount, onAccount);
    }

    private sealed record ShiftSale(
        long Id, DateTime At, decimal Total, Currency PriceCurrency, Currency Currency, decimal PaidAmount, decimal? ExchangeRate, int? CashBoxId, bool OnAccount,
        int? PaymentMethodId);

    private sealed record ShiftSaleLine(long SaleId, int ProductId, string NameEn, string NameAr, int Quantity, decimal LineTotal);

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
