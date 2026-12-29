namespace Gym.Infrastructure.Services;

/// <summary>
/// Stock-in, adjustments and stock levels. Current stock = sum of the stock movements, per warehouse (A1) or in all of them.
/// </summary>
public sealed class StockService(GymDbContext db, GymClock clock)
{
    public const int MaxStockIn = 1_000_000;
    public const int MaxListSize = 1000;

    /// <summary>A station: the stock of its own warehouse is shown, and its stock-in goes there. Null (the server): all warehouses.</summary>
    public int? WarehouseId { get; init; }

    public async Task<StockLevelDto> StockInAsync(StockInRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var quantity = QuantityRules.CheckPositive(request.Quantity);
        var note = Guard.Optional(request.Note, "Note", StockMovement.NoteMaxLength);
        if (!await db.Products.AnyAsync(p => p.Id == request.ProductId, ct))
        {
            throw ProductService.ProductNotFound(request.ProductId);
        }

        var warehouse = await WarehouseOfAsync(request.WarehouseId, ct);
        db.StockMovements.Add(new StockMovement
        {
            ProductId = request.ProductId,
            WarehouseId = warehouse,
            Quantity = quantity,
            Type = StockMovementType.StockIn,
            Note = note,
            StaffId = staffId,
            At = clock.UtcNow,
        });
        await db.SaveChangesAsync(ct);
        return (await GetLevelsAsync([request.ProductId], lowOnly: false, ct)).Single();
    }

    /// <summary>Corrects the stock by a change or to a counted quantity. The stock cannot go below zero.</summary>
    public Task<StockLevelDto> AdjustAsync(StockAdjustmentRequest request, int staffId, CancellationToken ct = default) =>
        AdjustAsync(request, staffId, allowNegative: false, ct);

    /// <summary>
    /// Corrects the stock. <paramref name="allowNegative"/>: a change made offline on a cafeteria PC (the stock may end
    /// below zero; the admin gets an alert).
    /// </summary>
    public async Task<StockLevelDto> AdjustAsync(StockAdjustmentRequest request, int staffId, bool allowNegative, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var note = Guard.Optional(request.Note, "Note", StockMovement.NoteMaxLength);

        await using var transaction = await Transactions.BeginAsync(db, ct);
        var products = await LockProductsAsync([request.ProductId], ct);
        if (products.Count == 0)
        {
            throw ProductService.ProductNotFound(request.ProductId);
        }

        var warehouse = await WarehouseOfAsync(request.WarehouseId, ct);
        var current = (await CurrentStockAsync([request.ProductId], warehouse, ct)).GetValueOrDefault(request.ProductId);
        var delta = StockRules.AdjustmentDelta(current, Rounded(request.Delta), Rounded(request.CountedQuantity), allowNegative);
        if (delta != 0)
        {
            db.StockMovements.Add(new StockMovement
            {
                ProductId = request.ProductId,
                WarehouseId = warehouse,
                Quantity = delta,
                Type = StockMovementType.Adjustment,
                Note = note,
                StaffId = staffId,
                At = clock.UtcNow,
            });
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
        return (await GetLevelsAsync([request.ProductId], lowOnly: false, ct)).Single();
    }

    /// <summary>Stock of the given products (any state), or of all active products when <paramref name="productIds"/> is null.</summary>
    public async Task<IReadOnlyList<StockLevelDto>> GetLevelsAsync(IReadOnlyCollection<int>? productIds, bool lowOnly, CancellationToken ct = default)
    {
        var query = db.Products.AsNoTracking();
        if (productIds is null)
        {
            query = query.Where(p => p.IsActive);
        }
        else
        {
            var ids = productIds.ToList();
            query = query.Where(p => ids.Contains(p.Id));
        }

        var warehouse = WarehouseId;
        var rows = await query
            .OrderBy(p => p.NameEn).ThenBy(p => p.Id)
            .Select(p => new
            {
                p.Id, p.NameEn, p.NameAr, p.MinStock, p.TracksStock, Stock = p.Movements.Where(m => warehouse == null || m.WarehouseId == warehouse).Sum(m => m.Quantity),
                Entered = p.Movements.Any(m => m.SaleId == null),
            })
            .ToListAsync(ct);

        return rows
            .Select(r => new StockLevelDto(
                r.Id, r.NameEn, r.NameAr, QuantityRules.Trim(r.Stock), QuantityRules.Trim(r.MinStock), r.TracksStock && StockRules.IsLow(r.Stock, r.MinStock), warehouse, r.Entered))
            .Where(l => !lowOnly || l.IsLow)
            .ToList();
    }

    public async Task<IReadOnlyList<StockMovementDto>> ListMovementsAsync(int? productId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var (start, end) = clock.UtcRange(from, to);
        var query = db.StockMovements.AsNoTracking().Where(m => m.At >= start && m.At < end);
        if (productId is { } id)
        {
            query = query.Where(m => m.ProductId == id);
        }

        return (await query
                .OrderByDescending(m => m.At).ThenByDescending(m => m.Id)
                .Take(MaxListSize)
                .Select(m => new StockMovementDto(
                    m.Id, m.ProductId, m.Product!.NameEn, m.Product.NameAr, m.Quantity, m.Type, m.SaleId, m.Note, m.Staff!.FullName, m.At, m.WarehouseId))
                .ToListAsync(ct))
            .Select(m => m with { Quantity = QuantityRules.Trim(m.Quantity) })
            .ToList();
    }

    /// <summary>The warehouse asked for, else the station's, else the cafeteria's (an app from before A1).</summary>
    private async Task<int> WarehouseOfAsync(int? wanted, CancellationToken ct) =>
        wanted is not { } id ? WarehouseId ?? AccountingIds.CafeteriaWarehouse
        : await db.Warehouses.AnyAsync(w => w.Id == id, ct) ? id
        : throw new NotFoundException("warehouse_not_found", $"Warehouse {id} does not exist.");

    /// <summary>The items that ever had a quantity (entered, bought, moved, counted): not only sales and their returns.</summary>
    public async Task<HashSet<int>> EnteredAsync(IReadOnlyCollection<int> productIds, CancellationToken ct = default)
    {
        var ids = productIds.ToList();
        return (await db.StockMovements.AsNoTracking().Where(m => ids.Contains(m.ProductId) && m.SaleId == null).Select(m => m.ProductId).Distinct().ToListAsync(ct)).ToHashSet();
    }

    private static decimal? Rounded(decimal? quantity) => quantity is { } value ? QuantityRules.Round(value) : null;

    /// <summary>
    /// Locks the product rows (in id order, so two tills never deadlock) until the transaction ends.
    /// Stock read after this sees every sale committed before.
    /// </summary>
    internal Task<List<Product>> LockProductsAsync(int[] productIds, CancellationToken ct) =>
        Locks.IsPostgres(db)
            ? db.Products.FromSql($"SELECT * FROM products WHERE id = ANY({productIds}) ORDER BY id FOR UPDATE").ToListAsync(ct)
            : db.Products.Where(p => productIds.Contains(p.Id)).OrderBy(p => p.Id).ToListAsync(ct);

    /// <summary>The stock of the products in a warehouse (null: in all of them).</summary>
    internal Task<Dictionary<int, decimal>> CurrentStockAsync(IReadOnlyCollection<int> productIds, int? warehouseId, CancellationToken ct)
    {
        var ids = productIds.ToList();
        return db.StockMovements
            .Where(m => ids.Contains(m.ProductId) && (warehouseId == null || m.WarehouseId == warehouseId))
            .GroupBy(m => m.ProductId)
            .Select(g => new { ProductId = g.Key, Quantity = g.Sum(m => m.Quantity) })
            .ToDictionaryAsync(x => x.ProductId, x => x.Quantity, ct);
    }
}
