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
    /// the other till sold the last items (the stock may go below zero; the admin gets an alert). Online sales keep the
    /// <c>insufficient_stock</c> rule. <see cref="SaleOptions.LocalNumber"/> is the station's receipt number.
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

        var wanted = request.Lines
            .GroupBy(l => l.ProductId)
            .Select(g => (ProductId: g.Key, Quantity: g.Sum(l => l.Quantity)))
            .OrderBy(w => w.ProductId)
            .ToList();
        var ids = wanted.Select(w => w.ProductId).ToArray();
        var (sectionId, warehouseId) = await PlaceAsync(request, ct);

        await using var transaction = await Transactions.BeginAsync(db, ct);
        var products = (await stock.LockProductsAsync(ids, ct)).ToDictionary(p => p.Id);
        var missing = ids.FirstOrDefault(id => !products.ContainsKey(id));
        if (missing != 0 || products.Count != ids.Length)
        {
            throw ProductService.ProductNotFound(missing);
        }

        var inactive = products.Values.FirstOrDefault(p => !p.IsActive);
        if (inactive is not null)
        {
            throw new DomainException("product_inactive", $"{inactive.NameEn} is not for sale.");
        }

        if (!options.AllowNegativeStock)
        {
            var available = await stock.CurrentStockAsync(ids, warehouseId, ct);
            StockRules.EnsureAvailable(wanted.Where(w => products[w.ProductId].TracksStock).Select(w => (products[w.ProductId], available.GetValueOrDefault(w.ProductId), (decimal)w.Quantity)));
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
        foreach (var (productId, quantity) in wanted)
        {
            if (options.Prices?.FirstOrDefault(p => p.ProductId == productId) is { } pinned)
            {
                sale.AddLine(products[productId], quantity, CurrencyRules.CheckAmount(pinned.UnitPrice, pinned.Currency, "Price"), pinned.Currency);
            }
            else
            {
                sale.AddLine(products[productId], quantity);
            }

            if (!products[productId].TracksStock)
            {
                continue; // made to order (A1): no stock to take from
            }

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

        if (shift is null && !await ShiftOverAsync(cashierId, till, now, ct))
        {
            // Selling without an open shift opens one. Its cash is in the prices' currency.
            shift = await ShiftService.StartAsync(book, new CurrencyService(db, clock), cashierId, station, till, sale.PriceCurrency, now, ct);
            db.Shifts.Add(shift);
        }

        sale.Shift = shift;
        var payment = await rates.GetDueAsync(sale.Total, sale.PriceCurrency, request.Payment, ct);
        if (debtor is not null)
        {
            // A1: nothing is paid now; the amount due is what the person owes.
            sale.SetPayment(payment, null);
            (sale.DebtorStaffId, sale.DebtorPersonId, sale.DebtorName) = debtor;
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
        await transaction.CommitAsync(ct);
        return await GetReceiptAsync(sale.Id, ct);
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

        var name = Guard.Optional(account.PersonName, "Name", Person.NameMaxLength) ?? throw new DomainException("debtor_required", "Choose who pays later.");
        var phone = Guard.Optional(PhoneNumber.Normalize(account.PersonPhone), "Phone", Person.PhoneMaxLength);
        if (Locks.IsPostgres(db))
        {
            // Two tills adding the same person at once: the second one waits and finds the first one's.
            var key = name + "|" + phone;
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(7302, hashtext({key}))", ct);
        }

        var person = await db.People.FirstOrDefaultAsync(p => p.Name == name && p.Phone == phone, ct);
        if (person is null)
        {
            person = new Person { Name = name, Phone = phone };
            db.People.Add(person);
            await db.SaveChangesAsync(ct);
        }

        return new Debtor(null, person.Id, person.Name);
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
            })
            .SingleOrDefaultAsync(ct) ?? throw new NotFoundException("sale_not_found", $"Sale {id} does not exist.");

        var lines = await db.SaleLines.AsNoTracking()
            .Where(l => l.SaleId == id)
            .OrderBy(l => l.Id)
            .Select(l => new ReceiptLineDto(l.ProductId, l.Product!.NameEn, l.Product.NameAr, l.Quantity, l.UnitPrice, l.LineTotal))
            .ToListAsync(ct);

        return new ReceiptDto(
            sale.Id, sale.Number, sale.At, sale.Station, sale.CashierId, sale.CashierName, sale.ShiftId,
            lines, sale.Total, sale.CashReceived, sale.CashReceived - sale.PaidAmount, sale.Currency, sale.PaidAmount, sale.ExchangeRate, sale.PriceCurrency,
            sale.LocalNumber, sale.PaymentMethodId, sale.SectionId, sale.CashBoxId, sale.WarehouseId, sale.DebtorStaffId, sale.DebtorPersonId, sale.DebtorName);
    }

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
                s.Id, s.Number, s.At, s.Station, s.CashierId, s.Cashier!.FullName, s.Total, s.Lines.Sum(l => l.Quantity), s.Currency, s.PaidAmount, s.PriceCurrency, s.LocalNumber, s.PaymentMethodId, s.DebtorName))
            .ToListAsync(ct);
    }
}

/// <summary>
/// How a sale is applied: online (the stock rule, today's prices) or made offline on a cafeteria PC (the stock may go below
/// zero; <see cref="Prices"/>: the prices the customer was charged); the station's receipt number.
/// </summary>
public sealed record SaleOptions(bool AllowNegativeStock = false, string? LocalNumber = null, IReadOnlyList<SaleLinePrice>? Prices = null)
{
    public static SaleOptions Online { get; } = new();
}
