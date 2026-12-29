using Gym.Contracts;
using Gym.Domain;

namespace Gym.Client.Sample;

/// <summary>The bakery's shelf for the screenshots: its 21 items with prices, some stock, today's sales, a trader.</summary>
public sealed partial class SampleGymApi
{
    /// <summary>The first bakery item; the others follow in the order of <see cref="BakeryItems"/>.</summary>
    public const int FirstBakeryItem = 201;

    /// <summary>
    /// Puts the bakery's categories and items on the shelf and takes the gym's shakes and supplements off (their old sales stay).
    /// Before anyone logs in. The unit tests keep the plain sample.
    /// </summary>
    public void AddBakery()
    {
        for (var i = 0; i < categories.Count; i++)
        {
            categories[i] = categories[i] with { SortOrder = categories[i].SortOrder + 10, IsActive = categories[i].Id == 1 };
        }

        foreach (var row in products.Where(p => p.CategoryId != 1 && p.IsForSale))
        {
            row.IsActive = false;
        }

        var shelf = ProductCategory.Defaults().Select((c, i) => { c.Id = 11 + i; return c; }).ToList();
        categories.InsertRange(0, shelf.Select(c => new CategoryDto(c.Id, c.NameEn, c.NameAr, c.SortOrder, c.IsActive)));

        // The price of a kilo (or a piece), and what is on the shelf: in kilos or pieces; null: never entered.
        Dictionary<string, (decimal Price, decimal? Stock)> known = new(StringComparer.Ordinal)
        {
            ["samoon"] = (0.80m, 42.5m), ["toast"] = (0.70m, 25), ["croissant"] = (0.35m, 64), ["eclair"] = (0.50m, 8), ["ras-abed"] = (0.30m, 90),
            ["mahlaya"] = (0.60m, 14), ["muhallabia"] = (0.50m, null), ["cake-dry-medium"] = (3.00m, 11), ["cake-decorated"] = (3.00m, null),
            ["barazek"] = (6.00m, 12), ["sable"] = (6.50m, 9.5m), ["biscuit"] = (4.50m, 20), ["ghraybeh"] = (6.00m, 7), ["biscuit-anise"] = (4.50m, 13),
            ["biscuit-seeds"] = (5.00m, 6), ["kaak-butter"] = (5.50m, 15), ["maamoul-walnut"] = (9.00m, 1), ["maamoul-date"] = (7.00m, 18), ["date-ajwa"] = (10.00m, 5),
            ["success"] = (0m, 4), ["petit-four"] = (8.00m, 10),
        };
        var delivery = At(Today.AddDays(-1), 7, 0);
        var id = FirstBakeryItem;
        foreach (var item in BakeryItems.Create(shelf, Currency.Usd, delivery))
        {
            var (price, stock) = known[item.Icon!];
            var row = new ProductRow
            {
                Id = id++, NameEn = item.NameEn, NameAr = item.NameAr, CategoryId = item.CategoryId, Unit = item.Unit, TracksStock = item.TracksStock, Icon = item.Icon,
                MinStock = item.TracksStock ? 5 : 0, WholesalePrice = item.Options.Count == 0 ? CurrencyRules.RoundUsd(price * 0.8m) : null,
            };
            row.Options = item.Options.Select((o, i) =>
            {
                var each = o.Kind switch
                {
                    ProductOptionKind.Custom => 0m,
                    ProductOptionKind.Size => CurrencyRules.RoundUsd(price * (i + 1)),
                    _ => CurrencyRules.RoundUsd(price * o.Quantity),
                };
                return new ProductOptionDto((row.Id * 10) + i, row.Id, o.NameEn, o.NameAr, o.Kind, o.Quantity, each, each > 0 ? CurrencyRules.RoundUsd(each * 0.8m) : null, o.SortOrder, o.IsActive);
            }).ToList();
            row.Price = SellingRules.UnitPriceOf(row.Options.Select(o => o.ToRules()), Currency.Usd) ?? price;
            products.Add(row);
            if (stock is > 0 and var goods)
            {
                AddMovement(row, goods, StockMovementType.StockIn, null, "من الورشة", delivery);
            }
        }

        people.Add(new PersonDto(people.Max(p => p.Id) + 1, "حلويات الشام", "0900000013", null, true, IsTrader: true));
        var trader = people[^1].Id;

        // Today at the till: boxes, bread by weight, a cake on order, ten éclairs with eight on the shelf, a kilo and a half of
        // maamoul with one kilo, and the trader's order with a part paid at once.
        firstBakerySale = sales.Max(s => s.Id) + 1;
        var before = current;
        current = staff.First(s => s.Role == StaffRole.Cashier && s.IsActive);
        Sell(null, null, Line("croissant", 4), Line("samoon", 1, 0, 1.35m), Line("barazek", 1, 1));
        Sell(null, null, Line("kaak-butter", 2), Line("maamoul-date", 1, 1));
        Sell(null, null, Line("eclair", 10), Line("croissant", 6));
        Sell(null, null, Line("maamoul-walnut", 1), Line("maamoul-walnut", 1, 1));
        Sell(null, null, Line("cake-decorated", 1, 2));
        Sell(null, null, Line("samoon", 1, 0, 2.2m), Line("croissant", 2), Line("ras-abed", 6));
        Sell(trader, 20m, Line("petit-four", 3, 1), Line("barazek", 4, 1), Line("croissant", 20));

        // The cake orders: today's, one whose hour is over, the coming ones, one delivered.
        Order("أبو كريم", "0900000014", At(Today, 23, 30), 2, 8, "عيد ميلاد سعيد يا كريم", 5m);
        Order("ليلى", "0900000015", At(Today, 23, 0), 1, 6, null, 0m, "بدون مكسرات");
        Order("نور", "0900000016", At(Today.AddDays(-1), 18, 0), 5, 25, "مبارك التخرج", 10m, custom: "ثلاث طبقات، شوكولا وفريز", price: 35m);
        Order("سامر", "0900000017", At(Today.AddDays(1), 16, 30), 4, 12, "ألف مبروك", 6m);
        Order("هدى", null, At(Today.AddDays(3), 12, 0), 2, 8, null, 4m);
        _ = SetCakeOrderReadyAsync(cakeOrders[1].Id);
        _ = DeliverCakeOrderAsync(Order("أم أحمد", "0900000018", At(Today, 9, 0), 0, 4, "سنة حلوة", 2m).Id, new DeliverCakeOrderRequest("Cafeteria 1"));
        current = before;

        void Sell(int? personId, decimal? paidNow, params SaleLineRequest[] lines) => _ = CreateSaleAsync(new CreateSaleRequest(
            "Cafeteria 1", lines, null, OnAccount: personId is { } person ? new OnAccountRequest(PersonId: person) : null, PaidNow: paidNow));

        CakeOrderDto Order(string name, string? phone, DateTime due, int way, int count, string? text, decimal deposit, string? note = null, string? custom = null, decimal? price = null)
        {
            var cake = products.First(p => p.Icon == "cake-decorated");
            var option = cake.Options[way];
            return CreateCakeOrderAsync(new SaveCakeOrderRequest(name, phone, cake.Id, option.Id, custom, count, text, note, due, price ?? option.Price, deposit)).GetAwaiter().GetResult();
        }

        SaleLineRequest Line(string icon, int count, int way = 0, decimal? weight = null)
        {
            var row = products.First(p => p.Icon == icon);
            return new SaleLineRequest(row.Id, count, row.Options.Count > 0 ? row.Options[way].Id : null, weight);
        }
    }
}
