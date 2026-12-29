namespace Gym.Infrastructure.Services;

/// <summary>
/// Money given back (A1), in the currency that was paid: a sale (some items or all) or part of a subscription. The goods
/// of a refunded sale go back to their warehouse, or are thrown away; a sale on account lowers the debt instead. A refund
/// lowers the revenue of the day it is made. Server only.
/// </summary>
public sealed class RefundService(GymDbContext db, GymClock clock)
{
    private readonly CashBook book = new(db, clock);

    public async Task<IReadOnlyList<RefundDto>> ListAsync(DateOnly from, DateOnly to, RefundKind? kind, CancellationToken ct = default) =>
        await ToDtosAsync(
            db.Refunds.AsNoTracking().Where(r => r.Date >= from && r.Date <= to && (kind == null || r.Kind == kind)).OrderByDescending(r => r.Id).Take(5000), ct);

    public async Task<IReadOnlyList<RefundDto>> OfSaleAsync(long saleId, CancellationToken ct = default) =>
        await ToDtosAsync(db.Refunds.AsNoTracking().Where(r => r.SaleId == saleId).OrderBy(r => r.Id), ct);

    /// <param name="tillOnly">A login that may refund only at its till (A2, cafeteria.refund): like <see cref="RefundSaleRequest.AtTill"/>, and no box balance in the answer.</param>
    public async Task<AccountingResult<RefundDto>> RefundSaleAsync(
        long saleId, RefundSaleRequest request, int staffId, bool tillOnly = false, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var reason = CancelRules.Reason(request.Reason, "Write why it is refunded.");
        await using var transaction = await Transactions.BeginAsync(db, ct);

        if (await Requests.FirstAsync<Refund>(db, request.RequestId, ct) is { } first)
        {
            return new AccountingResult<RefundDto>(await GetAsync(first, ct), []);
        }

        // The number's lock also makes two refunds of the same sale wait for each other.
        var number = await DocumentNumbers.NextAsync(db, DocumentNumbers.Refunds, db.Refunds.Select(r => r.Number), ct);
        var sale = await db.Sales.AsNoTracking().Include(s => s.Lines).ThenInclude(l => l.Product).FirstOrDefaultAsync(s => s.Id == saleId, ct)
            ?? throw new NotFoundException("sale_not_found", $"Sale {saleId} does not exist.");
        var today = clock.Today;
        await MonthGuard.EnsureOpenAsync(db, ct, today);
        var earlier = await db.Refunds.AsNoTracking().Include(r => r.Lines).Where(r => r.SaleId == saleId).ToListAsync(ct);
        var sold = sale.Lines.OrderBy(l => l.Id).ToDictionary(l => l.Id);
        var ordered = sold.Values.Select(l => (l.Id, l.ProductId, l.Quantity)).ToList();
        var open = SaleLineRefunds.Left(ordered, earlier.SelectMany(r => r.Lines).OrderBy(l => l.Id).Select(l => (l.SaleLineId, l.ProductId, l.Quantity)));
        var wanted = SaleLineRefunds.Wanted(
                         ordered, open,
                         request.Lines ?? ordered.Where(l => open[l.Id] > 0).Select(l => new RefundSaleLineRequest(l.ProductId, open[l.Id], request.Waste, l.Id)).ToList())
                     ?? throw new DomainException("invalid_refund", "Refund at least one item, and no more than was sold and not refunded yet.");

        // The last pieces take what is left of the amount paid, so a full refund gives back exactly what was paid.
        var share = sale.Total == 0 ? 0 : sale.PaidAmount / sale.Total;
        var lines = wanted
            .Select(l => new RefundLine
            {
                ProductId = sold[l.LineId].ProductId, SaleLineId = l.LineId, Quantity = l.Quantity,
                Amount = CurrencyRules.Round(sold[l.LineId].UnitPrice * l.Quantity * share, sale.Currency), Waste = l.Waste,
            })
            .ToList();
        var left = sale.PaidAmount - earlier.Sum(r => r.Amount);
        var all = open.All(l => l.Value == wanted.Where(w => w.LineId == l.Key).Sum(w => w.Quantity));
        var amount = all ? left : Math.Min(left, lines.Sum(l => l.Amount));

        // The lines add up to what is given back: the last ones take the rounding.
        var rest = amount - lines.Sum(l => l.Amount);
        foreach (var line in lines.AsEnumerable().Reverse())
        {
            var part = Math.Max(rest, -line.Amount);
            line.Amount += part;
            rest -= part;
        }

        int? box = sale.IsOnAccount ? null
            : request.AtTill || tillOnly ? await OwnShiftBoxAsync(request.CashBoxId, staffId, ct)
            : request.CashBoxId is { } chosen ? (await book.FindBoxAsync(chosen, ct)).Id
            : sale.CashBoxId
              ?? await book.BoxOfPaymentAsync(sale.PaymentMethodId, await book.BoxOfSectionAsync(sale.SectionId ?? AccountingIds.CafeteriaSection, ct), ct);
        var refund = new Refund
        {
            RequestId = request.RequestId,
            Kind = RefundKind.Sale,
            Number = number,
            Date = today,
            At = clock.UtcNow,
            Currency = sale.Currency,
            Amount = amount,
            ExchangeRate = sale.ExchangeRate,
            Reason = reason,
            CashBoxId = box,
            SaleId = saleId,
            CreatedById = staffId,
            Lines = lines,
        };
        db.Refunds.Add(refund);
        await db.SaveChangesOrConflictAsync(ct);

        // Only what the sale really took from the stock comes back (an item can start or stop being tracked later).
        var warehouse = sale.WarehouseId ?? AccountingIds.CafeteriaWarehouse;
        var taken = (await db.StockMovements.AsNoTracking()
            .Where(m => m.SaleId == saleId && m.Type == StockMovementType.Sale)
            .Select(m => m.ProductId)
            .ToListAsync(ct)).ToHashSet();
        foreach (var line in lines.Where(l => taken.Contains(l.ProductId)))
        {
            var goods = line.Quantity * sold[line.SaleLineId!.Value].PackQuantity;
            if (goods == 0)
            {
                continue; // sold without goods (a kept deposit)
            }

            Goods(line.ProductId, goods, StockMovementType.SaleReturn);
            if (line.Waste)
            {
                Goods(line.ProductId, -goods, StockMovementType.Waste);
            }
        }

        if (box is { } boxId)
        {
            await PayAsync(refund, boxId, sale.ExchangeRate, staffId, ct);
        }
        else if (amount != 0)
        {
            db.DebtMovements.Add(new DebtMovement
            {
                StaffId = sale.DebtorStaffId,
                PersonId = sale.DebtorPersonId,
                Date = today,
                At = refund.At,
                Kind = AccountEntryKind.Refund,
                Currency = sale.Currency,
                Amount = -amount,
                SaleId = saleId,
                RefundId = refund.Id,
                Number = number,
                Note = reason,
            });
        }

        await db.SaveChangesOrConflictAsync(ct);
        await transaction.CommitAsync(ct);
        return new AccountingResult<RefundDto>(await GetAsync(refund.Id, ct), box is { } paidFrom && !tillOnly ? await book.WarningsAsync(paidFrom, refund.Currency, ct) : []);

        void Goods(int productId, decimal quantity, StockMovementType type) => db.StockMovements.Add(new StockMovement
        {
            ProductId = productId, WarehouseId = warehouse, Quantity = quantity, Type = type, SaleId = saleId, Note = reason, StaffId = staffId, At = clock.UtcNow,
        });
    }

    /// <summary>
    /// The box of the person's own open shift, the only one a refund at the till may take from (null: his newest shift's). It is
    /// locked first, so the shift cannot be closed in between.
    /// </summary>
    private async Task<int> OwnShiftBoxAsync(int? wanted, int staffId, CancellationToken ct)
    {
        var own = db.Shifts.AsNoTracking().Where(s => s.CashierId == staffId && s.ClosedAt == null && s.CashBoxId != null);
        if (wanted is { } chosen && !await own.AnyAsync(s => s.CashBoxId == chosen, ct) && await own.AnyAsync(ct))
        {
            throw new ForbiddenException("not_own_box", "A refund at the till is paid from the box of your own open shift.");
        }

        var box = wanted ?? await own.OrderByDescending(s => s.OpenedAt).ThenByDescending(s => s.Id).Select(s => s.CashBoxId).FirstOrDefaultAsync(ct);
        if (box is { } id)
        {
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM cash_boxes WHERE id = {id} FOR SHARE", ct);
            if (await own.AnyAsync(s => s.CashBoxId == id, ct))
            {
                return id;
            }
        }

        throw new ConflictException("no_open_shift", "Open your shift first: the money leaves its box.");
    }

    /// <summary>Gives part of a subscription's or a private training service's money back; optionally it ends today.</summary>
    public async Task<AccountingResult<RefundDto>> RefundSubscriptionAsync(int subscriptionId, RefundSubscriptionRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var reason = CancelRules.Reason(request.Reason, "Write why it is refunded.");
        var amount = CashBook.CheckPositive(request.Amount, request.Currency, "Amount");
        await using var transaction = await Transactions.BeginAsync(db, ct);
        if (await Requests.FirstAsync<Refund>(db, request.RequestId, ct) is { } first)
        {
            return new AccountingResult<RefundDto>(await GetAsync(first, ct), []);
        }

        var subscription = await db.Subscriptions.Include(s => s.Member).FirstOrDefaultAsync(s => s.Id == subscriptionId, ct)
            ?? throw new NotFoundException("subscription_not_found", $"Subscription {subscriptionId} does not exist.");
        var today = clock.Today;
        await MonthGuard.EnsureOpenAsync(db, ct, today);
        await book.FindBoxAsync(request.CashBoxId, ct);
        var refund = new Refund
        {
            RequestId = request.RequestId,
            Kind = RefundKind.Subscription,
            Number = await DocumentNumbers.NextAsync(db, DocumentNumbers.Refunds, db.Refunds.Select(r => r.Number), ct),
            Date = today,
            At = clock.UtcNow,
            Currency = request.Currency,
            Amount = amount,
            ExchangeRate = await book.RateOnAsync(today, ct),
            Reason = reason,
            CashBoxId = request.CashBoxId,
            SubscriptionId = subscriptionId,
            EndedOn = request.EndNow ? today : null,
            CreatedById = staffId,
        };
        if (request.EndNow && subscription.EndDate > today)
        {
            // One that has not started yet ends on its first day.
            subscription.EndDate = today < subscription.StartDate ? subscription.StartDate : today;
            subscription.Member!.UpdatedAt = clock.UtcNow;
        }

        db.Refunds.Add(refund);
        await db.SaveChangesOrConflictAsync(ct);
        await PayAsync(refund, request.CashBoxId, refund.ExchangeRate, staffId, ct);
        await db.SaveChangesOrConflictAsync(ct);
        await transaction.CommitAsync(ct);
        return new AccountingResult<RefundDto>(await GetAsync(refund.Id, ct), await book.WarningsAsync(request.CashBoxId, refund.Currency, ct));
    }

    /// <summary>
    /// The refunds of the days in <paramref name="money"/>'s currency: what they lower, the section and the day. A sale's
    /// refund is worth its share of the sale's own value, so giving everything back takes off exactly what the sale added. The
    /// same for a subscription given back in the currency it was paid in; in the other one it is worth its own day's rate.
    /// </summary>
    internal static async Task<List<RefundValue>> ValuesAsync(GymDbContext db, DateOnly from, DateOnly to, MoneyConverter money, CancellationToken ct)
    {
        var rows = await db.Refunds.AsNoTracking()
            .Where(r => r.Date >= from && r.Date <= to)
            .Select(r => new
            {
                r.Id,
                r.SaleId,
                r.SubscriptionId,
                r.Kind,
                r.Date,
                r.Currency,
                r.Amount,
                r.ExchangeRate,
                r.At,
                Section = db.Sales.Where(s => s.Id == r.SaleId).Select(s => s.SectionId).FirstOrDefault(),
                Payment = db.Subscriptions.Where(s => s.Id == r.SubscriptionId).Select(s => (SubscriptionKind?)s.Kind).FirstOrDefault(),
            })
            .ToListAsync(ct);
        var saleIds = rows.Select(r => r.SaleId).OfType<long>().Distinct().ToList();
        var sales = (await db.Sales.AsNoTracking()
                .Where(s => saleIds.Contains(s.Id))
                .Select(s => new { s.Id, s.PriceCurrency, s.Total, s.Currency, s.PaidAmount, s.ExchangeRate, s.At })
                .ToListAsync(ct))
            .ToDictionary(s => s.Id, s => (s.PaidAmount, Value: money.Payment(s.PriceCurrency, s.Total, s.Currency, s.PaidAmount, s.ExchangeRate, s.At)));
        var ofSales = (await db.Refunds.AsNoTracking()
                .Where(r => r.SaleId != null && saleIds.Contains(r.SaleId.Value))
                .Select(r => new { r.Id, SaleId = r.SaleId!.Value, r.Amount })
                .ToListAsync(ct))
            .ToLookup(r => r.SaleId);

        var paymentIds = rows.Select(r => r.SubscriptionId).OfType<int>().Distinct().ToList();
        var payments = (await db.Subscriptions.AsNoTracking()
                .Where(s => paymentIds.Contains(s.Id) && s.PaidAmount > 0)
                .Select(s => new { s.Id, s.PriceCurrency, s.PricePaid, s.Currency, s.PaidAmount, s.ExchangeRate, s.CreatedAt })
                .ToListAsync(ct))
            .ToDictionary(s => s.Id, s => (s.Currency, s.PaidAmount, Value: money.Payment(s.PriceCurrency, s.PricePaid, s.Currency, s.PaidAmount, s.ExchangeRate, s.CreatedAt)));
        var ofPayments = (await db.Refunds.AsNoTracking()
                .Where(r => r.SubscriptionId != null && paymentIds.Contains(r.SubscriptionId.Value))
                .Select(r => new { r.Id, SubscriptionId = r.SubscriptionId!.Value, r.Currency, r.Amount })
                .ToListAsync(ct))
            .ToLookup(r => (r.SubscriptionId, r.Currency));

        // Rounded on the running sum of the refunds, so the parts add up to the value.
        decimal OfSale(int refundId, long saleId, decimal amount)
        {
            var (paid, value) = sales[saleId];
            return PurchaseMath.ShareOf(value, paid, ofSales[saleId].Where(r => r.Id < refundId).Sum(r => r.Amount), amount, money.Target);
        }

        decimal OfPayment(int refundId, int? subscriptionId, Currency currency, decimal amount, decimal? rate, DateTime at) =>
            subscriptionId is { } id && payments.TryGetValue(id, out var payment) && payment.Currency == currency
                ? PurchaseMath.ShareOf(payment.Value, payment.PaidAmount, ofPayments[(id, currency)].Where(r => r.Id < refundId).Sum(r => r.Amount), amount, money.Target)
                : money.Amount(currency, amount, rate, at);

        return rows
            .Select(r => new RefundValue(
                r.Kind == RefundKind.Sale ? null : r.Payment ?? SubscriptionKind.Membership,
                r.Kind == RefundKind.Sale ? r.Section ?? AccountingIds.CafeteriaSection : AccountingIds.ReceptionSection,
                r.Date,
                r.SaleId is { } saleId ? OfSale(r.Id, saleId, r.Amount) : OfPayment(r.Id, r.SubscriptionId, r.Currency, r.Amount, r.ExchangeRate, r.At)))
            .ToList();
    }

    private async Task PayAsync(Refund refund, int boxId, decimal? rate, int staffId, CancellationToken ct)
    {
        if (refund.Amount == 0)
        {
            return;
        }

        var movement = await book.AddAsync(boxId, CashMovementType.Refund, refund.Currency, -refund.Amount, staffId, refund.Date, rate, refund.Reason, ct: ct);
        movement.RefundId = refund.Id;
        movement.SaleId = refund.SaleId;
        movement.SubscriptionId = refund.SubscriptionId;
        movement.Number = refund.Number;
    }

    private async Task<RefundDto> GetAsync(int id, CancellationToken ct) => (await ToDtosAsync(db.Refunds.AsNoTracking().Where(r => r.Id == id), ct)).Single();

    private async Task<List<RefundDto>> ToDtosAsync(IQueryable<Refund> query, CancellationToken ct)
    {
        var rows = await query.Include(r => r.Lines).ThenInclude(l => l.Product).ToListAsync(ct);
        var names = await db.Staff.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.FullName, ct);
        var saleIds = rows.Select(r => r.SaleId).OfType<long>().Distinct().ToList();
        var numbers = await db.Sales.AsNoTracking().Where(s => saleIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Number, ct);
        var paymentIds = rows.Select(r => r.SubscriptionId).OfType<int>().Distinct().ToList();
        var lineIds = rows.SelectMany(r => r.Lines).Select(l => l.SaleLineId).OfType<long>().Distinct().ToList();
        var sold = (await SalesService.SoldLinesAsync(db.SaleLines.Where(l => lineIds.Contains(l.Id)), ct)).ToDictionary(l => l.Line.LineId, l => l.Line);
        var members = await db.Subscriptions.AsNoTracking()
            .Where(s => paymentIds.Contains(s.Id))
            .Select(s => new { s.Id, s.MemberId, s.Member!.FirstName, s.Member.FatherName, s.Member.LastName })
            .ToDictionaryAsync(s => s.Id, ct);
        return rows
            .Select(r =>
            {
                var member = r.SubscriptionId is { } payment ? members.GetValueOrDefault(payment) : null;
                return new RefundDto(
                    r.Id, r.Number, r.Kind, r.Date, r.At, r.Currency, r.Amount, r.ExchangeRate, r.Reason, names.GetValueOrDefault(r.CreatedById, ""), r.CashBoxId,
                    r.CashBoxId is null, r.SaleId, r.SaleId is { } sale ? numbers.GetValueOrDefault(sale) : null,
                    r.Kind != RefundKind.Sale
                        ? null
                        : r.Lines.OrderBy(l => l.Id).Select(l =>
                        {
                            var line = l.SaleLineId is { } id ? sold.GetValueOrDefault(id) : null;
                            return new RefundLineDto(l.ProductId, line?.NameEn ?? l.Product!.NameEn, line?.NameAr ?? l.Product!.NameAr, l.Quantity, l.Amount, l.Waste, l.SaleLineId);
                        }).ToList(),
                    r.SubscriptionId, member?.MemberId, member is null ? null : Member.JoinNames(member.FirstName, member.FatherName, member.LastName), r.EndedOn);
            })
            .ToList();
    }
}

/// <summary>One refund's value; <see cref="Kind"/> null: a sale's.</summary>
internal sealed record RefundValue(SubscriptionKind? Kind, int SectionId, DateOnly Day, decimal Value);
