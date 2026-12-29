namespace Gym.Domain;

/// <summary>
/// The bakery's first items (docs/PLAN.md "Selling (Deniz)"): the 21 items with their ways of selling and
/// drawings, into a new database only. Every price is 0, "not set yet": the till asks for it instead of selling at 0. Boxes of
/// 100, 200 and 250 g wait switched off.
/// </summary>
public static class BakeryItems
{
    /// <param name="categories">The saved <see cref="ProductCategory.Defaults"/>, in their order.</param>
    public static IReadOnlyList<Product> Create(IReadOnlyList<ProductCategory> categories, Currency currency, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(categories);
        var (bread, pastries, cakes, boxes) = (categories[0].Id, categories[1].Id, categories[2].Id, categories[3].Id);
        return
        [
            Item(bread, "Bread rolls (samoon)", "صمون", "samoon", ProductUnit.Kilogram, Way(ProductOptionKind.Weight, "By weight", "بالوزن", 1m, 1)),
            Item(bread, "Toast", "توست", "toast"),
            Item(pastries, "Croissant", "كروسان", "croissant"),
            Item(pastries, "Éclair", "كلير", "eclair"),
            Item(pastries, "Chocolate dome", "راس العبد", "ras-abed"),
            Item(pastries, "Mahlaya", "محلاية", "mahlaya"),
            Item(pastries, "Milk pudding", "مهلبية", "muhallabia"),
            Item(cakes, "Plain cake", "كيك ناشف", "cake-dry-medium", ProductUnit.Piece,
                Way(ProductOptionKind.Size, "Small", "صغير", 1m, 1), Way(ProductOptionKind.Size, "Medium", "وسط", 1m, 2), Way(ProductOptionKind.Size, "Large", "كبير", 1m, 3)),
            Decorated(),
            Box("Barazek", "برازق", "barazek"),
            Box("Sablé", "سابليه", "sable"),
            Box("Biscuits", "بسكوت", "biscuit"),
            Box("Ghraybeh", "غريبة", "ghraybeh"),
            Box("Anise biscuits", "بسكوت يانسون", "biscuit-anise"),
            Box("Seed biscuits", "بسكوت بالبزر", "biscuit-seeds"),
            Box("Butter kaak", "كعك بزبدة", "kaak-butter"),
            Box("Walnut maamoul", "معمول بجوز", "maamoul-walnut"),
            Box("Date maamoul", "معمول بعجوة", "maamoul-date"),
            Box("Decorated dates", "عجوة تمر مزينة", "date-ajwa"),
            Box("Succès", "سوكسيه", "success"),
            Box("Petit four", "بيتفور", "petit-four"),
        ];

        // Made when it is ordered: nothing on a shelf to count.
        Product Decorated()
        {
            var people = new[] { 4, 6, 8, 10, 12 };
            var ways = people.Select((n, i) => Way(ProductOptionKind.Size, $"For {n} people", n == 4 || n == 6 || n == 8 || n == 10 ? $"{n} أشخاص" : $"{n} شخصًا", 1m, i + 1))
                .Append(Way(ProductOptionKind.Custom, "As ordered", "حسب الطلب", 1m, people.Length + 1));
            var cake = Item(cakes, "Filled decorated cake", "كيك محشي ومزين", "cake-decorated", ProductUnit.Piece, [.. ways]);
            cake.TracksStock = false;
            return cake;
        }

        Product Box(string en, string ar, string icon) => Item(
            boxes, en, ar, icon, ProductUnit.Kilogram,
            Way(ProductOptionKind.Pack, "Half-kilo box", "علبة نص كيلو", 0.5m, 1), Way(ProductOptionKind.Pack, "Kilo box", "علبة كيلو", 1m, 2),
            Way(ProductOptionKind.Pack, "100 g box", "علبة 100 غ", 0.1m, 3, active: false), Way(ProductOptionKind.Pack, "200 g box", "علبة 200 غ", 0.2m, 4, active: false),
            Way(ProductOptionKind.Pack, "250 g box", "علبة 250 غ", 0.25m, 5, active: false));

        Product Item(int category, string en, string ar, string icon, ProductUnit unit = ProductUnit.Piece, params ProductOption[] ways) => new()
        {
            CategoryId = category, NameEn = en, NameAr = ar, Icon = icon, Unit = unit, PriceCurrency = currency, Options = [.. ways], CreatedAt = now, UpdatedAt = now,
        };

        static ProductOption Way(ProductOptionKind kind, string en, string ar, decimal quantity, int order, bool active = true) =>
            new() { Kind = kind, NameEn = en, NameAr = ar, Quantity = quantity, SortOrder = order, IsActive = active };
    }
}
