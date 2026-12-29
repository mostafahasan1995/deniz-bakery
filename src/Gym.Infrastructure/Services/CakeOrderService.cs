namespace Gym.Infrastructure.Services;

/// <summary>
/// Cakes ordered for a day and hour (docs/PLAN.md "Cake orders (Deniz)"). An order moves no money itself: the deposit is a receipt
/// voucher on the customer's account (money in the box, his credit, no income), the delivery a sale on his account with the rest
/// paid, a kept deposit a sale of the deposit, a returned one a payment voucher. Each in one transaction with the order. Server only.
/// </summary>
public sealed class CakeOrderService(GymDbContext db, GymClock clock, SalesService sales)
{
    private const int MaxListSize = 2000;

    private readonly CashBook book = new(db, clock);
    private readonly VoucherService vouchers = new(db, clock);

    /// <summary>The open orders, the next one first; or (<paramref name="closed"/>) those delivered or cancelled in the days, newest first.</summary>
    public async Task<IReadOnlyList<CakeOrderDto>> ListAsync(bool closed, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        if (!closed)
        {
            return await ToDtosAsync(db.CakeOrders.Where(o => o.State == CakeOrderState.Ordered || o.State == CakeOrderState.Ready).OrderBy(o => o.DueAt).ThenBy(o => o.Id), ct);
        }

        HrService.CheckRange(from, to, CashBoxService.MaxReportDays);
        var (start, end) = (clock.StartOfDayUtc(from), clock.StartOfDayUtc(to.AddDays(1)));
        return await ToDtosAsync(
            db.CakeOrders.Where(o => o.ClosedAt != null && o.ClosedAt >= start && o.ClosedAt < end).OrderByDescending(o => o.ClosedAt).ThenByDescending(o => o.Id), ct);
    }

    public async Task<CakeOrderDto> GetAsync(int id, CancellationToken ct = default) =>
        (await ToDtosAsync(db.CakeOrders.Where(o => o.Id == id), ct)).SingleOrDefault() ?? throw NotFound(id);

    public async Task<CakeOrderDto> CreateAsync(SaveCakeOrderRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await Transactions.BeginAsync(db, ct);
        if (await Requests.FirstAsync<CakeOrder>(db, request.RequestId, ct) is { } first)
        {
            return await GetAsync(first, ct);
        }

        var order = new CakeOrder
        {
            RequestId = request.RequestId, CreatedAt = clock.UtcNow, CreatedById = staffId,
            Number = await DocumentNumbers.NextAsync(db, DocumentNumbers.CakeOrders, db.CakeOrders.Select(o => o.Number), ct),
        };
        await ApplyAsync(order, request, ct);
        order.PersonId = request.PersonId is { } known
            ? await db.People.Where(p => p.Id == known).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct) ?? throw DebtService.PersonNotFound(known)
            : (await sales.PersonAsync(order.CustomerName, order.Phone, ct)).Id;
        db.CakeOrders.Add(order);
        await db.SaveChangesOrConflictAsync(ct);
        if (request.Deposit != 0)
        {
            order.Deposit = CashBook.CheckPositive(request.Deposit, order.PriceCurrency, "Deposit");
            var box = await book.TillBoxAsync(request.CashBoxId, staffId, request.SectionId ?? AccountingIds.CafeteriaSection, ct);
            order.DepositVoucherId = (await vouchers.AddAsync(
                new CreateVoucherRequest(VoucherPurpose.DebtPayment, box, order.PriceCurrency, order.Deposit, PersonId: order.PersonId, Reason: Text("عربون طلبية كيك رقم", order)), staffId, ct)).Id;
            await db.SaveChangesOrConflictAsync(ct);
        }

        await transaction.CommitAsync(ct);
        return await GetAsync(order.Id, ct);
    }

    /// <summary>Changes an open order; the customer's account and the deposit stay.</summary>
    public async Task<CakeOrderDto> UpdateAsync(int id, SaveCakeOrderRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await Transactions.BeginAsync(db, ct);
        var order = await OpenAsync(id, ct);
        var currency = order.PriceCurrency;
        await ApplyAsync(order, request, ct);
        if (order.DepositVoucherId is not null)
        {
            order.PriceCurrency = currency; // the deposit was paid in it
        }

        await db.SaveChangesOrConflictAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>The cake is made and waits (or not yet after all).</summary>
    public async Task<CakeOrderDto> SetReadyAsync(int id, bool ready, CancellationToken ct = default)
    {
        await using var transaction = await Transactions.BeginAsync(db, ct);
        (await OpenAsync(id, ct)).State = ready ? CakeOrderState.Ready : CakeOrderState.Ordered;
        await db.SaveChangesOrConflictAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Given to the customer: a sale of the price on his account, and the rest (or what he pays of it) into the box.</summary>
    public async Task<CakeOrderDto> DeliverAsync(int id, DeliverCakeOrderRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await Transactions.BeginAsync(db, ct);
        var order = await OpenAsync(id, ct);
        var rest = Math.Max(0, order.Price - await DepositAsync(order, ct));
        var paid = request.PaidNow is { } typed ? CurrencyRules.CheckAmount(typed, order.PriceCurrency, "Amount") : rest;
        var sale = await SellAsync(
            order, new SaleLinePrice(order.ProductId, order.Price, order.PriceCurrency, 0, order.PackQuantity, order.OptionName), request.Station, staffId,
            new PaymentRequest(order.PriceCurrency, PaymentMethodId: request.PaymentMethodId, CashBoxId: request.CashBoxId), request.SectionId, paid == 0 ? null : paid, ct);
        await CloseAsync(order, CakeOrderState.Delivered, sale, staffId, ct);
        await transaction.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Off: the deposit goes back out of a box, or stays as income of today (a sale of it, without goods).</summary>
    public async Task<CakeOrderDto> CancelAsync(int id, CancelCakeOrderRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await Transactions.BeginAsync(db, ct);
        var order = await OpenAsync(id, ct);
        order.CancelReason = Guard.Required(request.Reason, "Reason", CakeOrder.NoteMaxLength);
        var deposit = await DepositAsync(order, ct);
        long? sale = null;
        if (deposit > 0 && request.KeepDeposit)
        {
            sale = await SellAsync(
                order, new SaleLinePrice(order.ProductId, deposit, order.PriceCurrency, 0, 0, Text("عربون طلبية ملغاة رقم", order)),
                string.IsNullOrWhiteSpace(request.Station) ? "Admin" : request.Station, staffId, new PaymentRequest(order.PriceCurrency, CashBoxId: request.CashBoxId),
                request.SectionId, null, ct);
        }
        else if (deposit > 0)
        {
            var from = request.CashBoxId is { } wanted
                ? await book.TillBoxAsync(wanted, staffId, request.SectionId ?? AccountingIds.CafeteriaSection, ct)
                : await db.Vouchers.Where(v => v.Id == order.DepositVoucherId).Select(v => v.CashBoxId).SingleAsync(ct);
            order.PaybackVoucherId = (await vouchers.AddAsync(
                new CreateVoucherRequest(VoucherPurpose.CreditPayback, from, order.PriceCurrency, deposit, PersonId: order.PersonId, Reason: Text("إرجاع عربون طلبية رقم", order)), staffId, ct)).Id;
        }

        await CloseAsync(order, CakeOrderState.Cancelled, sale, staffId, ct);
        await transaction.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>The order's own sale on the customer's account, at the order's price whatever the item costs today.</summary>
    private async Task<long> SellAsync(
        CakeOrder order, SaleLinePrice line, string station, int staffId, PaymentRequest payment, int? sectionId, decimal? paidNow, CancellationToken ct)
    {
        if (line.UnitPrice <= 0)
        {
            throw new DomainException("price_required", "Set the price of the order first.");
        }

        await MonthGuard.EnsureOpenAsync(db, ct, clock.Today);
        var sale = await sales.CreateAsync(
            new CreateSaleRequest(
                station, [new SaleLineRequest(order.ProductId, 1, line.PackQuantity == 0 ? null : order.OptionId, Text: line.OptionName)], Payment: payment, SectionId: sectionId,
                OnAccount: new OnAccountRequest(PersonId: order.PersonId), PaidNow: paidNow),
            staffId, new SaleOptions(AllowNegativeStock: true, Prices: [line], OfOrder: true), ct);
        return sale.Id;
    }

    private async Task CloseAsync(CakeOrder order, CakeOrderState state, long? saleId, int staffId, CancellationToken ct)
    {
        (order.State, order.SaleId, order.ClosedAt, order.ClosedById) = (state, saleId, clock.UtcNow, staffId);
        await db.SaveChangesOrConflictAsync(ct);
    }

    /// <summary>The deposit still in the customer's credit: none when its voucher was cancelled.</summary>
    private async Task<decimal> DepositAsync(CakeOrder order, CancellationToken ct) =>
        order.DepositVoucherId is { } id && await db.Vouchers.AnyAsync(v => v.Id == id && v.CancelledAt == null, ct) ? order.Deposit : 0;

    /// <summary>The order, locked, so two people cannot deliver it at the same moment.</summary>
    private async Task<CakeOrder> OpenAsync(int id, CancellationToken ct)
    {
        var order = (await db.CakeOrders.FromSql($"SELECT * FROM cake_orders WHERE id = {id} FOR UPDATE").ToListAsync(ct)).SingleOrDefault() ?? throw NotFound(id);
        return order.IsOpen ? order : throw new ConflictException("order_closed", "The order is already delivered or cancelled.");
    }

    private async Task ApplyAsync(CakeOrder order, SaveCakeOrderRequest request, CancellationToken ct)
    {
        var product = await db.Products.AsNoTracking().Include(p => p.Options).FirstOrDefaultAsync(p => p.Id == request.ProductId, ct) ?? throw ProductService.ProductNotFound(request.ProductId);
        var option = request.OptionId is { } wanted
            ? product.Options.FirstOrDefault(o => o.Id == wanted) ?? throw new NotFoundException("option_not_found", $"{product.NameEn} is not sold this way.")
            : null;
        if (request.People is < 1 or > 1000)
        {
            throw new DomainException("validation", "The number of people must be 1 to 1000.");
        }

        order.CustomerName = Guard.Required(request.CustomerName, "Name", Person.NameMaxLength);
        order.Phone = Guard.Optional(PhoneNumber.Normalize(request.Phone), "Phone", CakeOrder.PhoneMaxLength);
        order.ProductId = product.Id;
        order.OptionId = option?.Id;
        order.OptionName = Guard.Optional(request.OptionName, "Name", SellingRules.OptionTextMaxLength) ?? option?.NameAr;
        order.PackQuantity = option?.Quantity ?? 1;
        order.People = request.People;
        order.CakeText = Guard.Optional(request.CakeText, "Text", CakeOrder.TextMaxLength);
        order.Note = Guard.Optional(request.Note, "Note", CakeOrder.NoteMaxLength);
        order.DueAt = request.DueAt.Kind == DateTimeKind.Utc ? request.DueAt : request.DueAt.ToUniversalTime();
        order.PriceCurrency = (await db.Settings.AsNoTracking().FirstAsync(ct)).InputCurrency;
        order.Price = CurrencyRules.CheckAmount(request.Price, order.PriceCurrency, "Price");
    }

    private static string Text(string words, CakeOrder order) => FormattableString.Invariant($"{words} {order.Number}");

    private async Task<IReadOnlyList<CakeOrderDto>> ToDtosAsync(IQueryable<CakeOrder> orders, CancellationToken ct)
    {
        var rows = await orders.AsNoTracking().Take(MaxListSize).Select(o => new
        {
            Order = o,
            ProductEn = o.Product!.NameEn,
            ProductAr = o.Product.NameAr,
            o.Product.Icon,
            DepositGone = db.Vouchers.Any(v => v.Id == o.DepositVoucherId && v.CancelledAt != null),
            SaleNumber = db.Sales.Where(s => s.Id == o.SaleId).Select(s => (long?)s.Number).FirstOrDefault(),
            CreatedBy = db.Staff.Where(s => s.Id == o.CreatedById).Select(s => s.FullName).FirstOrDefault(),
            ClosedBy = db.Staff.Where(s => s.Id == o.ClosedById).Select(s => s.FullName).FirstOrDefault(),
        }).ToListAsync(ct);
        return rows.Select(r => new CakeOrderDto(
            r.Order.Id, r.Order.Number, r.Order.PersonId, r.Order.CustomerName, r.Order.Phone, r.Order.ProductId, r.ProductEn, r.ProductAr, r.Order.OptionId, r.Order.OptionName,
            r.Order.People, r.Order.CakeText, r.Order.Note, r.Order.DueAt, r.Order.Price, r.Order.PriceCurrency, r.DepositGone ? 0 : r.Order.Deposit, r.Order.State, r.Order.CreatedAt,
            r.CreatedBy ?? "", r.Order.ClosedAt, r.ClosedBy, r.Order.SaleId, r.SaleNumber, r.Order.CancelReason,
            r.Order.State == CakeOrderState.Cancelled && r.Order.SaleId is not null, r.Icon)).ToList();
    }

    private static NotFoundException NotFound(int id) => new("order_not_found", $"Order {id} does not exist.");
}
