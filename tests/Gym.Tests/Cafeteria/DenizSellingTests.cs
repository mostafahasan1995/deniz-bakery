using Gym.Admin.Logic;
using Gym.Cafeteria;
using Gym.Cafeteria.Sales;
using Gym.Client.Sample;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Tests.Cafeteria;

/// <summary>The bakery's selling (docs/PLAN.md "Selling (Deniz)") in the apps: the cart, the weight keypad, the item form, the lists.</summary>
public sealed class DenizSellingTests
{
    private static readonly ProductDto Barazek = new(
        21, "Barazek", "برازق", 1, "Sweets", "حلويات", null, 75_000m, 0, true, 2, false, PriceCurrency: Currency.Syp, Unit: ProductUnit.Kilogram, WholesalePrice: null, Options:
        [
            new(1, 21, "Half-kilo box", "علبة نص كيلو", ProductOptionKind.Pack, 0.5m, 40_000m, 35_000m, 1),
            new(2, 21, "Kilo box", "علبة كيلو", ProductOptionKind.Pack, 1m, 75_000m, null, 2),
            new(3, 21, "By weight", "بالوزن", ProductOptionKind.Weight, 1m, 78_000m, 70_000m, 3),
            new(4, 21, "As ordered", "حسب الطلب", ProductOptionKind.Custom, 1m, 0m, null, 4),
            new(5, 21, "100 g box", "علبة 100 غ", ProductOptionKind.Pack, 0.1m, 0m, null, 5),
        ]);

    private static SellChoice Way(int index, decimal? weight = null, string? text = null, decimal? price = null) => new(Barazek.Options![index], weight, text, price);

    /// <summary>2 half kilos (80,000), a kilo (75,000), 0.735 kg by weight (57,330 → 57,500): 212,500 and 2.735 kg.</summary>
    [Fact]
    public void Each_way_is_a_line_of_its_own_and_the_goods_add_up()
    {
        var cart = new Cart { Language = AppLanguage.Arabic };
        cart.SetPricing(trader: false, 500);
        Assert.Equal(AddResult.Added, cart.Add(Barazek, Way(0)));
        cart.Add(Barazek, Way(1));
        cart.Add(Barazek, Way(0));
        cart.Add(Barazek, Way(2, 0.735m));

        Assert.Equal([("برازق · علبة نص كيلو", 2, 80_000m), ("برازق · علبة كيلو", 1, 75_000m), ("برازق · 0.735 كغ", 1, 57_500m)], cart.Lines.Select(l => (l.Name, l.Quantity, l.LineTotal)));
        Assert.Equal((212_500m, 2.735m), (cart.Total, cart.GoodsOf(21)));

        // Another weight is another line; the same one is raised.
        cart.Add(Barazek, Way(2, 0.5m));
        cart.Add(Barazek, Way(2, 0.5m));
        Assert.Equal((4, 2, 39_000m), (cart.Lines.Count, cart.Lines[3].Quantity, cart.Lines[3].UnitPrice));
    }

    [Fact]
    public void A_trader_gets_the_wholesale_prices_where_there_are_any()
    {
        var cart = new Cart();
        cart.SetPricing(trader: false, 500);
        cart.Add(Barazek, Way(0));
        cart.Add(Barazek, Way(1));
        cart.Add(Barazek, Way(2, 0.5m));
        cart.SetPricing(trader: true, 500);
        Assert.Equal([35_000m, 75_000m, 35_000m], cart.Lines.Select(l => l.UnitPrice));
        Assert.All(cart.Lines, l => Assert.False(l.IsPriceChanged));

        Cart.ChangePrice(cart.Lines[1], 70_000m);
        Assert.Equal((70_000m, true, 140_000m), (cart.Lines[1].UnitPrice, cart.Lines[1].IsPriceChanged, cart.Total));
        cart.SetPricing(trader: false, 500);
        Assert.Equal([40_000m, 70_000m, 39_000m], cart.Lines.Select(l => l.UnitPrice)); // the typed price stays
        Cart.ChangePrice(cart.Lines[1], null);
        Assert.Equal((75_000m, false), (cart.Lines[1].UnitPrice, cart.Lines[1].IsPriceChanged));
    }

    [Fact]
    public void As_ordered_has_a_typed_text_and_price_and_a_way_without_a_price_is_not_sold()
    {
        var cart = new Cart { Language = AppLanguage.Arabic };
        Assert.Equal(AddResult.Added, cart.Add(Barazek, Way(3, text: "صينية كبيرة", price: 120_000m)));
        Assert.Equal(("برازق · صينية كبيرة", 120_000m, false), (cart.Lines[0].Name, cart.Lines[0].UnitPrice, cart.Lines[0].IsPriceChanged));
        Assert.Equal((AddResult.NoPrice, AddResult.NoPrice), (cart.Add(Barazek, Way(4)), cart.Add(Barazek, Way(3, text: "x"))));
        Assert.Single(cart.Lines);
    }

    [Theory]
    [InlineData("750", true, "0.75")]
    [InlineData("٧٥٠", true, "0.75")]
    [InlineData("1,25", false, "1.25")]
    [InlineData("0.4", true, null)] // less than a gram
    [InlineData("", true, null)]
    [InlineData("0", true, null)]
    [InlineData("abc", false, null)]
    public void The_weight_is_typed_in_grams_or_kilos(string text, bool grams, string? kilos) =>
        Assert.Equal(kilos is null ? null : decimal.Parse(kilos, System.Globalization.CultureInfo.InvariantCulture), new WeightEntry { Text = text, InGrams = grams }.Weight);

    [Fact]
    public void The_keypad_types_deletes_and_takes_one_point()
    {
        var entry = new WeightEntry { InGrams = false };
        foreach (var key in new[] { "1", ".", ".", "2", "5", "⌫" })
        {
            entry.Press(key);
        }

        Assert.Equal(("1.2", 1.2m), (entry.Text, entry.Weight));
        entry.InGrams = true;
        entry.Set(0.5m);
        Assert.Equal(("500", 0.5m), (entry.Text, entry.Weight));
    }

    [Fact]
    public void A_weight_is_rounded_to_what_can_be_paid()
    {
        // 9,000 × 0.75 = 6,750: a half goes up. In dollars to the cent: 0.80 × 1.333 = 1.0664.
        Assert.Equal((7_000m, 6_500m, 1.07m), (
            SellingRules.WeightPrice(9_000m, 0.75m, Currency.Syp, 500), SellingRules.WeightPrice(9_000m, 0.735m, Currency.Syp, 500), SellingRules.WeightPrice(0.80m, 1.333m, Currency.Usd, 500)));
        Assert.Equal((2m, 0.5m, 0m), (StockRules.Unrecorded(8, 10), StockRules.Unrecorded(1, 1.5m), StockRules.Unrecorded(5, 5)));
        Assert.Equal(1m, StockRules.Unrecorded(-2, 1));
    }

    [Fact]
    public void The_item_form_reads_its_ways_and_names_what_is_wrong()
    {
        var (ways, errors) = ItemWays.Read(
        [
            new(7, ProductOptionKind.Pack, "علبة نص كيلو", "", "0.5", "40,000", "35000", true),
            new(null, ProductOptionKind.Weight, "", "", "", "", "", true),
            new(null, ProductOptionKind.Custom, "", "", "1", "", "", false),
        ], Currency.Syp);
        Assert.All(errors, e => Assert.False(e.Any));
        Assert.Equal([(7, 0.5m, 40_000m, 35_000m, 1, true), (null, 1m, 0m, null, 2, true), (null, 1m, 0m, null, 3, false)],
            ways.Select(w => (w.Id, w.Quantity, w.Price, w.WholesalePrice, w.SortOrder, w.IsActive)));
        Assert.Equal("علبة نص كيلو", ways[0].NameEn); // one name is enough
        Assert.All(ways, w => Assert.NotEmpty(w.NameAr));

        (ways, errors) = ItemWays.Read([new(null, ProductOptionKind.Pack, "", "", "0", "x", "", true)], Currency.Syp);
        Assert.Empty(ways);
        Assert.True(errors[0] is { Name: not null, Quantity: not null, Price: not null, Wholesale: null });
    }

    [Fact]
    public void Every_bakery_item_has_its_drawing_and_starts_without_a_price()
    {
        var categories = ProductCategory.Defaults().Select((c, i) => { c.Id = i + 1; return c; }).ToList();
        var items = BakeryItems.Create(categories, Currency.Syp, DateTime.UtcNow);
        Assert.Equal(21, items.Count);
        var drawings = ProductPictures.All.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(25, drawings.Count);
        Assert.All(items, i => Assert.Contains(i.Icon!, drawings));
        Assert.All(items, i => Assert.True(i.Price == 0 && i.Options.All(o => o.Price == 0) && i.PriceCurrency == Currency.Syp));
        var barazek = items.Single(i => i.Icon == "barazek");
        Assert.Equal([(0.5m, true), (1m, true), (0.1m, false), (0.2m, false), (0.25m, false)], barazek.Options.OrderBy(o => o.SortOrder).Select(o => (o.Quantity, o.IsActive)));
        Assert.Equal(6, items.Single(i => i.Icon == "cake-decorated").Options.Count); // 4, 6, 8, 10, 12 people and as ordered
    }

    [Fact]
    public void Unrecorded_goods_are_added_per_cashier_and_unit()
    {
        var at = new DateTime(2026, 12, 29, 9, 0, 0, DateTimeKind.Utc);
        UnrecordedSaleDto Sold(long sale, int cashier, decimal quantity, ProductUnit unit) => new(sale, sale, at, cashier, "C" + cashier, 1, "Item", "صنف", quantity, unit);
        var cashiers = UnrecordedLists.Cashiers(
            [Sold(1, 5, 2, ProductUnit.Piece), Sold(1, 5, 0.5m, ProductUnit.Kilogram), Sold(2, 5, 1, ProductUnit.Piece), Sold(3, 6, 9, ProductUnit.Piece)], AppLanguage.English);
        Assert.Equal([(5, "Sales: 2"), (6, "Sales: 1")], cashiers.Select(c => (c.Id, c.Sales)));
        Assert.StartsWith("3 ", cashiers[0].Quantity, StringComparison.Ordinal);
        Assert.Contains("0.5 kg", cashiers[0].Quantity, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cake_orders_are_listed_by_day_and_end_with_the_money_settled()
    {
        var api = new SampleGymApi();
        api.AddBakery();
        await api.LoginAsync("admin", SampleGymApi.SamplePassword);
        var now = DateTime.UtcNow;
        var open = await api.GetCakeOrdersAsync();
        Assert.Equal(5, open.Count);
        Assert.Equal("نور", Assert.Single(CakeOrderLists.Of(CakeOrderTab.Late, open, now), o => o.DueAt < now.AddHours(-1)).CustomerName);
        Assert.Equal(2, CakeOrderLists.Of(CakeOrderTab.Coming, open, now).Count);
        Assert.Equal(2, CakeOrderLists.Of(CakeOrderTab.Today, open, now).Count);

        var order = open.First(o => o.CustomerName == "سامر");
        async Task<decimal> OwedAsync() => (await api.GetDebtorsAsync(includeSettled: true)).Where(d => d.PersonId == order.PersonId).Sum(d => d.Balance.Usd);
        Assert.Equal(-order.Deposit, await OwedAsync());
        var done = await api.DeliverCakeOrderAsync(order.Id, new DeliverCakeOrderRequest("Till"));
        Assert.Equal((CakeOrderState.Delivered, 0m), (done.State, await OwedAsync()));
        Assert.Equal(order.Price, (await api.GetSaleAsync(done.SaleId!.Value)).Total);

        order = open.First(o => o.CustomerName == "نور");
        var kept = await api.CancelCakeOrderAsync(order.Id, new CancelCakeOrderRequest("Never came", KeepDeposit: true));
        Assert.Equal((true, 0m, order.Deposit), (kept.DepositKept, await OwedAsync(), (await api.GetSaleAsync(kept.SaleId!.Value)).Total));
        Assert.Equal(PillTone(kept), CakeOrderLists.StateText(CakeOrderState.Cancelled).For(AppLanguage.English));
    }

    private static string PillTone(CakeOrderDto order) => CakeOrderLists.Row(order, AppLanguage.English, DateTime.UtcNow).State;

    /// <summary>The cashier records bills and vouchers in his own app, and sees no profit or payroll; the manager's pages stay the manager's.</summary>
    [Fact]
    public void The_cashier_reaches_the_orders_the_bills_and_the_vouchers()
    {
        var access = PermissionRules.Effective(StaffRole.Cashier, PermissionNames.CashierDefaults, []);
        var pages = CafeteriaApp.Definition.Pages.Where(p => CafeteriaPermissions.CanOpen(p.Id, access)).Select(p => p.Id).ToList();
        Assert.Equal(["cashier", "stock", "shift-close", "receipts", "cake-orders", "vouchers", "purchases", "cafeteria-items"], pages);
        Assert.Equal(pages.Count, pages.Distinct().Count());
        Assert.False(access.Allows(PermissionNames.CafeteriaPrice) || access.Allows(PermissionNames.CafeteriaOrdersCancel));
    }
}
