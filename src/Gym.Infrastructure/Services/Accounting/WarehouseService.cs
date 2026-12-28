namespace Gym.Infrastructure.Services;

/// <summary>
/// The warehouses and the goods in them (A1): the stock per warehouse with its value, transfers, issue and waste, and the
/// manager's item costs. Stock below zero is a warning here, never a refusal. A mistake is cancelled with a reason: the
/// goods go back by new movements. A station reads only the list of warehouses.
/// </summary>
public sealed class WarehouseService(GymDbContext db, GymClock clock)
{
    public async Task<IReadOnlyList<WarehouseDto>> ListAsync(bool includeInactive, CancellationToken ct = default) =>
        (await db.Warehouses.AsNoTracking().Where(w => includeInactive || w.IsActive).OrderBy(w => w.SortOrder).ThenBy(w => w.Id).ToListAsync(ct))
            .Select(ToDto)
            .ToList();

    public Task<WarehouseDto> CreateAsync(SaveWarehouseRequest request, CancellationToken ct = default) => SaveAsync(null, request, ct);

    public Task<WarehouseDto> UpdateAsync(int id, SaveWarehouseRequest request, CancellationToken ct = default) => SaveAsync(id, request, ct);

    /// <summary>Every tracked item's stock in each warehouse, valued at its last purchase cost, else the typed estimate.</summary>
    public async Task<WarehouseStockReportDto> StockAsync(MoneyConverter money, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(money);
        var quantities = (await db.StockMovements.AsNoTracking()
                .GroupBy(m => new { m.ProductId, m.WarehouseId })
                .Select(g => new { g.Key.ProductId, g.Key.WarehouseId, Quantity = g.Sum(m => m.Quantity) })
                .ToListAsync(ct))
            .Where(q => q.Quantity != 0)
            .ToLookup(q => q.ProductId, q => new WarehouseQuantityDto(q.WarehouseId, QuantityRules.Trim(q.Quantity)));
        var costs = await CostOfAsync(db, ct);
        var categories = await db.ProductCategories.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.SortOrder, ct);
        var products = await db.Products.AsNoTracking().Where(p => p.TracksStock).ToListAsync(ct);
        return new WarehouseStockReportDto(
            money.Target,
            await ListAsync(includeInactive: false, ct),
            products
                .Where(p => p.IsActive || quantities[p.Id].Any())
                .OrderBy(p => categories.GetValueOrDefault(p.CategoryId)).ThenBy(p => p.NameEn, StringComparer.OrdinalIgnoreCase)
                .Select(p =>
                {
                    var cost = costs.GetValueOrDefault(p.Id);
                    return new WarehouseStockRowDto(
                        p.Id, p.NameEn, p.NameAr, p.CategoryId, p.Unit, p.IsForSale, QuantityRules.Trim(p.MinStock), quantities[p.Id].OrderBy(q => q.WarehouseId).ToList(),
                        cost is null ? null : money.UnitAmount(cost.Currency, cost.UnitCost, cost.Rate, cost.Date, cost.At),
                        cost is null ? null : ValueOf(cost, quantities[p.Id].Sum(q => q.Quantity), money));
                })
                .ToList());
    }

    /// <summary>What a quantity cost: multiplied first, then converted and rounded once (a gram costs less than a cent).</summary>
    private static decimal ValueOf(LastCost cost, decimal quantity, MoneyConverter money) =>
        CurrencyRules.Round(money.Amount(cost.Currency, quantity * cost.UnitCost, cost.Rate, cost.Date, cost.At), money.Target);

    /// <summary>The value of all goods in stock now (items without a known cost count 0).</summary>
    internal async Task<decimal> StockValueAsync(MoneyConverter money, CancellationToken ct) => (await StockAsync(money, ct)).TotalValue;

    // Documents

    public async Task<IReadOnlyList<StockDocumentDto>> DocumentsAsync(DateOnly from, DateOnly to, StockDocumentKind? kind, int? warehouseId, CancellationToken ct = default) =>
        await ToDtosAsync(
            db.StockDocuments.AsNoTracking()
                .Where(d => d.Date >= from && d.Date <= to && (kind == null || d.Kind == kind)
                            && (warehouseId == null || d.FromWarehouseId == warehouseId || d.ToWarehouseId == warehouseId))
                .OrderByDescending(d => d.Date).ThenByDescending(d => d.Id)
                .Take(2000),
            ct);

    public async Task<StockDocumentDto> GetDocumentAsync(int id, CancellationToken ct = default) =>
        (await ToDtosAsync(db.StockDocuments.AsNoTracking().Where(d => d.Id == id), ct)).SingleOrDefault() ?? throw DocumentNotFound(id);

    public async Task<AccountingResult<StockDocumentDto>> TransferAsync(CreateStockTransferRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.FromWarehouseId == request.ToWarehouseId)
        {
            throw new DomainException("same_warehouse", "Choose two different warehouses.");
        }

        return await AddAsync(
            new StockDocument
            {
                RequestId = request.RequestId,
                Kind = StockDocumentKind.Transfer,
                FromWarehouseId = request.FromWarehouseId,
                ToWarehouseId = request.ToWarehouseId,
                Date = request.Date ?? clock.Today,
                Note = Guard.Optional(request.Note, "Note", CashMovement.NoteMaxLength),
                GivenById = request.GivenById,
                ReceivedById = request.ReceivedById,
            },
            request.Lines, staffId, ct);
    }

    public async Task<AccountingResult<StockDocumentDto>> IssueAsync(CreateStockIssueRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Kind is not (StockDocumentKind.Issue or StockDocumentKind.Waste))
        {
            throw new DomainException("validation", "Choose issue or waste.");
        }

        return await AddAsync(
            new StockDocument
            {
                RequestId = request.RequestId,
                Kind = request.Kind,
                FromWarehouseId = request.WarehouseId,
                Date = request.Date ?? clock.Today,
                Note = CancelRules.Reason(request.Reason, "Write the reason."),
            },
            request.Lines, staffId, ct);
    }

    public async Task<AccountingResult<StockDocumentDto>> CancelAsync(int id, CancelRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await Transactions.BeginAsync(db, ct);
        var document = await db.StockDocuments.Include(d => d.Lines).FirstOrDefaultAsync(d => d.Id == id, ct) ?? throw DocumentNotFound(id);
        await MonthGuard.EnsureOpenAsync(db, ct, document.Date, clock.Today);
        CancelRules.Cancel(document, request.Reason, staffId, clock.UtcNow);
        MoveGoods(document, back: true, staffId, document.CancelReason);
        await db.SaveChangesOrConflictAsync(ct);
        await transaction.CommitAsync(ct);
        return new AccountingResult<StockDocumentDto>(
            await GetDocumentAsync(id, ct),
            document.ToWarehouseId is { } to ? await WarningsAsync(db, to, document.Lines.Select(l => l.ProductId).ToList(), ct) : []);
    }

    // Costs

    public async Task<IReadOnlyList<ProductCostDto>> CostsAsync(MoneyConverter money, CancellationToken ct = default) =>
        await CostsAsync(db.Products.AsNoTracking().Where(p => p.IsActive), money, ct);

    /// <summary>The manager's own estimate of what one unit costs, in the input currency (null: none). Never used for profit.</summary>
    public async Task<ProductCostDto> SetCostAsync(int productId, SetProductCostRequest request, MoneyConverter money, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(money);
        if (!await db.Products.AnyAsync(p => p.Id == productId, ct))
        {
            throw ProductService.ProductNotFound(productId);
        }

        var row = await db.ProductCosts.FindAsync([productId], ct);
        if (request.Cost is { } cost)
        {
            var amount = CurrencyRules.CheckAmount(cost, money.Target, "Cost");
            if (row is null)
            {
                row = new ProductCost { ProductId = productId };
                db.ProductCosts.Add(row);
            }

            row.Cost = amount;
            row.Currency = money.Target;
            row.UpdatedAt = clock.UtcNow;
        }
        else if (row is not null)
        {
            db.ProductCosts.Remove(row);
        }

        await db.SaveChangesOrConflictAsync(ct);
        return (await CostsAsync(db.Products.AsNoTracking().Where(p => p.Id == productId), money, ct))[0];
    }

    // Plumbing

    /// <summary>The items that are now below zero in a warehouse (a warning only).</summary>
    internal static async Task<IReadOnlyList<AccountingWarningDto>> WarningsAsync(GymDbContext db, int warehouseId, IReadOnlyCollection<int> productIds, CancellationToken ct)
    {
        var ids = productIds.Distinct().ToList();
        return (await db.Products.AsNoTracking()
                .Where(p => ids.Contains(p.Id))
                .Select(p => new { p.Id, p.NameEn, p.NameAr, Stock = p.Movements.Where(m => m.WarehouseId == warehouseId).Sum(m => m.Quantity) })
                .ToListAsync(ct))
            .Where(p => p.Stock < 0)
            .Select(p => new AccountingWarningDto(AccountingWarningKind.StockBelowZero, p.NameEn, p.NameAr, QuantityRules.Trim(p.Stock), Id: p.Id))
            .ToList();
    }

    private async Task<AccountingResult<StockDocumentDto>> AddAsync(StockDocument document, IReadOnlyList<StockLineRequest>? lines, int staffId, CancellationToken ct)
    {
        if (lines is null || lines.Count == 0 || lines.Any(l => l is null))
        {
            throw new DomainException("empty_document", "Add at least one item.");
        }

        await using var transaction = await Transactions.BeginAsync(db, ct);
        if (await Requests.FirstAsync<StockDocument>(db, document.RequestId, ct) is { } first)
        {
            return new AccountingResult<StockDocumentDto>(await GetDocumentAsync(first, ct), []);
        }

        await MonthGuard.EnsureOpenAsync(db, ct, document.Date);
        foreach (var warehouse in new[] { document.FromWarehouseId, document.ToWarehouseId }.OfType<int>())
        {
            if (!await db.Warehouses.AnyAsync(w => w.Id == warehouse, ct))
            {
                throw NotFound(warehouse);
            }
        }

        foreach (var person in new[] { document.GivenById, document.ReceivedById }.OfType<int>())
        {
            if (!await db.Staff.AnyAsync(s => s.Id == person, ct))
            {
                throw new NotFoundException("staff_not_found", $"Staff member {person} does not exist.");
            }
        }

        var ids = lines.Select(l => l.ProductId).Distinct().ToList();
        var known = (await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct)).ToHashSet();
        foreach (var line in lines)
        {
            if (!known.Contains(line.ProductId))
            {
                throw ProductService.ProductNotFound(line.ProductId);
            }

            document.Lines.Add(new StockDocumentLine { ProductId = line.ProductId, Quantity = QuantityRules.CheckPositive(line.Quantity) });
        }

        var kind = document.Kind;
        document.At = clock.UtcNow;
        if (kind == StockDocumentKind.Transfer)
        {
            await CarryCostAsync(document, ct);
        }

        document.CreatedById = staffId;
        document.Number = await DocumentNumbers.NextAsync(
            db,
            kind switch
            {
                StockDocumentKind.Transfer => DocumentNumbers.StockTransfers,
                StockDocumentKind.Issue => DocumentNumbers.StockIssues,
                _ => DocumentNumbers.StockWaste,
            },
            db.StockDocuments.Where(d => d.Kind == kind).Select(d => d.Number), ct);
        db.StockDocuments.Add(document);
        MoveGoods(document, back: false, staffId, document.Note);
        await db.SaveChangesOrConflictAsync(ct);
        await transaction.CommitAsync(ct);
        var saved = await GetDocumentAsync(document.Id, ct);
        return new AccountingResult<StockDocumentDto>(
            saved,
            [
                .. await WarningsAsync(db, document.FromWarehouseId, ids, ct),
                .. saved.Lines
                    .Where(l => kind == StockDocumentKind.Transfer && l.Cost is null)
                    .Select(l => new AccountingWarningDto(AccountingWarningKind.CostUnknown, l.NameEn, l.NameAr, l.Quantity, Id: l.ProductId)),
            ]);
    }

    // The cost that moves with the goods (A2)

    /// <summary>
    /// Writes on each line of a transfer what its goods cost and from which section to which that cost moves. No cash moves:
    /// the bill was paid once. Fixed here, so a later price or rate never changes an old month.
    /// </summary>
    private async Task CarryCostAsync(StockDocument transfer, CancellationToken ct)
    {
        var to = await SectionOfAsync(transfer.ToWarehouseId!.Value, ct);
        var money = await new CurrencyService(db, clock).ConverterAsync(Currency.Usd, ct);
        Dictionary<int, LastCost>? known = null;
        var carriers = new Dictionary<int, Carrier>();
        foreach (var line in transfer.Lines)
        {
            if (!carriers.TryGetValue(line.ProductId, out var carrier))
            {
                carrier = await CarrierAsync(line.ProductId, transfer.FromWarehouseId, transfer.Date, transfer.At, money, ct);
                if (carrier.UnitCost is null)
                {
                    known ??= await CostOfAsync(db, ct);
                    if (known.GetValueOrDefault(line.ProductId) is { } last)
                    {
                        carrier = carrier with { UnitCost = last.UnitCost, Currency = last.Currency, Rate = money.RateOfPounds(last.Currency, last.Date, last.At) ?? last.Rate };
                    }
                }

                carriers[line.ProductId] = carrier = carrier with { Rate = carrier.Rate ?? await new CashBook(db, clock).RateOnAsync(transfer.Date, ct) };
            }

            line.FromSectionId = carrier.SectionId;
            line.ToSectionId = to;
            if (carrier.UnitCost is { } unit)
            {
                line.UnitCost = Math.Round(unit, 8, MidpointRounding.AwayFromZero);
                line.CostCurrency = carrier.Currency;
                line.CostRate = carrier.Rate;
                line.CostAmount = CurrencyRules.Round(line.Quantity * unit, carrier.Currency);
            }
        }
    }

    /// <summary>
    /// Who has borne the cost of an item in a warehouse, and what one unit cost: the newest bill or transfer that brought it
    /// there before the given time says it; without one, the warehouse's own section. A transfer from before A2 moved no
    /// cost, so there it is who had borne it in the warehouse the goods came from.
    /// The rate is the one the cost has in the reports, so goods bought before the prices went to dollars take their whole cost along.
    /// </summary>
    private async Task<Carrier> CarrierAsync(int productId, int warehouseId, DateOnly date, DateTime at, MoneyConverter money, CancellationToken ct)
    {
        var before = int.MaxValue;
        while (true)
        {
            var (place, day, time, document) = (warehouseId, date, at, before);
            var bill = await db.Purchases.AsNoTracking()
                .Where(p => p.Kind == PurchaseKind.Bill && p.CancelledAt == null && p.WarehouseId == place && (p.Date < day || (p.Date == day && p.CreatedAt <= time)))
                .SelectMany(p => p.Lines, (p, l) => new { l.ProductId, l.UnitCost, l.Id, BillId = p.Id, p.SectionId, p.Currency, p.Date, p.ExchangeRate, p.CreatedAt, p.Total, p.Discount })
                .Where(l => l.ProductId == productId)
                .OrderByDescending(l => l.Date).ThenByDescending(l => l.CreatedAt).ThenByDescending(l => l.BillId).ThenBy(l => l.Id)
                .FirstOrDefaultAsync(ct);
            var transfer = await db.StockDocuments.AsNoTracking()
                .Where(d => d.Kind == StockDocumentKind.Transfer && d.CancelledAt == null && d.ToWarehouseId == place && (d.Date < day || (d.Date == day && (d.At < time || (d.At == time && d.Id < document)))))
                .SelectMany(d => d.Lines, (d, l) => new { l.ProductId, l.UnitCost, l.Id, DocumentId = d.Id, d.Date, d.At, d.FromWarehouseId, l.CostCurrency, l.CostRate, l.FromSectionId, l.ToSectionId })
                .Where(l => l.ProductId == productId)
                .OrderByDescending(l => l.Date).ThenByDescending(l => l.At).ThenByDescending(l => l.DocumentId).ThenBy(l => l.Id)
                .FirstOrDefaultAsync(ct);
            if (transfer is not null && (bill is null || (transfer.Date, transfer.At).CompareTo((bill.Date, bill.CreatedAt)) >= 0))
            {
                if (transfer is { UnitCost: null, FromSectionId: null, ToSectionId: null })
                {
                    (warehouseId, date, at, before) = (transfer.FromWarehouseId, transfer.Date, transfer.At, transfer.DocumentId);
                    continue;
                }

                var currency = transfer.CostCurrency ?? default;
                return new Carrier(transfer.ToSectionId, transfer.UnitCost, currency, money.RateOfPounds(currency, transfer.Date, transfer.At) ?? transfer.CostRate);
            }

            return bill is null
                ? new Carrier(await SectionOfAsync(warehouseId, ct), null, default, null)
                : new Carrier(bill.SectionId, NetUnitCost(bill.UnitCost, bill.Total, bill.Discount), bill.Currency, money.RateOfPounds(bill.Currency, bill.Date, bill.CreatedAt) ?? bill.ExchangeRate);
        }
    }

    /// <summary>The section whose warehouse this is (several: the first by sort order; none: General).</summary>
    private Task<int?> SectionOfAsync(int warehouseId, CancellationToken ct) =>
        db.Sections.AsNoTracking()
            .Where(s => s.WarehouseId == warehouseId && s.IsActive)
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Id)
            .Select(s => (int?)s.Id)
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// The cost the transfers of the days (by document date) moved between sections: + received, − given. Each line is
    /// converted once and counted with both signs, so all sections and General together always make 0.
    /// </summary>
    internal static async Task<List<(int? SectionId, decimal Value)>> GoodsMovedAsync(GymDbContext db, DateOnly from, DateOnly to, MoneyConverter money, CancellationToken ct) =>
        (await db.StockDocuments.AsNoTracking()
            .Where(d => d.Kind == StockDocumentKind.Transfer && d.CancelledAt == null && d.Date >= from && d.Date <= to)
            .SelectMany(d => d.Lines, (d, l) => new { d.Date, d.At, l.CostAmount, l.CostCurrency, l.CostRate, l.FromSectionId, l.ToSectionId })
            .Where(l => l.CostAmount != null && l.CostCurrency != null)
            .ToListAsync(ct))
        .Where(l => l.FromSectionId != l.ToSectionId)
        .SelectMany(l =>
        {
            var value = money.Amount(l.CostCurrency!.Value, l.CostAmount!.Value, l.CostRate, l.Date, l.At);
            return new[] { (l.ToSectionId, value), (l.FromSectionId, -value) };
        })
        .ToList();

    // The goods movement report (A2)

    /// <summary>
    /// What happened to every item of a warehouse over the days: from the stock movements by the day they were made, so opening
    /// + in − out is always the closing stock (a document cancelled later goes back on the day of the cancel). The values are
    /// at the last purchase cost, else the typed estimate.
    /// </summary>
    public async Task<GoodsMovementReportDto> GoodsAsync(int warehouseId, DateOnly from, DateOnly to, bool? forSale, MoneyConverter money, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(money);
        HrService.CheckRange(from, to, CashBoxService.MaxReportDays);
        var warehouse = await db.Warehouses.AsNoTracking().FirstOrDefaultAsync(w => w.Id == warehouseId, ct) ?? throw NotFound(warehouseId);
        var (start, end) = clock.UtcRange(from, to);
        var own = db.StockMovements.AsNoTracking().Where(m => m.WarehouseId == warehouseId);
        var opening = await own
            .Where(m => m.At < start)
            .GroupBy(m => m.ProductId)
            .Select(g => new { g.Key, Quantity = g.Sum(m => m.Quantity) })
            .ToDictionaryAsync(g => g.Key, g => g.Quantity, ct);
        var moved = (await own
                .Where(m => m.At >= start && m.At < end)
                .GroupBy(m => new { m.ProductId, m.Type })
                .Select(g => new { g.Key.ProductId, g.Key.Type, Quantity = g.Sum(m => m.Quantity) })
                .ToListAsync(ct))
            .ToLookup(m => m.ProductId, m => (m.Type, m.Quantity));
        var sources = (await db.StockDocuments.AsNoTracking()
                .Where(d => d.Kind == StockDocumentKind.Transfer && d.ToWarehouseId == warehouseId
                            && ((d.At >= start && d.At < end) || (d.CancelledAt >= start && d.CancelledAt < end)))
                .SelectMany(d => d.Lines, (d, l) => new { l.ProductId, l.Quantity, d.FromWarehouseId, d.At, d.CancelledAt })
                .ToListAsync(ct))
            .Select(l => (l.ProductId, l.FromWarehouseId,
                Quantity: (l.At >= start && l.At < end ? l.Quantity : 0) - (l.CancelledAt >= start && l.CancelledAt < end ? l.Quantity : 0)))
            .ToLookup(l => l.ProductId);
        var costs = await CostOfAsync(db, ct);
        var categories = await db.ProductCategories.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.SortOrder, ct);
        var rows = new List<GoodsMovementRowDto>();
        foreach (var product in (await db.Products.AsNoTracking().Where(p => forSale == null || p.IsForSale == forSale).ToListAsync(ct))
                     .OrderBy(p => categories.GetValueOrDefault(p.CategoryId)).ThenBy(p => p.NameEn, StringComparer.OrdinalIgnoreCase))
        {
            var amounts = GoodsMovementRules.Of(opening.GetValueOrDefault(product.Id), moved[product.Id]).Select(QuantityRules.Trim);
            if (amounts.IsZero)
            {
                continue;
            }

            var cost = costs.GetValueOrDefault(product.Id);
            rows.Add(new GoodsMovementRowDto(
                product.Id, product.NameEn, product.NameAr, product.CategoryId, product.Unit, product.IsForSale, amounts,
                cost is null ? null : money.UnitAmount(cost.Currency, cost.UnitCost, cost.Rate, cost.Date, cost.At),
                cost is null ? null : amounts.Select(q => ValueOf(cost, q, money)),
                sources[product.Id]
                    .GroupBy(s => s.FromWarehouseId)
                    .Select(g => new WarehouseQuantityDto(g.Key, QuantityRules.Trim(g.Sum(s => s.Quantity))))
                    .Where(q => q.Quantity != 0)
                    .OrderBy(q => q.WarehouseId)
                    .ToList()));
        }

        return new GoodsMovementReportDto(
            from, to, money.Target, ToDto(warehouse), rows, rows.Aggregate(new GoodsAmountsDto(), (sum, r) => r.Value is { } value ? sum.Plus(value) : sum));
    }

    private void MoveGoods(StockDocument document, bool back, int staffId, string? note)
    {
        var sign = back ? -1 : 1;
        var (outType, inType) = document.Kind switch
        {
            StockDocumentKind.Transfer => (StockMovementType.TransferOut, StockMovementType.TransferIn),
            StockDocumentKind.Waste => (StockMovementType.Waste, StockMovementType.Waste),
            _ => (StockMovementType.Issue, StockMovementType.Issue),
        };
        foreach (var line in document.Lines)
        {
            Move(line, document.FromWarehouseId, -sign * line.Quantity, outType);
            if (document.ToWarehouseId is { } to)
            {
                Move(line, to, sign * line.Quantity, inType);
            }
        }

        void Move(StockDocumentLine line, int warehouse, decimal quantity, StockMovementType type) => db.StockMovements.Add(new StockMovement
        {
            ProductId = line.ProductId, WarehouseId = warehouse, Quantity = quantity, Type = type, Note = note, StaffId = staffId, At = clock.UtcNow,
        });
    }

    private async Task<List<StockDocumentDto>> ToDtosAsync(IQueryable<StockDocument> query, CancellationToken ct)
    {
        var rows = await query.Include(d => d.Lines).ThenInclude(l => l.Product).ToListAsync(ct);
        var names = await db.Staff.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.FullName, ct);
        var places = await db.Warehouses.AsNoTracking().ToDictionaryAsync(w => w.Id, ct);
        return rows
            .Select(d =>
            {
                var from = places[d.FromWarehouseId];
                var to = d.ToWarehouseId is { } target ? places[target] : null;
                return new StockDocumentDto(
                    d.Id, d.Kind, d.Number, d.Date, d.At, from.Id, from.NameEn, from.NameAr, to?.Id, to?.NameEn, to?.NameAr,
                    d.Lines.OrderBy(l => l.Id)
                        .Select(l => new StockLineDto(l.ProductId, l.Product!.NameEn, l.Product.NameAr, l.Product.Unit, QuantityRules.Trim(l.Quantity), l.CostAmount, l.CostCurrency, l.FromSectionId, l.ToSectionId))
                        .ToList(),
                    names.GetValueOrDefault(d.CreatedById, ""), d.GivenById, d.GivenById is { } giver ? names.GetValueOrDefault(giver) : null, d.ReceivedById,
                    d.ReceivedById is { } receiver ? names.GetValueOrDefault(receiver) : null, d.Note, CashBoxService.Cancelled(d, names));
            })
            .ToList();
    }

    private async Task<WarehouseDto> SaveAsync(int? id, SaveWarehouseRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var warehouse = id is { } known ? await db.Warehouses.FindAsync([known], ct) ?? throw NotFound(known) : new Warehouse();
        warehouse.NameEn = Guard.Required(request.NameEn, "Name (English)", Section.NameMaxLength);
        warehouse.NameAr = Guard.Required(request.NameAr, "Name (Arabic)", Section.NameMaxLength);
        warehouse.SortOrder = request.SortOrder;
        warehouse.IsActive = request.IsActive;
        if (request.IsMain && !warehouse.IsMain)
        {
            foreach (var other in await db.Warehouses.Where(w => w.IsMain && w.Id != warehouse.Id).ToListAsync(ct))
            {
                other.IsMain = false;
            }

            warehouse.IsMain = true;
        }

        if (id is null)
        {
            db.Warehouses.Add(warehouse);
        }

        await db.SaveChangesOrConflictAsync(ct);
        return ToDto(warehouse);
    }

    /// <summary>The newest bill's cost of one unit per item, after the bill's discount.</summary>
    private static async Task<Dictionary<int, LastCost>> LastCostsAsync(GymDbContext db, CancellationToken ct) =>
        (await db.Purchases.AsNoTracking()
            .Where(p => p.Kind == PurchaseKind.Bill && p.CancelledAt == null)
            .SelectMany(p => p.Lines, (p, l) => new { l.ProductId, l.UnitCost, l.Id, BillId = p.Id, p.Currency, p.Date, p.ExchangeRate, p.CreatedAt, p.Total, p.Discount })
            .ToListAsync(ct))
        .GroupBy(l => l.ProductId)
        .ToDictionary(g => g.Key, g => g.OrderByDescending(l => l.Date).ThenByDescending(l => l.BillId).ThenBy(l => l.Id)
            .Select(l => new LastCost(NetUnitCost(l.UnitCost, l.Total, l.Discount), l.Currency, l.Date, l.ExchangeRate, l.CreatedAt))
            .First());

    /// <summary>A bill line's cost of one unit after its share of the bill's discount.</summary>
    private static decimal NetUnitCost(decimal unitCost, decimal total, decimal discount) => discount == 0 ? unitCost : unitCost * total / (total + discount);

    /// <summary>What one unit costs, as recorded: the last purchase, else the typed estimate.</summary>
    private static async Task<Dictionary<int, LastCost>> CostOfAsync(GymDbContext db, CancellationToken ct)
    {
        var result = (await db.ProductCosts.AsNoTracking().ToListAsync(ct))
            .ToDictionary(c => c.ProductId, c => new LastCost(c.Cost, c.Currency, null, null, c.UpdatedAt));
        foreach (var (product, last) in await LastCostsAsync(db, ct))
        {
            result[product] = last;
        }

        return result;
    }

    private async Task<List<ProductCostDto>> CostsAsync(IQueryable<Product> query, MoneyConverter money, CancellationToken ct)
    {
        var typed = await db.ProductCosts.AsNoTracking().ToDictionaryAsync(c => c.ProductId, ct);
        var last = await LastCostsAsync(db, ct);
        return (await query.ToListAsync(ct))
            .OrderBy(p => p.NameEn, StringComparer.OrdinalIgnoreCase)
            .Select(p =>
            {
                var bought = last.GetValueOrDefault(p.Id);
                return new ProductCostDto(
                    p.Id, p.NameEn, p.NameAr, p.Unit, p.Price, p.PriceCurrency, typed.TryGetValue(p.Id, out var cost) ? money.Amount(cost.Currency, cost.Cost, null, cost.UpdatedAt) : null,
                    bought is null ? null : QuantityRules.Trim(Math.Round(bought.UnitCost, 4, MidpointRounding.AwayFromZero)), bought?.Currency, bought?.Date);
            })
            .ToList();
    }

    internal static WarehouseDto ToDto(Warehouse w) => new(w.Id, w.Code, w.NameEn, w.NameAr, w.IsMain, w.SortOrder, w.IsActive);

    internal static NotFoundException NotFound(int id) => new("warehouse_not_found", $"Warehouse {id} does not exist.");

    private static NotFoundException DocumentNotFound(int id) => new("stock_document_not_found", $"Stock document {id} does not exist.");

    /// <summary>The section that bears an item's cost (null: General) and what one unit cost (null: unknown).</summary>
    private sealed record Carrier(int? SectionId, decimal? UnitCost, Currency Currency, decimal? Rate);

    private sealed record LastCost(decimal UnitCost, Currency Currency, DateOnly? Date, decimal? Rate, DateTime At);
}
