namespace Gym.Domain;

/// <summary>A cafeteria category (Drinks, Shakes, Snacks, Supplements, ...).</summary>
public class ProductCategory
{
    public const int NameMaxLength = 100;

    public int Id { get; set; }

    public string NameEn { get; set; } = "";

    public string NameAr { get; set; } = "";

    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;

    public static IReadOnlyList<ProductCategory> Defaults() =>
    [
        new() { NameEn = "Bread", NameAr = "خبز", SortOrder = 1 },
        new() { NameEn = "Pastries", NameAr = "حلويات بالقطعة", SortOrder = 2 },
        new() { NameEn = "Cakes", NameAr = "كيك", SortOrder = 3 },
        new() { NameEn = "Sweets by the box", NameAr = "حلويات بالعلبة", SortOrder = 4 },
    ];
}

/// <summary>A cafeteria item. Its stock is the sum of its stock movements.</summary>
public class Product
{
    public const int NameMaxLength = 200;
    public const int BarcodeMaxLength = 64;
    public const int IconMaxLength = 40;

    public int Id { get; set; }

    public string NameEn { get; set; } = "";

    public string NameAr { get; set; } = "";

    public int CategoryId { get; set; }

    public ProductCategory? Category { get; set; }

    /// <summary>Unique when present.</summary>
    public string? Barcode { get; set; }

    /// <summary>In <see cref="PriceCurrency"/> (the gym's input currency).</summary>
    public decimal Price { get; set; }

    /// <summary>The currency of <see cref="Price"/>: the input currency when it was set (converted when it changes).</summary>
    public Currency PriceCurrency { get; set; } = Currency.Usd;

    /// <summary>For a trader, in <see cref="PriceCurrency"/>; null: the retail price.</summary>
    public decimal? WholesalePrice { get; set; }

    /// <summary>The key of its drawing on the till (<c>ProductIcons</c>); null: its category's icon.</summary>
    public string? Icon { get; set; }

    /// <summary>Low stock = current stock below this number.</summary>
    public decimal MinStock { get; set; }

    /// <summary>The unit its stock is kept in (A1).</summary>
    public ProductUnit Unit { get; set; }

    /// <summary>False: a raw material, bought, moved and counted but never shown on the till (A1).</summary>
    public bool IsForSale { get; set; } = true;

    /// <summary>False: made to order (coffee, tea), so selling it never needs stock and makes no stock movement (A1).</summary>
    public bool TracksStock { get; set; } = true;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public List<StockMovement> Movements { get; set; } = [];

    /// <summary>The ways it is sold; none: by the piece at <see cref="Price"/>.</summary>
    public List<ProductOption> Options { get; set; } = [];

    /// <summary>Trims; empty → null.</summary>
    public static string? NormalizeBarcode(string? barcode) =>
        string.IsNullOrWhiteSpace(barcode) ? null : barcode.Trim();
}
