namespace Gym.Infrastructure.Services;

/// <summary>
/// Cafeteria sales. A sale saves its lines and stock movements in one transaction; the product rows are
/// locked first, so two tills selling the last items at the same moment can never oversell.
/// </summary>
public sealed class SalesService(GymDbContext db, GymClock clock, StockService stock, ExchangeRateService rates)
{
    public const int MaxListSize = 1000;

    private readonly CashBook book = new(db, clock);

    public Task<ReceiptDto> CreateAsync(CreateSaleRequest request, int cashierId, CancellationToken ct = default) =>
        CreateAsync(request, cashierId, SaleOptions.Online, ct);

    /// <summary>
    /// A sale. <see cref="SaleOptions.AllowNegativeStock"/>: a sale made offline on a cafeteria PC goes through even when
    /// the other till sold the last items (the stock may go below zero; the admin gets an alert). Without it the
    /// <c>insufficient_stock</c> rule applies. <see cref="SaleOptions.LocalNumber"/> is the station's receipt number.
    /// </summary>
    public async Task<ReceiptDto> CreateAsync(CreateSaleRequest request, int cashierId, SaleOptions options, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(options);
        var station = Guard.Required(request.Station, "Station", CheckIn.StationMaxLength);
        if (request.Lines is null || request.Lines.Count == 0)
        {
            throw new DomainException("empty_sale", "Add at least one item.");
        }

        if (request.Lines.Any(l => l is null || l.Quantity < 1 || l.Quantity > Sale.MaxLineQuantity))
        {
            throw new DomainException("invalid_quantity", $"Each quantity must be 1 to {Sale.MaxLineQuantity}.");
        }

        var ids = request.Lines.Select(l => l.ProductId).Distinct().Order().ToArray();
        var (sectionId, warehouseId) = await PlaceAsync(request, ct);

        await using var transaction = await Transactions.BeginAsync(db, ct);
        var products = (await stock.LockProductsAsync(ids, ct)).ToDictionary(p => p.Id);
        var missing = ids.FirstOrDefault(id => !products.ContainsKey(id));
        if (missing != 0 || products.Count != ids.Length)
        {
            throw ProductService.ProductNotFound(missing);
        }

        var inactive = products.Values.FirstOrDefault(p => !p.IsActive);
        if (inactive is not null && !options.OfOrder)
        {
            throw new DomainException("product_inactive", $"{inactive.NameEn} is not for sale.");
        }

        // The same way at the same price is one line; the same item sold in two ways is two.
        var wanted = (await LinesAsync(request, products, options.Prices, ct))
            .GroupBy(l => (l.Product.Id, l.OptionId, l.Sold, l.Currency))
            .Select(g => g.First() with { Quantity = g.Sum(l => l.Quantity) })
            .OrderBy(l => l.Product.Id)
            .ToList();
        EnsureMayChangePrice(wanted, options.MayChangePrice);

        var goods = wanted
            .Where(l => l.Product.TracksStock) // the others are made to order (A1): no stock to take from
            .GroupBy(l => l.Product.Id)
            .Select(g => (ProductId: g.Key, Quantity: g.Sum(l => l.Quantity * l.Sold.PackQuantity)))
            .Where(g => g.Quantity > 0)
            .ToList();
        var available = await stock.CurrentStockAsync(ids, warehouseId, ct);
        if (!options.AllowNegativeStock)
        {
            StockRules.EnsureAvailable(goods.Select(g => (products[g.ProductId], available.GetValueOrDefault(g.ProductId), g.Quantity)));
        }

        // One cashier's sales run one after the other, so a first sale on two tills opens only one shift.
        await ShiftService.LockCashierAsync(db, cashierId, ct);
        var now = clock.UtcNow;
        var (shift, till) = await ShiftOfAsync(request.Payment?.CashBoxId, cashierId, sectionId, now, ct);

        // Before the sale: a new person is saved to get an id, and nothing of the sale may be saved with it.
        var debtor = request.OnAccount is { } account ? await DebtorAsync(account, ct) : null;
        var localNumber = options.LocalNumber is { } typed ? Guard.Optional(typed, "Receipt number", Sale.LocalNumberMaxLength) : null;
        var sale = new Sale
        {
            Station = station, CashierId = cashierId, At = now, LocalNumber = localNumber, SectionId = sectionId, WarehouseId = warehouseId,
        };
        foreach (var line in wanted)
        {
            sale.AddLine(line.Product, line.Quantity, line.Sold, line.OptionId, line.Currency);
        }

        // What is above the recorded stock is marked, once the item ever had a quantity: before that nothing was entered yet.
        var entered = await stock.EnteredAsync(ids, ct);
        foreach (var item in sale.Lines.Where(l => entered.Contains(l.ProductId) && products[l.ProductId].TracksStock).GroupBy(l => l.ProductId))
        {
            var left = available.GetValueOrDefault(item.Key);
            foreach (var line in item)
            {
                line.Unrecorded = StockRules.Unrecorded(left, line.Goods);
                left -= line.Goods;
            }
        }

        foreach (var (productId, quantity) in goods)
        {
            db.StockMovements.Add(new StockMovement
            {
                ProductId = productId,
                WarehouseId = warehouseId,
                Quantity = -quantity,
                Type = StockMovementType.Sale,
                Sale = sale,
                StaffId = cashierId,
                At = now,
            });
        }

        if (shift is null && !options.OfOrder && !await ShiftOverAsync(cashierId, till, now, ct))
        {
            // Selling without an open shift opens one. Its cash is in the prices' currency.
            shift = await ShiftService.StartAsync(book, new CurrencyService(db, clock), cashierId, station, till, sale.PriceCurrency, now, ct);
            db.Shifts.Add(shift);
        }

        sale.Shift = shift;
        var payment = await rates.GetDueAsync(sale.Total, sale.PriceCurrency, request.Payment, ct);
        if (debtor is not null)
        {
            // A1: the amount due is what the person owes; what he pays now is a voucher of its own.
            sale.SetPayment(payment, null);
            (sale.DebtorStaffId, sale.DebtorPersonId, sale.DebtorName) = debtor;
            sale.PaidNow = request.PaidNow is { } part && part != 0 ? CashBook.CheckPositive(part, sale.Currency, "Amount") : null;
        }
        else
        {
            sale.SetPayment(payment, request.CashReceived);
            sale.PaymentMethodId = await ListService.PaymentMethodOfAsync(db, request.Payment, ct);
            sale.CashBoxId = await book.BoxOfPaymentAsync(sale.PaymentMethodId, till, ct);
        }

        db.Sales.Add(sale);
        await db.SaveChangesOrConflictAsync(ct);

        // The movement or the debt needs the sale's id and number.
        await RecordAsync(sale, shift, ct);
        await db.SaveChangesOrConflictAsync(ct);
        if (sale.PaidNow is { } paidNow)
        {
            await PayNowAsync(sale, paidNow, await book.BoxOfPaymentAsync(await ListService.PaymentMethodOfAsync(db, request.Payment, ct), till, ct), ct);
        }

        await transaction.CommitAsync(ct);
        return await GetReceiptAsync(sale.Id, ct);
    }

    /// <summary>
    /// What the customer is charged for each line of a request now: for a sale a station makes itself, which keeps these prices
    /// and goods when it reaches the server later (<see cref="SaleOptions.Prices"/>).
    /// </summary>
    public async Task<IReadOnlyList<SaleLinePrice>> PricesAsync(CreateSaleRequest request, bool mayChangePrice, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Lines is null || request.Lines.Any(l => l is null))
        {
            return [];
        }

        var ids = request.Lines.Select(l => l.ProductId).Distinct().ToList();
        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        if (products.Count != ids.Count)
        {
            throw ProductService.ProductNotFound(ids.First(id => !products.ContainsKey(id)));
        }

        var lines = await LinesAsync(request, products, null, ct);
        EnsureMayChangePrice(lines, mayChangePrice);
        return lines
            .Select((l, i) => new SaleLinePrice(l.Product.Id, l.Sold.UnitPrice, l.Currency, i, l.Sold.PackQuantity, l.Sold.OptionName))
            .ToList();
    }

    /// <summary>The lines as they are charged: today's prices (wholesale for a trader), or the ones kept with the sale.</summary>
    private async Task<List<PricedLine>> LinesAsync(
        CreateSaleRequest request, IReadOnlyDictionary<int, Product> products, IReadOnlyList<SaleLinePrice>? prices, CancellationToken ct)
    {
        var optionIds = request.Lines.Select(l => l.OptionId).OfType<int>().Distinct().ToList();
        var ways = optionIds.Count == 0 ? [] : await db.ProductOptions.AsNoTracking().Where(o => optionIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, ct);
        var step = optionIds.Count == 0
            ? CurrencyRules.DefaultSypRoundingStep
            : await db.Settings.AsNoTracking().Select(s => (int?)s.SypRoundingStep).FirstOrDefaultAsync(ct) ?? CurrencyRules.DefaultSypRoundingStep;
        var trader = request.OnAccount is { } account && await IsTraderAsync(account, ct);
        return request.Lines.Select((line, index) =>
        {
            var product = products[line.ProductId];
            var option = line.OptionId is not { } id ? null
                : ways.GetValueOrDefault(id) is { } way && way.ProductId == product.Id ? way
                : throw new NotFoundException("option_not_found", $"{product.NameEn} is not sold this way.");
            var kept = prices?.FirstOrDefault(p => p.ProductId == product.Id && p.Line == index) ?? prices?.FirstOrDefault(p => p.ProductId == product.Id && p.Line is null);
            if (kept is null)
            {
                return new PricedLine(product, line.Quantity, line.OptionId, SellingRules.Of(
                    product.Price, product.WholesalePrice, product.Unit, product.PriceCurrency, option, line.Weight, line.Text, line.UnitPrice, trader, step), product.PriceCurrency);
            }

            var pack = kept.PackQuantity ?? (option is null ? 1 : option.Kind == ProductOptionKind.Weight ? line.Weight ?? 1 : option.Quantity);
            return new PricedLine(
                product, line.Quantity, line.OptionId,
                new SoldAs(
                    pack == 0 ? 0 : QuantityRules.CheckPositive(pack), Guard.Optional(kept.OptionName ?? line.Text, "Name", SellingRules.OptionTextMaxLength),
                    CurrencyRules.CheckAmount(kept.UnitPrice, kept.Currency, "Price"), line.UnitPrice is not null && option?.Kind != ProductOptionKind.Custom),
                kept.Currency);
        }).ToList();
    }

    private static void EnsureMayChangePrice(IEnumerable<PricedLine> lines, bool allowed)
    {
        if (!allowed && lines.Any(l => l.Sold.IsChanged))
        {
            throw new ForbiddenException("not_allowed", "The manager has not allowed changing a price for this login.");
        }
    }

    private sealed record PricedLine(Product Product, int Quantity, int? OptionId, SoldAs Sold, Currency Currency);

    /// <summary>The wholesale prices are for a person marked as a trader.</summary>
    private async Task<bool> IsTraderAsync(OnAccountRequest account, CancellationToken ct)
    {
        if (account.StaffId is not null)
        {
            return false;
        }

        if (account.PersonId is { } id)
        {
            return await db.People.AnyAsync(p => p.Id == id && p.IsTrader, ct);
        }

        var (name, phone) = (account.PersonName?.Trim(), PhoneNumber.Normalize(account.PersonPhone));
        return await db.People.AnyAsync(p => p.Name == name && p.Phone == phone && p.IsTrader, ct);
    }

    /// <summary>
    /// What a person pays at a sale on his account: a receipt voucher into the till's box, saved with the sale. A PC without the
    /// server has no vouchers: its copy keeps the cash in its box until the sale is sent.
    /// </summary>
    private async Task PayNowAsync(Sale sale, decimal amount, int box, CancellationToken ct)
    {
        if (db.Scope == ModelScope.Server)
        {
            await new VoucherService(db, clock).AddAsync(
                new CreateVoucherRequest(VoucherPurpose.DebtPayment, box, sale.Currency, amount, clock.ToLocalDate(sale.At), SaleId: sale.Id), sale.CashierId, ct, withSale: true);
        }
        else
        {
            await book.AddAsync(box, CashMovementType.ReceiptVoucher, sale.Currency, amount, sale.CashierId, rate: sale.ExchangeRate, note: sale.DebtorName, ct: ct);
            await db.SaveChangesOrConflictAsync(ct);
        }
    }

    /// <summary>
    /// The drawer of a sale and the cashier's shift that was open on it then. The till names its box (A1); without one (an
    /// older app) it is the box of the cashier's shift, else the section's.
    /// </summary>
    private async Task<(Shift? Shift, int Box)> ShiftOfAsync(int? wanted, int cashierId, int sectionId, DateTime now, CancellationToken ct)
    {
        var till = await book.TillBoxAsync(wanted, cashierId, sectionId, ct);
        if (wanted is not null)
        {
            return (await db.Shifts.FirstOrDefaultAsync(s => s.CashierId == cashierId && (s.CashBoxId == till || s.CashBoxId == null) && s.ClosedAt == null && s.OpenedAt <= now, ct), till);
        }

        var shift = await db.Shifts
            .Where(s => s.CashierId == cashierId && s.OpenedAt <= now && (s.ClosedAt == null || s.ClosedAt > now)
                        && !db.CashBoxes.Any(b => b.Id == s.CashBoxId && b.SectionId == AccountingIds.ReceptionSection))
            .OrderByDescending(s => s.ClosedAt == null).ThenByDescending(s => s.CashBoxId == till).ThenByDescending(s => s.OpenedAt)
            .FirstOrDefaultAsync(ct);
        return (shift is { ClosedAt: null } ? shift : null, shift?.CashBoxId ?? till);
    }

    /// <summary>
    /// True for a sale that came in late: the cashier closed the shift it was made in, or has worked on the box since. It
    /// stays in no shift, and no shift is opened in the past.
    /// </summary>
    private Task<bool> ShiftOverAsync(int cashierId, int boxId, DateTime at, CancellationToken ct) =>
        db.Shifts.AnyAsync(s => s.CashierId == cashierId && s.CashBoxId == boxId && (s.ClosedAt > at || s.OpenedAt > at), ct);

    /// <summary>The section and warehouse of a sale; an unknown one (or none, an app from before A1) is the cafeteria's.</summary>
    private async Task<(int SectionId, int WarehouseId)> PlaceAsync(CreateSaleRequest request, CancellationToken ct)
    {
        var section = await db.Sections.AsNoTracking()
            .Where(s => s.Id == (request.SectionId ?? AccountingIds.CafeteriaSection))
            .Select(s => new { s.Id, s.WarehouseId })
            .FirstOrDefaultAsync(ct);
        var warehouse = request.WarehouseId ?? section?.WarehouseId;
        return (
            section?.Id ?? AccountingIds.CafeteriaSection,
            warehouse is { } id && await db.Warehouses.AnyAsync(w => w.Id == id, ct) ? id : AccountingIds.CafeteriaWarehouse);
    }

    /// <summary>The money into its box, or (on the server) the debt of the person it is on account of.</summary>
    private async Task RecordAsync(Sale sale, Shift? shift, CancellationToken ct)
    {
        if (sale.PaidAmount == 0)
        {
            return;
        }

        if (sale.CashBoxId is { } box)
        {
            var movement = await book.AddAsync(
                box, CashMovementType.Sale, sale.Currency, sale.PaidAmount, sale.CashierId, rate: sale.ExchangeRate, shiftId: shift?.CashBoxId == box ? shift.Id : null, ct: ct);
            movement.SaleId = sale.Id;
            movement.Number = sale.Number;
        }
        else if (sale.IsOnAccount && db.Scope == ModelScope.Server)
        {
            db.DebtMovements.Add(new DebtMovement
            {
                StaffId = sale.DebtorStaffId,
                PersonId = sale.DebtorPersonId,
                Date = clock.ToLocalDate(sale.At),
                At = sale.At,
                Kind = AccountEntryKind.SaleOnAccount,
                Currency = sale.Currency,
                Amount = sale.PaidAmount,
                SaleId = sale.Id,
                Number = sale.Number,
            });
        }
    }

    /// <summary>Who pays later: a staff member, a known person, or one by name and phone (the same name and phone is the same person).</summary>
    private async Task<Debtor> DebtorAsync(OnAccountRequest account, CancellationToken ct)
    {
        if (account.StaffId is { } staffId)
        {
            return new Debtor(staffId, null, await db.Staff.AsNoTracking().Where(s => s.Id == staffId).Select(s => s.FullName).FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("staff_not_found", $"Staff member {staffId} does not exist."));
        }

        if (account.PersonId is { } personId)
        {
            return new Debtor(null, personId, await db.People.AsNoTracking().Where(p => p.Id == personId).Select(p => p.Name).FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("person_not_found", $"Person {personId} does not exist."));
        }

        var customer = await PersonAsync(account.PersonName, account.PersonPhone, ct);
        return new Debtor(null, customer.Id, customer.Name);
    }

    /// <summary>The person with this name and phone, added when he is new.</summary>
    internal async Task<Person> PersonAsync(string? personName, string? personPhone, CancellationToken ct)
    {
        var name = Guard.Optional(personName, "Name", Person.NameMaxLength) ?? throw new DomainException("debtor_required", "Choose who pays later.");
        var phone = Guard.Optional(PhoneNumber.Normalize(personPhone), "Phone", Person.PhoneMaxLength);
        var person = await db.People.FirstOrDefaultAsync(p => p.Name == name && p.Phone == phone, ct);
        if (person is null)
        {
            person = new Person { Name = name, Phone = phone };
            db.People.Add(person);
            await db.SaveChangesAsync(ct);
        }

        return person;
    }

    /// <summary>Who a sale is on account of.</summary>
    private sealed record Debtor(int? StaffId, int? PersonId, string Name);

    public async Task<ReceiptDto> GetReceiptAsync(long id, CancellationToken ct = default)
    {
        var sale = await db.Sales.AsNoTracking()
            .Where(s => s.Id == id)
            .Select(s => new
            {
                s.Id,
                s.Number,
                s.At,
                s.Station,
                s.CashierId,
                CashierName = s.Cashier!.FullName,
                s.ShiftId,
                s.Total,
                s.CashReceived,
                s.Currency,
                s.PaidAmount,
                s.ExchangeRate,
                s.PriceCurrency,
                s.LocalNumber,
                s.PaymentMethodId,
                s.SectionId,
                s.CashBoxId,
                s.WarehouseId,
                s.DebtorStaffId,
                s.DebtorPersonId,
                s.DebtorName,
                s.PaidNow,
            })
            .SingleOrDefaultAsync(ct) ?? throw new NotFoundException("sale_not_found", $"Sale {id} does not exist.");

        var lines = (await SoldLinesAsync(db.SaleLines.Where(l => l.SaleId == id), ct)).Select(l => l.Line).ToList();

        return new ReceiptDto(
            sale.Id, sale.Number, sale.At, sale.Station, sale.CashierId, sale.CashierName, sale.ShiftId,
            lines, sale.Total, sale.CashReceived, sale.CashReceived - sale.PaidAmount, sale.Currency, sale.PaidAmount, sale.ExchangeRate, sale.PriceCurrency,
            sale.LocalNumber, sale.PaymentMethodId, sale.SectionId, sale.CashBoxId, sale.WarehouseId, sale.DebtorStaffId, sale.DebtorPersonId, sale.DebtorName, sale.PaidNow);
    }

    /// <summary>The sale as an invoice, with the buyer's account before and after it (a cancelled payment at the sale does not count).</summary>
    public async Task<SaleInvoiceDto> InvoiceAsync(long id, CancellationToken ct = default)
    {
        var sale = await GetReceiptAsync(id, ct);
        if (!sale.IsOnAccount)
        {
            return new SaleInvoiceDto(sale, null, sale.PaidAmount);
        }

        var phone = sale.DebtorPersonId is { } person
            ? await db.People.Where(p => p.Id == person).Select(p => p.Phone).FirstOrDefaultAsync(ct)
            : await db.Staff.Where(s => s.Id == sale.DebtorStaffId).Select(s => s.Phone).FirstOrDefaultAsync(ct);
        var account = await db.DebtMovements.AsNoTracking()
            .Where(d => d.StaffId == sale.DebtorStaffId && d.PersonId == sale.DebtorPersonId)
            .Select(d => new { d.Id, d.Kind, d.SaleId, d.VoucherId, d.Currency, d.Amount })
            .ToListAsync(ct);
        var own = account.Where(d => d.Kind == AccountEntryKind.SaleOnAccount && d.SaleId == id).ToList();
        var vouchers = await db.Vouchers.Where(v => v.SaleId == id && v.Purpose == VoucherPurpose.DebtPayment).Select(v => v.Id).ToListAsync(ct);
        var payments = account.Where(d => d.VoucherId is { } v && vouchers.Contains(v)).ToList();
        var first = own.Count == 0 ? long.MaxValue : own.Min(d => d.Id);
        var before = CurrencyAmounts.Sum(account.Where(d => d.Id < first).Select(d => (d.Currency, d.Amount)));
        return new SaleInvoiceDto(
            sale, phone, -payments.Where(d => d.Currency == sale.Currency).Sum(d => d.Amount), before, before.Plus(CurrencyAmounts.Sum(own.Concat(payments).Select(d => (d.Currency, d.Amount)))));
    }

    /// <summary>Lines of sales, oldest first, named by what was sold ("Barazek · Kilo box").</summary>
    internal static async Task<List<(long SaleId, ReceiptLineDto Line)>> SoldLinesAsync(IQueryable<SaleLine> lines, CancellationToken ct) =>
        (await lines.AsNoTracking()
            .OrderBy(l => l.Id)
            .Select(l => new
            {
                l.Id, l.SaleId, l.ProductId, l.Product!.NameEn, l.Product.NameAr, l.Product.Unit, l.Quantity, l.UnitPrice, l.LineTotal, l.OptionId, l.OptionName, l.PackQuantity, l.Unrecorded,
                OptionEn = l.Option!.NameEn, Kind = (ProductOptionKind?)l.Option.Kind,
            })
            .ToListAsync(ct))
        .Select(l => (l.SaleId, new ReceiptLineDto(
            l.ProductId,
            SellingRules.LineName(l.NameEn, l.OptionName, l.OptionEn, l.Kind, l.PackQuantity, l.Unit, arabic: false),
            SellingRules.LineName(l.NameAr, l.OptionName, l.OptionEn, l.Kind, l.PackQuantity, l.Unit, arabic: true),
            l.Quantity, l.UnitPrice, l.LineTotal, l.Id, l.OptionId, l.OptionName, QuantityRules.Trim(l.PackQuantity), l.Unit, QuantityRules.Trim(l.Unrecorded))))
        .ToList();

    public async Task<IReadOnlyList<SaleSummaryDto>> ListAsync(DateOnly from, DateOnly to, int? cashierId, CancellationToken ct = default)
    {
        var (start, end) = clock.UtcRange(from, to);
        var query = db.Sales.AsNoTracking().Where(s => s.At >= start && s.At < end);
        if (cashierId is { } id)
        {
            query = query.Where(s => s.CashierId == id);
        }

        return await query
            .OrderByDescending(s => s.At).ThenByDescending(s => s.Id)
            .Take(MaxListSize)
            .Select(s => new SaleSummaryDto(
                s.Id, s.Number, s.At, s.Station, s.CashierId, s.Cashier!.FullName, s.Total, s.Lines.Sum(l => l.Quantity), s.Currency, s.PaidAmount, s.PriceCurrency, s.LocalNumber, s.PaymentMethodId, s.DebtorName, s.Lines.Any(l => l.Unrecorded > 0)))
            .ToListAsync(ct);
    }

    /// <summary>The items by how often they were sold in the last 30 days, the most sold first (the till shows them first).</summary>
    public async Task<IReadOnlyList<int>> BestSellersAsync(CancellationToken ct = default)
    {
        var since = clock.UtcNow.AddDays(-30);
        return await db.SaleLines.AsNoTracking()
            .Where(l => l.Sale!.At >= since)
            .GroupBy(l => l.ProductId)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Select(g => g.Key)
            .ToListAsync(ct);
    }

    /// <summary>What was sold above the recorded stock, newest first.</summary>
    public async Task<IReadOnlyList<UnrecordedSaleDto>> UnrecordedAsync(DateOnly from, DateOnly to, int? cashierId, CancellationToken ct = default)
    {
        var (start, end) = clock.UtcRange(from, to);
        var found = db.SaleLines.Where(l => l.Unrecorded > 0 && l.Sale!.At >= start && l.Sale.At < end && (cashierId == null || l.Sale.CashierId == cashierId));
        var lines = await SoldLinesAsync(found.OrderByDescending(l => l.Id).Take(5000), ct);
        var sales = await db.Sales.AsNoTracking()
            .Where(s => found.Any(l => l.SaleId == s.Id))
            .Select(s => new { s.Id, s.Number, s.At, s.CashierId, s.Cashier!.FullName })
            .ToDictionaryAsync(s => s.Id, ct);
        return lines
            .Where(l => sales.ContainsKey(l.SaleId))
            .Select(l => (Sale: sales[l.SaleId], l.Line))
            .OrderByDescending(l => l.Sale.At).ThenByDescending(l => l.Sale.Id).ThenBy(l => l.Line.LineId)
            .Select(l => new UnrecordedSaleDto(
                l.Sale.Id, l.Sale.Number, l.Sale.At, l.Sale.CashierId, l.Sale.FullName, l.Line.ProductId, l.Line.NameEn, l.Line.NameAr, l.Line.Unrecorded, l.Line.Unit))
            .ToList();
    }
}

/// <summary>
/// How a sale is applied: online (the stock rule, today's prices) or made offline on a cafeteria PC (the stock may go below
/// zero; <see cref="Prices"/>: the prices the customer was charged); the station's receipt number. The apps never use the stock
/// rule: goods that were not entered yet do not stop a sale. <see cref="MayChangePrice"/>: the login may sell at a typed price.
/// <see cref="OfOrder"/>: a cake order's own sale: it opens no shift, and its item may have been switched off since.
/// </summary>
public sealed record SaleOptions(
    bool AllowNegativeStock = false, string? LocalNumber = null, IReadOnlyList<SaleLinePrice>? Prices = null, bool MayChangePrice = true, bool OfOrder = false)
{
    public static SaleOptions Online { get; } = new();
}
