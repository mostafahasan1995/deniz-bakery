using System.Net;
using Gym.Contracts;
using Gym.Domain;

namespace Gym.Client.Sample;

/// <summary>
/// Accounting (A2) on the sample, with the server's rules: what each movement was for, the log of all boxes, emptying the
/// boxes, the cost that moves with the goods, the goods movement report, and the till's refund.
/// </summary>
public sealed partial class SampleGymApi
{
    private readonly List<CashCollectionDto> cashCollections = [];

    // The log

    public Task<CashLogDto> GetCashLogAsync(
        DateOnly from, DateOnly to, int? cashBoxId = null, CashMovementType? type = null, int? staffId = null, string? text = null, CancellationToken ct = default)
    {
        var covered = cashBoxId is { } id ? [Box(id)] : boxes.OrderBy(b => b.Id).ToList();
        var ids = covered.Select(b => b.Id).ToHashSet();
        var rows = cash.Where(m => ids.Contains(m.CashBoxId)).ToList();
        CurrencyAmounts? opening = type is null && staffId is null && string.IsNullOrWhiteSpace(text)
            ? CurrencyAmounts.Sum(rows.Where(m => m.Day < from).Select(m => (m.Currency, m.Amount)))
            : null;
        var shown = rows.Where(m => m.Day >= from && m.Day <= to).OrderBy(m => m.Day).ThenBy(m => m.At).ThenBy(m => m.Id)
            .Select(WithDetail).Where(m => CashLogRules.Matches(m, type, staffId, text)).ToList();
        return Task.FromResult(CashLogRules.Of(from, to, covered.Select(ToDto).ToList(), shown, opening));
    }

    private CashMovementDto WithDetail(CashMovementDto movement) => movement with { Detail = DetailOf(movement) };

    private CashMovementDetailDto? DetailOf(CashMovementDto m)
    {
        (string? En, string? Ar) OtherBox(int boxId) => (Box(boxId).NameEn, Box(boxId).NameAr);
        switch (m)
        {
            case { RefundId: { } refundId }:
                var refund = refunds.First(r => r.Id == refundId);
                (string? En, string? Ar) back = refund.SaleId is null
                    ? SubjectOf(refund.SubscriptionId!.Value)
                    : CashLogRules.Items(refund.Lines!.Select(l => (l.NameEn, l.NameAr, l.Quantity)));
                return new CashMovementDetailDto(refund.MemberName, back.En, back.Ar, SaleNumber: refund.SaleNumber);
            case { SaleId: { } saleId }:
                var items = CashLogRules.Items(sales.First(s => s.Id == saleId).Lines.Select(l => (l.NameEn, l.NameAr, l.Quantity)));
                return new CashMovementDetailDto(SubjectEn: items.En, SubjectAr: items.Ar);
            case { SubscriptionId: { } subscriptionId }:
                var paid = SubjectOf(subscriptionId);
                return new CashMovementDetailDto(MemberName(subscriptions.First(s => s.Id == subscriptionId).MemberId), paid.En, paid.Ar);
            case { VoucherId: { } voucherId }:
                var voucher = Voucher(voucherId);
                var expense = expenses.FirstOrDefault(x => x.Id == voucher.ExpenseId);
                return new CashMovementDetailDto(
                    Clean(voucher.PartyName), expense?.CategoryNameEn, expense?.CategoryNameAr, voucher.Purpose, sales.FirstOrDefault(s => s.Id == voucher.SaleId)?.Number);
            case { ExpenseId: { } expenseId } when expenses.FirstOrDefault(x => x.Id == expenseId) is { } spent:
                return new CashMovementDetailDto(SubjectEn: spent.CategoryNameEn, SubjectAr: spent.CategoryNameAr);
            case { TransferId: { } transferId }:
                var transfer = cashTransfers.First(t => t.Id == transferId);
                var other = OtherBox(transfer.FromBoxId == m.CashBoxId ? transfer.ToBoxId : transfer.FromBoxId);
                return new CashMovementDetailDto(SubjectEn: other.En, SubjectAr: other.Ar);
            case { CollectionId: not null, Type: CashMovementType.TransferOut or CashMovementType.TransferIn }:
                // The two sides of what was taken from a box are recorded one after the other.
                var side = cash
                    .Where(x => x.CollectionId == m.CollectionId && x.Currency == m.Currency && x.Amount == -m.Amount && x.CashBoxId != m.CashBoxId
                                && (x.ReversesId is null) == (m.ReversesId is null))
                    .MinBy(x => Math.Abs(x.Id - m.Id));
                return side is null ? null : new CashMovementDetailDto(SubjectEn: OtherBox(side.CashBoxId).En, SubjectAr: OtherBox(side.CashBoxId).Ar);
            case { Type: CashMovementType.Payroll }:
                return new CashMovementDetailDto(SubjectEn: m.Note, SubjectAr: m.Note);
            default:
                return null;
        }
    }

    /// <summary>A membership's plan, or the trainer the member trains with.</summary>
    private (string En, string Ar) SubjectOf(int subscriptionId)
    {
        var subscription = subscriptions.First(s => s.Id == subscriptionId);
        return subscription.Kind == SubscriptionKind.PrivateTraining
               && members.FirstOrDefault(m => m.Id == subscription.MemberId)?.PrivateTrainerId is { } trainerId && MemberName(trainerId) is { } trainer
            ? (trainer, trainer)
            : CashLogRules.Plan(subscription.Days, subscription.Months);
    }

    private string? MemberName(Guid id) => members.FirstOrDefault(m => m.Id == id)?.FullName;

    // Emptying the boxes

    public Task<IReadOnlyList<CashCollectionDto>> GetCashCollectionsAsync(DateOnly from, DateOnly to, int? cashBoxId = null, CancellationToken ct = default) =>
        ListOf(cashCollections
            .Where(c => c.Date >= from && c.Date <= to && (cashBoxId is null || c.ToBoxId == cashBoxId || c.Lines.Any(l => l.CashBoxId == cashBoxId)))
            .OrderByDescending(c => c.Id));

    public Task<CashCollectionDto> GetCashCollectionAsync(int id, CancellationToken ct = default) => Task.FromResult(Collection(id));

    public Task<AccountingResult<CashCollectionDto>> CreateCashCollectionAsync(CreateCashCollectionRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.FromResult(Once(request.RequestId, () =>
        {
            var collection = Collect(request, DateTime.UtcNow, Me);
            var warnings = collection.Lines
                .SelectMany(l => new[] { Currency.Usd, Currency.Syp }.Where(c => l.Taken.In(c) != 0).SelectMany(c => BoxWarnings(l.CashBoxId, c)))
                .ToList();
            return new AccountingResult<CashCollectionDto>(collection, warnings);
        }));
    }

    public Task<CashCollectionDto> CancelCashCollectionAsync(int id, CancelRequest request, CancellationToken ct = default)
    {
        var old = Collection(id);
        CheckMonthOpen(old.Date);
        var cancelled = Cancelled(request, old.Cancelled);
        ReverseAll(m => m.CollectionId == id, cancelled.Reason);
        var collection = old with { Cancelled = cancelled };
        cashCollections[cashCollections.IndexOf(old)] = collection;
        return Task.FromResult(collection);
    }

    private CashCollectionDto Collection(int id) =>
        cashCollections.FirstOrDefault(c => c.Id == id) ?? throw NotFound("cash_collection_not_found", "No such collection.");

    private CashCollectionDto Collect(CreateCashCollectionRequest request, DateTime at, StaffDto by)
    {
        if (request.Lines.Count == 0)
        {
            throw Bad("empty_collection", "Choose at least one box.");
        }

        if (request.Lines.Select(l => l.CashBoxId).Distinct().Count() != request.Lines.Count)
        {
            throw Bad("validation", "A box is in the list twice.");
        }

        var target = request.ToBoxId is { } toId ? Box(toId) : BoxCalled(AccountingCodes.Main);
        var taker = request.TakenById is { } takerId ? Staff(takerId) : by;
        var day = LocalDay(at);
        CheckMonthOpen(day);
        var lines = request.Lines.Select(l =>
        {
            var box = Box(l.CashBoxId);
            var balance = CurrencyAmounts.Sum(cash.Where(m => m.CashBoxId == box.Id && m.At <= at).Select(m => (m.Currency, m.Amount)));
            var counted = l.Counted is { } typed ? Checked(typed) : balance;
            var taken = l.Taken is { } wanted ? Checked(wanted)
                : box.Id == target.Id ? CurrencyAmounts.Zero
                : new CurrencyAmounts(Math.Max(0, counted.Usd), Math.Max(0, counted.Syp));
            if (box.Id == target.Id && !taken.IsZero)
            {
                throw Bad("same_cash_box", "Nothing can be taken from the box that receives.");
            }

            var shift = shifts.Where(s => s.CashBoxId == box.Id && s.OpenedAt <= at).OrderByDescending(s => s.ClosedAt is null || s.ClosedAt > at).ThenByDescending(s => s.OpenedAt).FirstOrDefault();
            return new CashCollectionLineDto(
                box.Id, box.NameEn, box.NameAr, balance, counted, taken, shift?.CashierId, shift?.CashierName, shift is { ClosedAt: null } || shift?.ClosedAt > at ? shift.Id : null,
                l.Counted is not null);
        }).ToList();
        var collection = new CashCollectionDto(
            NextId(), cashCollections.Count + 1, day, at, target.Id, target.NameEn, target.NameAr, taker.Id, taker.FullName, Clean(request.Note), by.FullName, lines);
        cashCollections.Add(collection);
        foreach (var line in lines)
        {
            foreach (var currency in new[] { Currency.Usd, Currency.Syp })
            {
                Record(line.CashBoxId, CashMovementType.CountDifference, currency, line.Difference.In(currency));
                Record(line.CashBoxId, CashMovementType.TransferOut, currency, -line.Taken.In(currency));
                Record(target.Id, CashMovementType.TransferIn, currency, line.Taken.In(currency));
            }
        }

        return collection;

        void Record(int boxId, CashMovementType type, Currency currency, decimal amount)
        {
            if (amount != 0)
            {
                Link(Move(boxId, day, at, type, currency, amount, collection.Note, by), m => m with { CollectionId = collection.Id, Number = collection.Number });
            }
        }

        static CurrencyAmounts Checked(CurrencyAmounts amounts) =>
            amounts.Usd < 0 || amounts.Syp < 0
                ? throw Bad("invalid_amount", "The amount cannot be negative.")
                : new CurrencyAmounts(CurrencyRules.RoundUsd(amounts.Usd), CurrencyRules.RoundSyp(amounts.Syp));
    }

    // The till's refund

    /// <summary>The box of the login's own open shift; a sale on account needs none.</summary>
    private int? TillBox(long saleId, int? wanted)
    {
        if (sales.FirstOrDefault(s => s.Id == saleId) is { IsOnAccount: true })
        {
            return null;
        }

        var own = shifts.Where(s => s.CashierId == Me.Id && s.ClosedAt is null && s.CashBoxId is not null).OrderByDescending(s => s.OpenedAt).Select(s => s.CashBoxId!.Value).ToList();
        return own.Count == 0 ? throw new GymApiException(HttpStatusCode.Conflict, "no_open_shift", "Open your shift first.")
            : wanted is null ? own[0]
            : own.Contains(wanted.Value) ? wanted
            : throw new GymApiException(HttpStatusCode.Forbidden, "not_own_box", "The money can only leave the box of your own open shift.");
    }

    // The cost that moves with the goods

    /// <summary>The section that takes its goods from a warehouse (the first by order), or null: General.</summary>
    private int? SectionOfWarehouse(int warehouseId) =>
        sections.Where(s => s.WarehouseId == warehouseId && s.IsActive).OrderBy(s => s.SortOrder).ThenBy(s => s.Id).FirstOrDefault()?.Id;

    /// <summary>
    /// What a transferred line cost and who carried it: the latest goods in of the item in the source warehouse (a bill, or a
    /// transfer), else the warehouse's own section with the last or typed cost.
    /// </summary>
    private StockLineDto WithCost(StockLineDto line, int fromId, int toId, DateOnly day)
    {
        var bill = purchases
            .Where(p => p.Kind == PurchaseKind.Bill && p.Cancelled is null && p.WarehouseId == fromId && p.Date <= day)
            .SelectMany(p => p.Lines.Where(l => l.ProductId == line.ProductId)
                .Select(l => (p.Date, p.CreatedAt, p.SectionId, Unit: (decimal?)NetUnitCost(p, l), Currency: (Currency?)p.Currency)));
        var moved = stockDocuments
            .Where(d => d.Kind == StockDocumentKind.Transfer && d.Cancelled is null && d.ToWarehouseId == fromId && d.Date <= day)
            .SelectMany(d => d.Lines.Where(l => l.ProductId == line.ProductId)
                .Select(l => (d.Date, CreatedAt: d.At, SectionId: l.ToSectionId, Unit: l.Cost / l.Quantity, Currency: l.CostCurrency)));
        var latest = bill.Concat(moved).OrderByDescending(x => x.Date).ThenByDescending(x => x.CreatedAt).ToList();
        var section = latest.Count > 0 ? latest[0].SectionId : SectionOfWarehouse(fromId);
        var (unit, currency) = latest.Count > 0 && latest[0].Unit is { } known ? (known, latest[0].Currency!.Value)
            : LastPurchase(line.ProductId) is { } last ? (NetUnitCost(last.Bill, last.Line), last.Bill.Currency)
            : productCosts.TryGetValue(line.ProductId, out var typed) ? ((decimal?)typed, settings.InputCurrency)
            : (null, settings.InputCurrency);
        return line with
        {
            Cost = unit is { } cost ? CurrencyRules.Round(line.Quantity * cost, currency) : null, CostCurrency = unit is null ? null : currency,
            FromSectionId = section, ToSectionId = SectionOfWarehouse(toId),
        };
    }

    /// <summary>The cost of the goods a section received less what it gave, in the reports' currency.</summary>
    private decimal GoodsMovedTo(int? section, DateOnly from, DateOnly to) =>
        stockDocuments.Where(d => d.Kind == StockDocumentKind.Transfer && d.Cancelled is null && d.Date >= from && d.Date <= to)
            .SelectMany(d => d.Lines.Where(l => l.Cost is not null && l.FromSectionId != l.ToSectionId).Select(l => (d.At, Line: l)))
            .Sum(x =>
            {
                var value = In(settings.InputCurrency, x.Line.Cost!.Value, x.Line.CostCurrency!.Value, x.At);
                return (x.Line.ToSectionId == section ? value : 0) - (x.Line.FromSectionId == section ? value : 0);
            });

    // Goods movement

    public Task<GoodsMovementReportDto> GetGoodsMovementAsync(int warehouseId, DateOnly from, DateOnly to, bool? forSale = null, CancellationToken ct = default)
    {
        var warehouse = Warehouse(warehouseId);
        var target = settings.InputCurrency;
        var rows = new List<GoodsMovementRowDto>();
        foreach (var product in products.Where(p => p.TracksStock && (forSale is null || p.IsForSale == forSale))
                     .OrderBy(p => Category(p.CategoryId).SortOrder).ThenBy(p => p.NameEn, StringComparer.OrdinalIgnoreCase))
        {
            var own = movements.Where(m => m.ProductId == product.Id && m.WarehouseId == warehouseId && LocalDay(m.At) <= to).ToList();
            var amounts = GoodsMovementRules.Of(own.Where(m => LocalDay(m.At) < from).Sum(m => m.Quantity), own.Where(m => LocalDay(m.At) >= from).Select(m => (m.Type, m.Quantity)));
            if (amounts.IsZero)
            {
                continue;
            }

            var sources = stockDocuments
                .Where(d => d.Kind == StockDocumentKind.Transfer && d.ToWarehouseId == warehouseId)
                .SelectMany(d => d.Lines.Where(l => l.ProductId == product.Id).SelectMany(l => new[]
                {
                    (d.FromWarehouseId, At: (DateTime?)d.At, l.Quantity),
                    (d.FromWarehouseId, At: d.Cancelled?.At, Quantity: -l.Quantity),
                }))
                .Where(x => x.At is { } at && LocalDay(at) >= from && LocalDay(at) <= to)
                .GroupBy(x => x.FromWarehouseId)
                .Select(g => new WarehouseQuantityDto(g.Key, g.Sum(x => x.Quantity)))
                .Where(q => q.Quantity != 0).ToList();
            var cost = CostOfUnit(product.Id);
            rows.Add(new GoodsMovementRowDto(
                product.Id, product.NameEn, product.NameAr, product.CategoryId, product.Unit, product.IsForSale, amounts, UnitCostOf(product.Id),
                cost is null ? null : amounts.Select(q => CurrencyRules.Round(cost(q), target)), sources));
        }

        return Task.FromResult(new GoodsMovementReportDto(
            from, to, target, warehouse, rows, rows.Aggregate(new GoodsAmountsDto(), (sum, r) => r.Value is { } value ? sum.Plus(value) : sum)));
    }

    /// <summary>What a quantity of an item costs in the input currency, converted once at the end; null: no cost known.</summary>
    private Func<decimal, decimal>? CostOfUnit(int productId) =>
        LastPurchase(productId) is { } last ? q => In(settings.InputCurrency, q * NetUnitCost(last.Bill, last.Line), last.Bill.Currency, last.Bill.CreatedAt)
        : productCosts.TryGetValue(productId, out var typed) ? q => q * typed
        : null;

    /// <summary>
    /// Yesterday night management emptied the reception and bar boxes (the reception was $1 short) and only counted the cafeteria's.
    /// </summary>
    private void SeedCollections(StaffDto admin)
    {
        var at = At(Today.AddDays(-1), 23, 15);
        var reception = CurrencyAmounts.Sum(cash.Where(m => m.CashBoxId == 2 && m.At <= at).Select(m => (m.Currency, m.Amount)));
        Collect(
            new CreateCashCollectionRequest(
                shop ? [new(3), new(4, Taken: CurrencyAmounts.Zero)] :
                [
                    new(2, reception.Minus(new CurrencyAmounts(1m))),
                    new(3),
                    new(4, Taken: CurrencyAmounts.Zero),
                ],
                Note: "تفريغ نهاية اليوم"),
            at, admin);
    }
}
