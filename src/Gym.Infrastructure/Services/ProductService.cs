namespace Gym.Infrastructure.Services;

/// <summary>Cafeteria categories and products. Product lists include the current stock.</summary>
public sealed class ProductService(GymDbContext db, GymClock clock, SettingsService settings)
{
    /// <summary>A station: an item's stock is the one in its own warehouse. Null (the server): in all warehouses (A1).</summary>
    public int? WarehouseId { get; init; }

    public async Task<IReadOnlyList<CategoryDto>> ListCategoriesAsync(bool includeInactive, CancellationToken ct = default) =>
        await db.ProductCategories.AsNoTracking()
            .Where(c => includeInactive || c.IsActive)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.NameEn)
            .Select(c => new CategoryDto(c.Id, c.NameEn, c.NameAr, c.SortOrder, c.IsActive))
            .ToListAsync(ct);

    public async Task<CategoryDto> CreateCategoryAsync(SaveCategoryRequest request, CancellationToken ct = default)
    {
        var category = new ProductCategory();
        Apply(category, request);
        db.ProductCategories.Add(category);
        await db.SaveChangesAsync(ct);
        return ToDto(category);
    }

    public async Task<CategoryDto> UpdateCategoryAsync(int id, SaveCategoryRequest request, CancellationToken ct = default)
    {
        var category = await db.ProductCategories.FindAsync([id], ct) ?? throw CategoryNotFound(id);
        Apply(category, request);
        await db.SaveChangesAsync(ct);
        return ToDto(category);
    }

    public async Task<IReadOnlyList<ProductDto>> ListAsync(string? text, int? categoryId, bool includeInactive, CancellationToken ct = default)
    {
        var query = db.Products.AsNoTracking().Where(p => includeInactive || p.IsActive);
        if (categoryId is { } category)
        {
            query = query.Where(p => p.CategoryId == category);
        }

        if (!string.IsNullOrWhiteSpace(text))
        {
            var term = text.Trim();
            var pattern = "%" + Guard.EscapeLike(term) + "%";
            query = db.IsSqlite
                ? query.Where(p => EF.Functions.Like(p.NameEn, pattern, "\\") || EF.Functions.Like(p.NameAr, pattern, "\\") || p.Barcode == term)
                : query.Where(p => EF.Functions.ILike(p.NameEn, pattern) || EF.Functions.ILike(p.NameAr, pattern) || p.Barcode == term);
        }

        return await ToDtosAsync(query.OrderBy(p => p.Category!.SortOrder).ThenBy(p => p.NameEn), ct);
    }

    public async Task<ProductDto> GetAsync(int id, CancellationToken ct = default) =>
        (await ToDtosAsync(db.Products.AsNoTracking().Where(p => p.Id == id), ct)).SingleOrDefault() ?? throw ProductNotFound(id);

    public async Task<ProductDto> GetByBarcodeAsync(string barcode, CancellationToken ct = default)
    {
        var code = Product.NormalizeBarcode(barcode);
        var found = code is null
            ? null
            : (await ToDtosAsync(db.Products.AsNoTracking().Where(p => p.Barcode == code), ct)).SingleOrDefault();
        return found ?? throw new NotFoundException("product_not_found", $"No product has the barcode {code}.");
    }

    public async Task<ProductDto> CreateAsync(SaveProductRequest request, CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var product = new Product { CreatedAt = now };
        await ApplyAsync(product, request, ct);
        product.UpdatedAt = now;
        db.Products.Add(product);
        await db.SaveChangesOrConflictAsync(ct);
        return await GetAsync(product.Id, ct);
    }

    public async Task<ProductDto> UpdateAsync(int id, SaveProductRequest request, CancellationToken ct = default)
    {
        var product = await db.Products.Include(p => p.Options).FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw ProductNotFound(id);
        await ApplyAsync(product, request, ct);
        product.UpdatedAt = clock.UtcNow;
        await db.SaveChangesOrConflictAsync(ct);
        return await GetAsync(id, ct);
    }

    internal static NotFoundException ProductNotFound(int id) => new("product_not_found", $"Product {id} does not exist.");

    private static NotFoundException CategoryNotFound(int id) => new("category_not_found", $"Category {id} does not exist.");

    private async Task<List<ProductDto>> ToDtosAsync(IQueryable<Product> query, CancellationToken ct)
    {
        var warehouse = WarehouseId;
        var ways = (await db.ProductOptions.AsNoTracking().Where(o => query.Any(p => p.Id == o.ProductId)).OrderBy(o => o.SortOrder).ThenBy(o => o.Id).ToListAsync(ct))
            .ToLookup(o => o.ProductId, o => new ProductOptionDto(
                o.Id, o.ProductId, o.NameEn, o.NameAr, o.Kind, QuantityRules.Trim(o.Quantity), o.Price, o.WholesalePrice, o.SortOrder, o.IsActive));
        var rows = await query
            .Select(p => new
            {
                Product = p,
                CategoryNameEn = p.Category!.NameEn,
                CategoryNameAr = p.Category.NameAr,
                Stock = p.Movements.Where(m => warehouse == null || m.WarehouseId == warehouse).Sum(m => m.Quantity),
                Entered = p.Movements.Any(m => m.SaleId == null),
            })
            .ToListAsync(ct);

        return rows
            .Select(r => new ProductDto(
                r.Product.Id,
                r.Product.NameEn,
                r.Product.NameAr,
                r.Product.CategoryId,
                r.CategoryNameEn,
                r.CategoryNameAr,
                r.Product.Barcode,
                r.Product.Price,
                QuantityRules.Trim(r.Product.MinStock),
                r.Product.IsActive,
                QuantityRules.Trim(r.Stock),
                r.Product.TracksStock && StockRules.IsLow(r.Stock, r.Product.MinStock),
                r.Product.PriceCurrency,
                r.Product.Unit,
                r.Product.IsForSale,
                r.Product.TracksStock,
                r.Product.WholesalePrice,
                r.Product.Icon,
                ways[r.Product.Id].ToList(),
                r.Entered))
            .ToList();
    }

    private async Task ApplyAsync(Product product, SaveProductRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var nameEn = Guard.Optional(request.NameEn, "English name", Product.NameMaxLength);
        var nameAr = Guard.Optional(request.NameAr, "Arabic name", Product.NameMaxLength);
        if (nameEn is null && nameAr is null)
        {
            throw new DomainException("validation", "The product needs a name.");
        }

        product.NameEn = nameEn ?? nameAr!;
        product.NameAr = nameAr ?? nameEn!;
        var currency = await settings.GetInputCurrencyAsync(ct);
        product.Price = CurrencyRules.CheckAmount(request.Price, currency, "Price");
        product.PriceCurrency = currency;
        product.MinStock = CheckMinStock(request.MinStock);
        product.IsActive = request.IsActive;

        // A1: an app from before it does not send these: the item keeps them.
        product.Unit = request.Unit is { } unit ? Guard.Defined(unit, "Unit") : product.Unit;
        product.IsForSale = request.IsForSale ?? product.IsForSale;
        product.TracksStock = request.TracksStock ?? product.TracksStock;

        var barcode = Product.NormalizeBarcode(request.Barcode);
        if (barcode is { Length: > Product.BarcodeMaxLength })
        {
            throw new DomainException("validation", $"Barcode can be at most {Product.BarcodeMaxLength} characters.");
        }

        if (barcode is not null && await db.Products.AnyAsync(p => p.Barcode == barcode && p.Id != product.Id, ct))
        {
            throw DbErrors.ToConflict("ux_products_barcode");
        }

        product.Barcode = barcode;
        if (!await db.ProductCategories.AnyAsync(c => c.Id == request.CategoryId, ct))
        {
            throw CategoryNotFound(request.CategoryId);
        }

        product.CategoryId = request.CategoryId;
        if (request.Options is { } options)
        {
            product.WholesalePrice = request.WholesalePrice is { } wholesale ? CurrencyRules.CheckAmount(wholesale, currency, "Price") : null;
            product.Icon = Guard.Optional(request.Icon, "Picture", Product.IconMaxLength);
            ApplyOptions(product, options, currency);
        }
    }

    /// <summary>The ways of selling as the form has them. One that is left out is switched off, never deleted: old receipts name it.</summary>
    private static void ApplyOptions(Product product, IReadOnlyList<SaveProductOptionRequest> wanted, Currency currency)
    {
        foreach (var gone in product.Options.Where(o => wanted.All(w => w.Id != o.Id)))
        {
            gone.IsActive = false;
        }

        foreach (var request in wanted)
        {
            var option = request.Id is { } id
                ? product.Options.FirstOrDefault(o => o.Id == id) ?? throw new NotFoundException("option_not_found", "This way of selling does not exist.")
                : null;
            if (option is null)
            {
                option = new ProductOption();
                product.Options.Add(option);
            }

            var nameEn = Guard.Optional(request.NameEn, "English name", ProductOption.NameMaxLength);
            var nameAr = Guard.Optional(request.NameAr, "Arabic name", ProductOption.NameMaxLength);
            option.NameEn = nameEn ?? nameAr ?? throw new DomainException("validation", "The way of selling needs a name.");
            option.NameAr = nameAr ?? nameEn!;
            option.Kind = Guard.Defined(request.Kind, "Kind");
            option.Quantity = option.Kind == ProductOptionKind.Weight ? 1 : QuantityRules.CheckPositive(request.Quantity);
            option.Price = CurrencyRules.CheckAmount(request.Price, currency, "Price");
            option.WholesalePrice = request.WholesalePrice is { } wholesale ? CurrencyRules.CheckAmount(wholesale, currency, "Price") : null;
            option.SortOrder = request.SortOrder;
            option.IsActive = request.IsActive;
        }

        // The stock's value and the margin need the price of one unit; the till never reads it.
        product.Price = SellingRules.UnitPriceOf(product.Options, currency) ?? product.Price;
    }

    private static decimal CheckMinStock(decimal quantity) => quantity is >= 0 and <= QuantityRules.Max
        ? QuantityRules.Round(quantity)
        : throw new DomainException("validation", "The minimum stock must be 0 or more.");

    private static void Apply(ProductCategory category, SaveCategoryRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var nameEn = Guard.Optional(request.NameEn, "English name", ProductCategory.NameMaxLength);
        var nameAr = Guard.Optional(request.NameAr, "Arabic name", ProductCategory.NameMaxLength);
        if (nameEn is null && nameAr is null)
        {
            throw new DomainException("validation", "The category needs a name.");
        }

        category.NameEn = nameEn ?? nameAr!;
        category.NameAr = nameAr ?? nameEn!;
        category.SortOrder = request.SortOrder;
        category.IsActive = request.IsActive;
    }

    private static CategoryDto ToDto(ProductCategory c) => new(c.Id, c.NameEn, c.NameAr, c.SortOrder, c.IsActive);
}
