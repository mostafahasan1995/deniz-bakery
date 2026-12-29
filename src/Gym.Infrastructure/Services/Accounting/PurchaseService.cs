namespace Gym.Infrastructure.Services;

/// <summary>
/// Suppliers, purchase bills and returns (A1). A bill adds its goods to a warehouse and its total to what we owe, in the
/// bill's currency; it is paid now, later or in parts by payment vouchers. A return takes goods out and lowers the debt. A
/// mistake is cancelled with a reason (the goods go back, the bill stays in the list). Server only.
/// </summary>
public sealed class PurchaseService(GymDbContext db, GymClock clock)
{
    private readonly CashBook book = new(db, clock);

    // Suppliers

    public async Task<IReadOnlyList<SupplierDto>> SuppliersAsync(bool includeInactive, CancellationToken ct = default) =>
        await ToDtosAsync(await db.Suppliers.AsNoTracking().Where(s => includeInactive || s.IsActive).OrderBy(s => s.Name).ThenBy(s => s.Id).ToListAsync(ct), ct);

    public async Task<SupplierDto> CreateSupplierAsync(SaveSupplierRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var supplier = new Supplier { CreatedAt = clock.UtcNow };
        Apply(supplier, request);
        if (supplier.OpeningUsd != 0 || supplier.OpeningSyp != 0)
        {
            await MonthGuard.EnsureOpenAsync(db, ct, clock.Today);
        }

        db.Suppliers.Add(supplier);
        await db.SaveChangesOrConflictAsync(ct);
        return (await ToDtosAsync([supplier], ct))[0];
    }

    public async Task<SupplierDto> UpdateSupplierAsync(int id, SaveSupplierRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var supplier = await db.Suppliers.FindAsync([id], ct) ?? throw SupplierNotFound(id);
        var before = (supplier.OpeningUsd, supplier.OpeningSyp);
        Apply(supplier, request);
        if (before != (supplier.OpeningUsd, supplier.OpeningSyp))
        {
            await MonthGuard.EnsureOpenAsync(db, ct, clock.ToLocalDate(supplier.CreatedAt)); // the day it counts on
        }

        await db.SaveChangesOrConflictAsync(ct);
        return (await ToDtosAsync([supplier], ct))[0];
    }

    public async Task<SupplierStatementDto> StatementAsync(int id, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        HrService.CheckRange(from, to, CashBoxService.MaxReportDays);
        var supplier = await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw SupplierNotFound(id);
        var (opening, closing, entries) = AccountStatementRules.Build((await EntriesAsync([supplier], ct))[id], from, to);
        return new SupplierStatementDto((await ToDtosAsync([supplier], ct))[0], from, to, opening, closing, entries);
    }

    // Bills

    public async Task<IReadOnlyList<PurchaseSummaryDto>> ListAsync(DateOnly? from, DateOnly? to, int? supplierId, bool unpaidOnly, CancellationToken ct = default)
    {
        var rows = await SummariesAsync(
            db.Purchases.AsNoTracking()
                .Where(p => (from == null || p.Date >= from) && (to == null || p.Date <= to) && (supplierId == null || p.SupplierId == supplierId))
                .OrderByDescending(p => p.Date).ThenByDescending(p => p.Id)
                .Take(5000),
            ct);
        return unpaidOnly ? rows.Where(p => p.Remaining > 0).ToList() : rows;
    }

    public async Task<PurchaseBillDto> GetAsync(int id, CancellationToken ct = default)
    {
        var bill = await db.Purchases.AsNoTracking().Include(p => p.Lines).ThenInclude(l => l.Product).FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw PurchaseNotFound(id);
        var summary = (await SummariesAsync(db.Purchases.AsNoTracking().Where(p => p.Id == id), ct)).Single();
        var by = await db.Staff.AsNoTracking().Where(s => s.Id == bill.CreatedById).Select(s => s.FullName).FirstOrDefaultAsync(ct) ?? "";
        var lines = bill.Lines
            .OrderBy(l => l.Id)
            .Select(l => new PurchaseLineDto(
                l.ProductId, l.Product!.NameEn, l.Product.NameAr, l.Product.Unit, QuantityRules.Trim(l.Quantity), QuantityRules.Trim(l.UnitCost), l.LineTotal))
            .ToList();
        return new PurchaseBillDto(
            summary, lines, lines.Sum(l => l.LineTotal), bill.Discount, bill.Note, by, bill.CreatedAt, await new VoucherService(db, clock).OfBillAsync(id, ct), bill.ReturnOfId,
            bill.ExchangeRate);
    }

    /// <summary>A new bill, with what is paid on it now (a payment voucher linked to it).</summary>
    public async Task<(AccountingResult<PurchaseBillDto> Result, IReadOnlyList<int> Products)> CreateBillAsync(CreatePurchaseBillRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await Transactions.BeginAsync(db, ct);
        if (await Requests.FirstAsync<Purchase>(db, request.RequestId, ct) is { } first)
        {
            return (new AccountingResult<PurchaseBillDto>(await GetAsync(first, ct), []), []);
        }

        var bill = await AddAsync(
            new Purchase
            {
                RequestId = request.RequestId,
                Kind = PurchaseKind.Bill,
                SupplierId = request.SupplierId,
                Currency = request.Currency,
                WarehouseId = request.WarehouseId,
                SectionId = request.SectionId,
                Date = request.Date ?? clock.Today,
                Discount = request.Discount,
                SupplierBillNo = Guard.Optional(request.SupplierBillNo, "Bill number", Purchase.SupplierBillNoMaxLength),
                Note = Guard.Optional(request.Note, "Note", Purchase.NoteMaxLength),
            },
            request.Lines, null, staffId, ct);
        IReadOnlyList<AccountingWarningDto> warnings = [];
        if (request.Payment is { Amount: not 0 } payment)
        {
            await book.EnsureMayPayAsync(payment.CashBoxId, staffId, ct);
            await new VoucherService(db, clock).AddAsync(
                new CreateVoucherRequest(VoucherPurpose.SupplierPayment, payment.CashBoxId, payment.Currency, payment.Amount, bill.Date, BillId: bill.Id), staffId, ct);
            warnings = await book.WarningsAsync(payment.CashBoxId, payment.Currency, ct);
        }

        await transaction.CommitAsync(ct);
        var dto = await GetAsync(bill.Id, ct);
        if (dto.Remaining < 0)
        {
            warnings = [.. warnings, new(AccountingWarningKind.Overpaid, dto.Summary.SupplierName, dto.Summary.SupplierName, -dto.Remaining, dto.Summary.Currency, dto.Id)];
        }

        return (new AccountingResult<PurchaseBillDto>(dto, warnings), ProductsOf(bill));
    }

    /// <summary>
    /// Goods given back: with a bill, in its currency, for its section and, at the bill's own cost, less their share of its
    /// discount. More than was bought is a warning. A cancelled bill takes no return (<c>purchase_cancelled</c>).
    /// </summary>
    public async Task<(AccountingResult<PurchaseBillDto> Result, IReadOnlyList<int> Products)> CreateReturnAsync(
        CreatePurchaseReturnRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await Transactions.BeginAsync(db, ct);
        if (await Requests.FirstAsync<Purchase>(db, request.RequestId, ct) is { } first)
        {
            return (new AccountingResult<PurchaseBillDto>(await GetAsync(first, ct), []), []);
        }

        var of = request.BillId is { } billId ? await LockedAsync(billId, ct) : null;
        if (of is { Kind: not PurchaseKind.Bill })
        {
            throw PurchaseNotFound(of.Id);
        }

        if (of?.CancelledAt is not null)
        {
            throw new ConflictException("purchase_cancelled", "This bill is cancelled: its goods already went back.");
        }

        var back = await AddAsync(
            new Purchase
            {
                RequestId = request.RequestId,
                Kind = PurchaseKind.Return,
                SupplierId = of?.SupplierId ?? request.SupplierId,
                Currency = of?.Currency ?? request.Currency,
                WarehouseId = request.WarehouseId,
                SectionId = of is null ? request.SectionId : of.SectionId,
                Date = request.Date ?? clock.Today,
                Note = Guard.Optional(request.Note, "Note", Purchase.NoteMaxLength),
                ReturnOfId = of?.Id,
            },
            request.Lines, of, staffId, ct);
        await transaction.CommitAsync(ct);
        IReadOnlyList<AccountingWarningDto> warnings =
        [
            .. await WarehouseService.WarningsAsync(db, back.WarehouseId, ProductsOf(back), ct),
            .. of is null ? [] : await ReturnWarningsAsync(of, back, ct),
        ];
        return (new AccountingResult<PurchaseBillDto>(await GetAsync(back.Id, ct), warnings), ProductsOf(back));
    }

    /// <summary>The bill with its items; a return and a cancel of the same bill wait for each other.</summary>
    private async Task<Purchase> LockedAsync(int id, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM purchases WHERE id = {id} FOR NO KEY UPDATE", ct);
        return await db.Purchases.Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw PurchaseNotFound(id);
    }

    /// <summary>The returns of a bill that are not cancelled, with their items.</summary>
    private Task<List<Purchase>> ReturnsAsync(int billId, CancellationToken ct) =>
        db.Purchases.Include(p => p.Lines).Where(p => p.ReturnOfId == billId && p.CancelledAt == null).OrderBy(p => p.Id).ToListAsync(ct);

    /// <summary>The items of a return that now went back in a larger quantity than the bill has (a warning only).</summary>
    private async Task<IReadOnlyList<AccountingWarningDto>> ReturnWarningsAsync(Purchase bill, Purchase back, CancellationToken ct)
    {
        var returned = (await ReturnsAsync(bill.Id, ct)).SelectMany(r => r.Lines).ToList();
        var extra = ProductsOf(back)
            .Select(id => (Id: id, Quantity: returned.Where(l => l.ProductId == id).Sum(l => l.Quantity) - bill.Lines.Where(l => l.ProductId == id).Sum(l => l.Quantity)))
            .Where(x => x.Quantity > 0)
            .ToDictionary(x => x.Id, x => x.Quantity);
        var ids = extra.Keys.ToList();
        return ids.Count == 0
            ? []
            : (await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).OrderBy(p => p.Id).Select(p => new { p.Id, p.NameEn, p.NameAr }).ToListAsync(ct))
                .Select(p => new AccountingWarningDto(AccountingWarningKind.ReturnAboveBought, p.NameEn, p.NameAr, QuantityRules.Trim(extra[p.Id]), Id: p.Id))
                .ToList();
    }

    /// <summary>
    /// Cancels a bill or a return: its goods go back by new stock movements. A bill takes its returns with it. What was paid
    /// on a cancelled bill stays with the supplier as our credit (its vouchers are cancelled on their own).
    /// </summary>
    public async Task<(AccountingResult<PurchaseBillDto> Result, IReadOnlyList<int> Products)> CancelAsync(int id, CancelRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await Transactions.BeginAsync(db, ct);
        var bill = await LockedAsync(id, ct);
        List<Purchase> cancelled = [bill, .. bill is { Kind: PurchaseKind.Bill, CancelledAt: null } ? await ReturnsAsync(id, ct) : []];
        await MonthGuard.EnsureOpenAsync(db, ct, [clock.Today, .. cancelled.Select(p => p.Date)]);
        foreach (var purchase in cancelled)
        {
            CancelRules.Cancel(purchase, request.Reason, staffId, clock.UtcNow);
            MoveGoods(purchase, back: true, staffId, purchase.CancelReason);
        }

        await db.SaveChangesOrConflictAsync(ct);
        await transaction.CommitAsync(ct);
        return (
            new AccountingResult<PurchaseBillDto>(await GetAsync(id, ct), await WarehouseService.WarningsAsync(db, bill.WarehouseId, ProductsOf(bill), ct)),
            cancelled.SelectMany(ProductsOf).Distinct().ToList());
    }

    /// <summary>What was bought over local days (bills less returns), in the input currency.</summary>
    public async Task<PurchasesReportDto> ReportAsync(DateOnly from, DateOnly to, MoneyConverter money, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(money);
        HrService.CheckRange(from, to, CashBoxService.MaxReportDays);
        var rows = await db.Purchases.AsNoTracking()
            .Include(p => p.Supplier).Include(p => p.Lines).ThenInclude(l => l.Product)
            .Where(p => p.CancelledAt == null && p.Date >= from && p.Date <= to)
            .ToListAsync(ct);
        var sections = await db.Sections.AsNoTracking().ToDictionaryAsync(s => s.Id, ct);
        var values = await ValuesAsync(db, rows, money, ct);
        decimal Total(IEnumerable<Purchase> some) => some.Sum(p => values[p.Id]);
        return new PurchasesReportDto(
            from, to, money.Target, rows.Count(p => p.Kind == PurchaseKind.Bill), Total(rows),
            rows.GroupBy(p => p.SupplierId)
                .Select(g => new PurchaseTotalDto(g.Key, g.First().Supplier!.Name, g.First().Supplier!.Name, Total(g)))
                .OrderByDescending(t => t.Total).ThenBy(t => t.NameEn, StringComparer.Ordinal)
                .ToList(),
            rows.GroupBy(p => p.SectionId)
                .Select(g => g.Key is { } section
                    ? new PurchaseTotalDto(section, sections[section].NameEn, sections[section].NameAr, Total(g))
                    : new PurchaseTotalDto(null, "No section", "بلا قسم", Total(g)))
                .OrderByDescending(t => t.Total).ThenBy(t => t.NameEn, StringComparer.Ordinal)
                .ToList(),
            rows.SelectMany(p =>
                {
                    // Each item with its share of the discount and of the value, so the items add up to the total.
                    var lines = p.Lines.OrderBy(l => l.Id).ToList();
                    var seen = 0m;
                    return lines
                        .Zip(PurchaseMath.NetLines(lines.Select(l => l.LineTotal).ToList(), p.Discount, p.Currency), (l, net) =>
                        {
                            var value = PurchaseMath.ShareOf(values[p.Id], p.Total, seen, net, money.Target);
                            seen += net;
                            return (Purchase: p, Line: l, Value: value);
                        })
                        .ToList();
                })
                .GroupBy(x => x.Line.ProductId)
                .Select(g =>
                {
                    var product = g.First().Line.Product!;
                    return new PurchaseItemTotalDto(
                        product.Id, product.NameEn, product.NameAr, product.Unit,
                        QuantityRules.Trim(g.Sum(x => x.Purchase.Kind == PurchaseKind.Return ? -x.Line.Quantity : x.Line.Quantity)),
                        g.Sum(x => x.Value));
                })
                .OrderByDescending(t => t.Total).ThenBy(t => t.NameEn, StringComparer.Ordinal)
                .ToList());
    }

    /// <summary>The purchases of the days (by bill date, paid or not, less the returns): section, day and value. For the profit.</summary>
    internal static async Task<List<(int? SectionId, DateOnly Date, decimal Value)>> CostsAsync(GymDbContext db, DateOnly from, DateOnly to, MoneyConverter money, CancellationToken ct)
    {
        var rows = await db.Purchases.AsNoTracking().Where(p => p.CancelledAt == null && p.Date >= from && p.Date <= to).ToListAsync(ct);
        var values = await ValuesAsync(db, rows, money, ct);
        return rows.Select(p => (p.SectionId, p.Date, values[p.Id])).ToList();
    }

    /// <summary>
    /// What each bill (+) and return (−) is worth in <paramref name="money"/>'s currency. A return of a bill is worth its share of
    /// the bill's own value, whatever the rate is when the goods go back: all of them given back cost nothing.
    /// </summary>
    private static async Task<Dictionary<int, decimal>> ValuesAsync(GymDbContext db, IReadOnlyList<Purchase> rows, MoneyConverter money, CancellationToken ct)
    {
        var billIds = rows.Where(p => p.Kind == PurchaseKind.Return).Select(p => p.ReturnOfId).OfType<int>().Distinct().ToList();
        var bills = await db.Purchases.AsNoTracking().Where(p => billIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var returns = (await db.Purchases.AsNoTracking()
                .Where(p => p.ReturnOfId != null && billIds.Contains(p.ReturnOfId.Value) && p.CancelledAt == null)
                .Select(p => new { p.Id, BillId = p.ReturnOfId!.Value, p.Total })
                .ToListAsync(ct))
            .ToLookup(p => p.BillId);
        decimal Own(Purchase p, decimal amount) => money.Amount(p.Currency, amount, p.ExchangeRate, p.Date, p.CreatedAt);
        decimal Value(Purchase p) =>
            p.Kind != PurchaseKind.Return ? Own(p, p.Total)
            : p.ReturnOfId is not { } id || !bills.TryGetValue(id, out var bill) ? -Own(p, p.Total)
            : bill.Total == 0 ? -Own(bill, p.Total)
            : -PurchaseMath.ShareOf(Own(bill, bill.Total), bill.Total, returns[id].Where(r => r.Id < p.Id).Sum(r => r.Total), p.Total, money.Target);
        return rows.ToDictionary(p => p.Id, p => Value(p));
    }

    // The rules

    /// <param name="returnOf">The bill whose goods go back: the return takes their share of its discount.</param>
    private async Task<Purchase> AddAsync(Purchase bill, IReadOnlyList<PurchaseLineRequest>? lines, Purchase? returnOf, int staffId, CancellationToken ct)
    {
        if (lines is null || lines.Count == 0 || lines.Any(l => l is null))
        {
            throw new DomainException("empty_bill", "The bill has no items.");
        }

        Guard.Defined(bill.Currency, "Currency");
        await MonthGuard.EnsureOpenAsync(db, ct, bill.Date);
        if (!await db.Suppliers.AnyAsync(s => s.Id == bill.SupplierId, ct))
        {
            throw SupplierNotFound(bill.SupplierId);
        }

        if (!await db.Warehouses.AnyAsync(w => w.Id == bill.WarehouseId, ct))
        {
            throw WarehouseService.NotFound(bill.WarehouseId);
        }

        if (bill.SectionId is { } section && !await db.Sections.AnyAsync(s => s.Id == section, ct))
        {
            throw CashBoxService.SectionNotFound(section);
        }

        var earlier = returnOf is null ? [] : await ReturnsAsync(returnOf.Id, ct);
        var ids = lines.Select(l => l.ProductId).Distinct().ToList();
        var known = (await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct)).ToHashSet();
        foreach (var line in lines)
        {
            if (!known.Contains(line.ProductId))
            {
                throw ProductService.ProductNotFound(line.ProductId);
            }

            if (line.UnitCost < 0 || line.UnitCost > CurrencyRules.MaxAmount(bill.Currency))
            {
                throw new DomainException("invalid_amount", "The unit cost cannot be negative.");
            }

            var quantity = QuantityRules.CheckPositive(line.Quantity);
            var cost = Math.Round(line.UnitCost, 4, MidpointRounding.AwayFromZero);
            bool Same(PurchaseLine l) => l.ProductId == line.ProductId && l.UnitCost == cost;
            var bought = returnOf?.Lines.Where(Same).ToList() ?? [];
            var before = returnOf is null ? [] : earlier.SelectMany(r => r.Lines).Concat(bill.Lines).Where(Same).ToList();
            bill.Lines.Add(new PurchaseLine
            {
                ProductId = line.ProductId, Quantity = quantity, UnitCost = cost,
                LineTotal = PurchaseMath.ReturnLine(
                    bought.Sum(l => l.Quantity), bought.Sum(l => l.LineTotal), before.Sum(l => l.Quantity), before.Sum(l => l.LineTotal), quantity, cost, bill.Currency),
            });
        }

        var subtotal = bill.Lines.Sum(l => l.LineTotal);
        if (returnOf is not null)
        {
            // Counted over all its returns, so returning everything (in parts too) takes off exactly the bill's discount. Goods
            // at another cost than the bill's go back for the cost typed: that is the agreed price, with no discount inside.
            var costs = returnOf.Lines.Select(l => (l.ProductId, l.UnitCost)).ToHashSet();
            var atItsCost = earlier.Append(bill).SelectMany(r => r.Lines).Where(l => costs.Contains((l.ProductId, l.UnitCost))).Sum(l => l.LineTotal);
            var share = PurchaseMath.DiscountOf(atItsCost, returnOf.Lines.Sum(l => l.LineTotal), returnOf.Discount, bill.Currency);
            bill.Discount = Math.Clamp(share - earlier.Sum(r => r.Discount), 0, subtotal);
        }

        bill.Discount = CurrencyRules.Round(bill.Discount, bill.Currency);
        bill.Total = subtotal - bill.Discount;
        if (bill.Discount < 0 || bill.Total < 0 || subtotal > CurrencyRules.MaxAmount(bill.Currency))
        {
            throw new DomainException("invalid_amount", "The discount cannot be negative or more than the bill.");
        }

        bill.ExchangeRate = returnOf is null ? await book.RateOnAsync(bill.Date, ct) : returnOf.ExchangeRate; // what goes back is worth what it was bought for
        bill.CreatedAt = clock.UtcNow;
        bill.CreatedById = staffId;
        var kind = bill.Kind;
        bill.Number = await DocumentNumbers.NextAsync(
            db, kind == PurchaseKind.Bill ? DocumentNumbers.PurchaseBills : DocumentNumbers.PurchaseReturns, db.Purchases.Where(p => p.Kind == kind).Select(p => p.Number), ct);
        db.Purchases.Add(bill);
        MoveGoods(bill, back: false, staffId, await db.Suppliers.Where(s => s.Id == bill.SupplierId).Select(s => s.Name).FirstAsync(ct));
        await db.SaveChangesOrConflictAsync(ct);
        return bill;
    }

    private void MoveGoods(Purchase bill, bool back, int staffId, string? note)
    {
        var into = bill.Kind == PurchaseKind.Bill != back;
        foreach (var line in bill.Lines)
        {
            db.StockMovements.Add(new StockMovement
            {
                ProductId = line.ProductId,
                WarehouseId = bill.WarehouseId,
                Quantity = into ? line.Quantity : -line.Quantity,
                Type = bill.Kind == PurchaseKind.Bill ? StockMovementType.Purchase : StockMovementType.PurchaseReturn,
                Note = note is { Length: > StockMovement.NoteMaxLength } ? note[..StockMovement.NoteMaxLength] : note,
                StaffId = staffId,
                At = clock.UtcNow,
            });
        }
    }

    private static List<int> ProductsOf(Purchase bill) => bill.Lines.Select(l => l.ProductId).Distinct().ToList();

    private async Task<List<PurchaseSummaryDto>> SummariesAsync(IQueryable<Purchase> query, CancellationToken ct)
    {
        var rows = await query.Select(p => new { Purchase = p, SupplierName = p.Supplier!.Name, Lines = p.Lines.Count }).ToListAsync(ct);
        var ids = rows.Select(r => r.Purchase.Id).ToList();
        var paid = (await db.Vouchers.AsNoTracking()
                .Where(v => v.BillId != null && ids.Contains(v.BillId.Value) && v.CancelledAt == null)
                .Select(v => new { BillId = v.BillId!.Value, v.Kind, v.SettledAmount })
                .ToListAsync(ct))
            .GroupBy(v => v.BillId)
            .ToDictionary(g => g.Key, g => g.Sum(v => v.Kind == VoucherKind.Payment ? v.SettledAmount ?? 0 : -(v.SettledAmount ?? 0)));
        var returned = (await db.Purchases.AsNoTracking()
                .Where(p => p.ReturnOfId != null && ids.Contains(p.ReturnOfId.Value) && p.CancelledAt == null)
                .Select(p => new { BillId = p.ReturnOfId!.Value, p.Total })
                .ToListAsync(ct))
            .GroupBy(p => p.BillId)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Total));
        var names = rows.Any(r => r.Purchase.CancelledAt is not null)
            ? await db.Staff.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.FullName, ct)
            : new Dictionary<int, string>();
        return rows
            .Select(r => new PurchaseSummaryDto(
                r.Purchase.Id, r.Purchase.Kind, r.Purchase.Number, r.Purchase.SupplierId, r.SupplierName, r.Purchase.SupplierBillNo, r.Purchase.Date, r.Purchase.Currency,
                r.Purchase.WarehouseId, r.Purchase.SectionId, r.Lines, r.Purchase.Total, paid.GetValueOrDefault(r.Purchase.Id), returned.GetValueOrDefault(r.Purchase.Id),
                CashBoxService.Cancelled(r.Purchase, names)))
            .ToList();
    }

    /// <summary>What we owe a supplier now in one currency (below zero: our credit).</summary>
    internal async Task<decimal> OwedAsync(int supplierId, Currency currency, CancellationToken ct)
    {
        var supplier = await db.Suppliers.AsNoTracking().SingleAsync(s => s.Id == supplierId, ct);
        return (await EntriesAsync([supplier], ct))[supplierId].Where(e => e.Currency == currency).Sum(e => e.Amount);
    }

    /// <summary>Each supplier's account: + raises what we owe. Cancelled bills and vouchers are left out.</summary>
    private async Task<Dictionary<int, List<AccountEntryDto>>> EntriesAsync(IReadOnlyList<Supplier> suppliers, CancellationToken ct)
    {
        var ids = suppliers.Select(s => s.Id).ToList();
        var result = suppliers.ToDictionary(
            s => s.Id,
            s => CashBook.Currencies
                .Select(c => (Currency: c, Amount: c == Currency.Usd ? s.OpeningUsd : s.OpeningSyp))
                .Where(o => o.Amount != 0)
                .Select(o => new AccountEntryDto(clock.ToLocalDate(s.CreatedAt), s.CreatedAt, AccountEntryKind.OpeningBalance, o.Currency, o.Amount, 0))
                .ToList());
        foreach (var p in await db.Purchases.AsNoTracking().Where(p => ids.Contains(p.SupplierId) && p.CancelledAt == null).ToListAsync(ct))
        {
            var bought = p.Kind == PurchaseKind.Bill;
            result[p.SupplierId].Add(new AccountEntryDto(
                p.Date, p.CreatedAt, bought ? AccountEntryKind.PurchaseBill : AccountEntryKind.PurchaseReturn, p.Currency, bought ? p.Total : -p.Total, 0, p.Id, p.Number, p.Note));
        }

        foreach (var v in await db.Vouchers.AsNoTracking()
                     .Where(v => v.SupplierId != null && ids.Contains(v.SupplierId.Value) && v.CancelledAt == null && v.SettledAmount != null)
                     .ToListAsync(ct))
        {
            var payment = v.Kind == VoucherKind.Payment;
            result[v.SupplierId!.Value].Add(new AccountEntryDto(
                v.Date, v.At, payment ? AccountEntryKind.Payment : AccountEntryKind.Refund, v.SettledCurrency ?? v.Currency, payment ? -v.SettledAmount!.Value : v.SettledAmount!.Value, 0,
                v.Id, v.Number, v.Reason));
        }

        return result;
    }

    private async Task<List<SupplierDto>> ToDtosAsync(IReadOnlyList<Supplier> suppliers, CancellationToken ct)
    {
        var entries = await EntriesAsync(suppliers, ct);
        var ids = suppliers.Select(s => s.Id).ToList();
        var open = (await SummariesAsync(db.Purchases.AsNoTracking().Where(p => ids.Contains(p.SupplierId) && p.Kind == PurchaseKind.Bill && p.CancelledAt == null), ct))
            .Where(p => p.Remaining > 0)
            .GroupBy(p => p.SupplierId)
            .ToDictionary(g => g.Key, g => g.Count());
        return suppliers
            .Select(s => new SupplierDto(
                s.Id, s.Name, s.Phone, s.Note, s.IsActive, new CurrencyAmounts(s.OpeningUsd, s.OpeningSyp),
                CurrencyAmounts.Sum(entries[s.Id].Select(e => (e.Currency, e.Amount))), open.GetValueOrDefault(s.Id)))
            .ToList();
    }

    private static void Apply(Supplier supplier, SaveSupplierRequest request)
    {
        supplier.Name = Guard.Required(request.Name, "Name", Supplier.NameMaxLength);
        supplier.Phone = Guard.Optional(PhoneNumber.Normalize(request.Phone), "Phone", Supplier.PhoneMaxLength);
        supplier.Note = Guard.Optional(request.Note, "Note", Supplier.NoteMaxLength);
        supplier.IsActive = request.IsActive;
        if (request.OpeningBalance is { } opening)
        {
            // Negative: the supplier owes us (our credit).
            supplier.OpeningUsd = CheckSigned(opening.Usd, Currency.Usd);
            supplier.OpeningSyp = CheckSigned(opening.Syp, Currency.Syp);
        }
    }

    private static decimal CheckSigned(decimal amount, Currency currency) => Math.Sign(amount) * CurrencyRules.CheckAmount(Math.Abs(amount), currency, "Opening balance");

    internal static NotFoundException SupplierNotFound(int id) => new("supplier_not_found", $"Supplier {id} does not exist.");

    internal static NotFoundException PurchaseNotFound(int id) => new("purchase_not_found", $"Bill {id} does not exist.");
}
