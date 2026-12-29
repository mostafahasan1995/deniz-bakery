using System.Net;
using System.Text.Json;
using Gym.Client;

namespace Gym.IntegrationTests.Api;

/// <summary>
/// The ways of selling of the bakery (docs/PLAN.md "Selling (Deniz)"), each with figures worked out by hand first: boxes, weights, the
/// same item in two ways, refunds of one line, a trader on account, stock below zero, and what a till without the server
/// sends later. Prices in Syrian pounds rounded to 500, like the shop. A shop of its own per test.
/// </summary>
public sealed partial class DenizSellingTests
{
    private const int Box = AccountingIds.CafeteriaBox;
    private static readonly DateOnly Day = new(2027, 10, 4);

    private static CurrencyAmounts Syp(decimal amount) => new(0, amount);

    private static async Task<string?> CodeAsync(Func<Task> call) => (await Assert.ThrowsAsync<GymApiException>(call)).Code;

    /// <summary>
    /// Barazek in kilograms: half a kilo 40,000 (a trader 35,000), a kilo 75,000. Samoon by weight: 9,000 a kilo (a trader 8,000).
    /// 2 kg and 1 kg in stock, 100,000 in the box.
    /// </summary>
    private sealed record Shop(ApiFactory Gym, GymApiClient Admin, GymApiClient Till, int TillStaff, ProductDto Barazek, ProductDto Samoon, ShiftDto Shift)
    {
        public int Half => Barazek.Options![0].Id;

        public int Kilo => Barazek.Options![1].Id;

        public int Weight => Samoon.Options![0].Id;

        public SaleLineRequest Halves(int count) => new(Barazek.Id, count, Half);

        public SaleLineRequest Kilos(int count) => new(Barazek.Id, count, Kilo);

        public SaleLineRequest Bread(decimal weight) => new(Samoon.Id, 1, Weight, weight);

        public void Later() => Gym.Time.Advance(TimeSpan.FromMinutes(5));

        public async Task<ReceiptDto> SellAsync(params SaleLineRequest[] lines)
        {
            Later();
            return await Till.CreateSaleAsync(new CreateSaleRequest("Till", lines, Payment: new PaymentRequest(Currency.Syp, CashBoxId: Box)));
        }

        public async Task<decimal> StockAsync(ProductDto item) => (await Admin.GetProductAsync(item.Id)).Stock;

        public async Task<CurrencyAmounts> HeldAsync() => (await Admin.GetCashBoxesAsync()).Single(b => b.Id == Box).Balance;
    }

    private static async Task InShopAsync(Func<Shop, Task> test)
    {
        var gym = new ApiFactory();
        try
        {
            await gym.InitializeAsync();
            gym.Time.SetToday(Day);
            var admin = await gym.AdminAsync();
            await admin.ChangeInputCurrencyAsync(new ChangeCurrencyRequest(Currency.Syp, 10_000m));
            await admin.UpdateSettingsAsync(await admin.GetSettingsAsync() with { SypRoundingStep = 500 });
            var category = (await admin.GetCategoriesAsync())[0].Id;
            var barazek = await admin.CreateProductAsync(new SaveProductRequest("Barazek", "برازق", category, 0m, Unit: ProductUnit.Kilogram, Options:
            [
                new(null, "Half-kilo box", "علبة نص كيلو", ProductOptionKind.Pack, 0.5m, 40_000m, 35_000m, 1),
                new(null, "Kilo box", "علبة كيلو", ProductOptionKind.Pack, 1m, 75_000m, null, 2),
            ]));
            var samoon = await admin.CreateProductAsync(new SaveProductRequest("Samoon", "صمون", category, 0m, Unit: ProductUnit.Kilogram, Options:
                [new(null, "By weight", "بالوزن", ProductOptionKind.Weight, 1m, 9_000m, 8_000m, 1)]));
            await admin.StockInAsync(new StockInRequest(barazek.Id, 2m));
            await admin.StockInAsync(new StockInRequest(samoon.Id, 1m));
            await admin.SetOpeningBalanceAsync(Box, new SetOpeningBalanceRequest(Syp(100_000m)));
            gym.Time.Advance(TimeSpan.FromMinutes(5));
            var (till, staff) = await gym.StaffAsync(StaffRole.Cashier);
            var shift = await till.OpenShiftAsync(new OpenShiftRequest("Till", Opening: Syp(100_000m), CashBoxId: Box));
            await test(new Shop(gym, admin, till, staff.Id, barazek, samoon, shift));
        }
        finally
        {
            await ((IAsyncLifetime)gym).DisposeAsync();
        }
    }

    /// <summary>
    /// 2 half kilos (80,000), 1 kilo (75,000) and 0.735 kg of bread (6,615 → 6,500): 161,500, all 2 kg of barazek gone. Then 1.25 kg
    /// of bread (11,250 → 11,500) with 0.265 in stock: −0.985. One half kilo comes back: 40,000 and 0.5 kg. The box:
    /// 100,000 + 161,500 + 11,500 − 40,000 = 233,000. The rest of the first sale comes back damaged: 121,500, no goods.
    /// </summary>
    [Fact]
    public Task Boxes_weights_two_ways_in_one_sale_and_refunds_of_one_line() => InShopAsync(async shop =>
    {
        Assert.Equal((75_000m, 9_000m), (shop.Barazek.Price, shop.Samoon.Price)); // the price of one unit

        var sale = await shop.SellAsync(shop.Halves(1), shop.Bread(0.735m), shop.Kilos(1), shop.Halves(1));
        Assert.Equal((161_500m, 161_500m), (sale.Total, sale.PaidAmount));
        Assert.Equal(
            [("برازق · علبة نص كيلو", "Barazek · Half-kilo box", 2, 40_000m, 0.5m), ("برازق · علبة كيلو", "Barazek · Kilo box", 1, 75_000m, 1m), ("صمون · 0.735 كغ", "Samoon · 0.735 kg", 1, 6_500m, 0.735m)],
            sale.Lines.Select(l => (l.NameAr, l.NameEn, l.Quantity, l.UnitPrice, l.PackQuantity)));
        Assert.Equal((0m, 0.265m), (await shop.StockAsync(shop.Barazek), await shop.StockAsync(shop.Samoon)));

        await shop.SellAsync(shop.Bread(1.25m));
        Assert.Equal(-0.985m, await shop.StockAsync(shop.Samoon));

        shop.Later();
        var half = sale.Lines[0];
        var refund = (await shop.Admin.RefundSaleAsync(sale.Id, new RefundSaleRequest("Changed his mind", [new(half.ProductId, 1, LineId: half.LineId)]))).Item;
        Assert.Equal((40_000m, "برازق · علبة نص كيلو", (long?)half.LineId), (refund.Amount, Assert.Single(refund.Lines!).NameAr, refund.Lines![0].LineId));
        Assert.Equal(0.5m, await shop.StockAsync(shop.Barazek));
        Assert.Equal(Syp(233_000m), await shop.HeldAsync());

        // One half kilo is left of that line, whatever else of the item was sold.
        Assert.Equal("invalid_refund", await CodeAsync(() => shop.Admin.RefundSaleAsync(sale.Id, new RefundSaleRequest("No", [new(half.ProductId, 2, LineId: half.LineId)]))));

        var report = await shop.Admin.GetSalesReportAsync(Day, Day);
        Assert.Equal((173_000m, 40_000m), (report.Total, report.Refunds));
        Assert.Equal(
            [(shop.Barazek.Id, 2m, 155_000m, ProductUnit.Kilogram), (shop.Samoon.Id, 1.985m, 18_000m, ProductUnit.Kilogram)],
            report.ByProduct.Select(p => (p.ProductId, p.Quantity, p.Total, p.Unit)));

        shop.Later();
        var rest = (await shop.Admin.RefundSaleAsync(sale.Id, new RefundSaleRequest("Burnt", Waste: true))).Item;
        Assert.Equal((121_500m, 3), (rest.Amount, rest.Lines!.Count));
        Assert.Equal((0.5m, -0.985m), (await shop.StockAsync(shop.Barazek), await shop.StockAsync(shop.Samoon)));
        Assert.Equal(Syp(111_500m), await shop.HeldAsync());
        Assert.Equal((11_500m, 111_500m), ((await shop.Admin.GetProfitReportAsync(Day, Day)).Profit, (await shop.Till.GetShiftSummaryAsync(shop.Shift.Id)).ExpectedCash));
    });

    /// <summary>A refund from an app that names only the item is of its first lines: 2 half kilos and then the kilo.</summary>
    [Fact]
    public Task A_refund_by_item_goes_through_its_lines_in_order() => InShopAsync(async shop =>
    {
        var sale = await shop.SellAsync(shop.Halves(2), shop.Kilos(1));
        var refund = (await shop.Admin.RefundSaleAsync(sale.Id, new RefundSaleRequest("Old app", [new(shop.Barazek.Id, 3)]))).Item;
        Assert.Equal([(2, 80_000m), (1, 75_000m)], refund.Lines!.Select(l => (l.Quantity, l.Amount)));
        Assert.Equal((2m, Syp(100_000m)), (await shop.StockAsync(shop.Barazek), await shop.HeldAsync()));
    });

    /// <summary>
    /// A trader takes 4 half kilos at 35,000 (140,000), a kilo without a wholesale price (75,000) and 2.5 kg of bread at 8,000
    /// (20,000): 235,000, and pays 100,000 at once: he owes 135,000. The manager sells him a kilo for 70,000: 205,000. One half
    /// kilo comes back: 170,000. He pays 200,000 with a voucher: 30,000 in his favour, and gets them back: 0. The box:
    /// 100,000 + 100,000 + 200,000 − 30,000 = 370,000. Income 235,000 + 70,000 − 35,000 = 270,000, and no payment is in it.
    /// </summary>
    [Fact]
    public Task A_trader_buys_at_wholesale_prices_on_account_and_pays_a_part_at_once() => InShopAsync(async shop =>
    {
        var trader = await shop.Admin.CreatePersonAsync(new SavePersonRequest("Corner shop", IsTrader: true));
        Assert.True((await shop.Admin.UpdatePersonAsync(trader.Id, new SavePersonRequest("Corner shop", Note: "Pays weekly"))).IsTrader); // an older app keeps it
        var cash = new PaymentRequest(Currency.Syp, CashBoxId: Box);
        var account = new OnAccountRequest(PersonId: trader.Id);
        async Task<decimal> OwedAsync() => (await shop.Admin.GetDebtorsAsync(includeSettled: true)).Single(d => d.PersonId == trader.Id).Balance.Syp;

        shop.Later();
        var sale = await shop.Till.CreateSaleAsync(new CreateSaleRequest(
            "Till", [shop.Halves(4), shop.Kilos(1), shop.Bread(2.5m)], Payment: cash, OnAccount: account, PaidNow: 100_000m));
        Assert.Equal((235_000m, 100_000m, null), (sale.Total, sale.PaidNow, sale.CashBoxId));
        Assert.Equal([35_000m, 75_000m, 20_000m], sale.Lines.Select(l => l.UnitPrice));
        Assert.Equal((135_000m, Syp(200_000m)), (await OwedAsync(), await shop.HeldAsync()));

        shop.Later();
        var typed = new CreateSaleRequest("Till", [shop.Kilos(1) with { UnitPrice = 70_000m }], Payment: cash, OnAccount: account);
        Assert.Equal("not_allowed", await CodeAsync(() => shop.Till.CreateSaleAsync(typed)));
        Assert.Equal(70_000m, (await shop.Admin.CreateSaleAsync(typed)).Total);
        Assert.Equal(205_000m, await OwedAsync());

        shop.Later();
        await shop.Admin.RefundSaleAsync(sale.Id, new RefundSaleRequest("Broken", [new(shop.Barazek.Id, 1, LineId: sale.Lines[0].LineId)]));
        Assert.Equal(170_000m, await OwedAsync());

        shop.Later();
        await shop.Admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.DebtPayment, Box, Currency.Syp, 200_000m, PersonId: trader.Id));
        Assert.Equal(-30_000m, await OwedAsync());
        var back = (await shop.Admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.CreditPayback, Box, Currency.Syp, 30_000m, PersonId: trader.Id))).Item;
        Assert.Equal((VoucherKind.Payment, 0m, Syp(370_000m)), (back.Kind, await OwedAsync(), await shop.HeldAsync()));

        var statement = await shop.Admin.GetDebtorStatementAsync(null, trader.Id, Day, Day);
        Assert.Equal([235_000m, 135_000m, 205_000m, 170_000m, -30_000m, 0m], statement.Entries.Select(e => e.Balance));
        Assert.Equal("برازق · علبة نص كيلو ×4، برازق · علبة كيلو ×1، صمون · 2.5 كغ ×1", statement.Entries[0].ItemsAr);
        var profit = await shop.Admin.GetProfitReportAsync(Day, Day);
        Assert.Equal((270_000m, 0m, 0m), (profit.Profit, profit.Expenses, profit.Withdrawals));
        Assert.Equal(370_000m, (await shop.Till.GetShiftSummaryAsync(shop.Shift.Id)).ExpectedCash);
    });

    /// <summary>
    /// Two hours without the server: a half kilo at 40,000 and 0.75 kg of bread at 9,000 (6,750 → 7,000), on account of a new
    /// person who pays 10,000. Meanwhile the manager doubled every price and made the box 0.6 kg: the sale stays 47,000, 0.5 kg
    /// and 0.75 kg.
    /// </summary>
    [Fact]
    public Task A_sale_made_without_the_server_keeps_its_prices_weights_and_boxes() => InShopAsync(async shop =>
    {
        shop.Later();
        var sold = shop.Gym.Time.GetUtcNow().UtcDateTime;
        shop.Gym.Time.Advance(TimeSpan.FromHours(2));
        var options = shop.Barazek.Options!.Select(o => new SaveProductOptionRequest(o.Id, "New " + o.NameEn, "جديد " + o.NameAr, o.Kind, o.Id == shop.Half ? 0.6m : o.Quantity, o.Price * 2, SortOrder: o.SortOrder)).ToList();
        await shop.Admin.UpdateProductAsync(shop.Barazek.Id, new SaveProductRequest("Barazek", "برازق", shop.Barazek.CategoryId, 0m, Unit: ProductUnit.Kilogram, Options: options));

        var payload = new SaleCreateOp(
            new CreateSaleRequest(
                "Till", [shop.Halves(1), shop.Bread(0.75m)], Payment: new PaymentRequest(Currency.Syp, CashBoxId: Box), OnAccount: new OnAccountRequest(PersonName: "Neighbour"), PaidNow: 10_000m),
            "L-1",
            [
                new SaleLinePrice(shop.Barazek.Id, 40_000m, Currency.Syp, 0, 0.5m, "علبة نص كيلو"),
                new SaleLinePrice(shop.Samoon.Id, 7_000m, Currency.Syp, 1, 0.75m, "0.75 كغ"),
            ]);
        var operation = new SyncOperationDto(Guid.NewGuid(), SyncOpKinds.SaleCreate, sold, shop.TillStaff, true, JsonSerializer.SerializeToElement(payload, GymJson.Options));
        var push = new SyncPushRequest("till-9", "Till", SyncScopeNames.Cafeteria, [operation]);
        var result = Assert.Single((await shop.Till.PushSyncAsync(push)).Results);
        Assert.True(result.Status == SyncOpStatus.Applied, $"{result.Code}: {result.Message}");
        Assert.True(Assert.Single((await shop.Till.PushSyncAsync(push)).Results).Duplicate);

        var sale = await shop.Admin.GetSaleAsync(result.Outcome!.SaleId!.Value);
        Assert.Equal((47_000m, 10_000m), (sale.Total, sale.PaidNow));
        Assert.Equal([("برازق · علبة نص كيلو", 0.5m), ("صمون · 0.75 كغ", 0.75m)], sale.Lines.Select(l => (l.NameAr, l.PackQuantity)));
        Assert.Equal((1.5m, 0.25m), (await shop.StockAsync(shop.Barazek), await shop.StockAsync(shop.Samoon)));
        Assert.Equal(37_000m, Assert.Single(await shop.Admin.GetDebtorsAsync()).Balance.Syp);

        // The cash was in the drawer when he paid, before the shift was looked at: once in the box.
        Assert.Equal(Syp(110_000m), await shop.HeldAsync());
        Assert.Equal(47_000m, (await shop.Admin.GetProfitReportAsync(Day, Day)).Profit);
    });

    /// <summary>
    /// 8 croissants in stock: 10 sold are 2 above it (stock −2), 1 more is 1 (−3). All 10 come back: 7 in stock, and the mark
    /// stays as it was. Barazek, 2 kg: 3 half kilos (1.5) are covered, the kilo in the same sale lacks 0.5. 5 croissants are
    /// taken out (2 left) before a sale of 4 made without the server arrives: 2.
    /// </summary>
    [Fact]
    public Task Goods_sold_above_the_stock_are_marked_on_the_line_and_listed() => InShopAsync(async shop =>
    {
        var croissant = await shop.Admin.CreateProductAsync(new SaveProductRequest("Croissant", "كروسان", shop.Barazek.CategoryId, 10_000m));
        await shop.Admin.StockInAsync(new StockInRequest(croissant.Id, 8m));

        var ten = await shop.SellAsync(new SaleLineRequest(croissant.Id, 10));
        Assert.Equal((100_000m, 2m), (ten.PaidAmount, Assert.Single(ten.Lines).Unrecorded));
        Assert.Equal((-2m, 2m), (await shop.StockAsync(croissant), (await shop.Admin.GetProductAsync(croissant.Id)).NotEntered));
        var one = await shop.SellAsync(new SaleLineRequest(croissant.Id, 1));
        Assert.Equal((1m, -3m), (Assert.Single(one.Lines).Unrecorded, await shop.StockAsync(croissant)));

        shop.Later();
        await shop.Admin.RefundSaleAsync(ten.Id, new RefundSaleRequest("Changed his mind"));
        Assert.Equal((7m, 2m), (await shop.StockAsync(croissant), Assert.Single((await shop.Admin.GetSaleAsync(ten.Id)).Lines).Unrecorded));
        Assert.Equal(0m, (await shop.Admin.GetProductAsync(croissant.Id)).NotEntered);

        var two = await shop.SellAsync(shop.Halves(3), shop.Kilos(1));
        Assert.Equal([(shop.Half, 0m), (shop.Kilo, 0.5m)], two.Lines.Select(l => (l.OptionId!.Value, l.Unrecorded)));

        // What counts is the stock when the sale arrives.
        shop.Later();
        var sold = shop.Gym.Time.GetUtcNow().UtcDateTime;
        shop.Later();
        await shop.Admin.AdjustStockAsync(new StockAdjustmentRequest(croissant.Id, Delta: -5m));
        var late = await PushAsync(shop, sold, new SaleCreateOp(
            new CreateSaleRequest("Till", [new(croissant.Id, 4)], Payment: new PaymentRequest(Currency.Syp, CashBoxId: Box)), "L-2", [new SaleLinePrice(croissant.Id, 10_000m, Currency.Syp, 0, 1m)]));
        Assert.Equal((2m, -2m), (Assert.Single(late.Lines).Unrecorded, await shop.StockAsync(croissant)));

        var list = await shop.Admin.GetUnrecordedSalesAsync(Day, Day);
        Assert.Equal(
            [(two.Id, 0.5m, ProductUnit.Kilogram), (late.Id, 2m, ProductUnit.Piece), (one.Id, 1m, ProductUnit.Piece), (ten.Id, 2m, ProductUnit.Piece)],
            list.OrderBy(l => l.SaleId == two.Id ? 0 : 1).ThenByDescending(l => l.SaleId).Select(l => (l.SaleId, l.Quantity, l.Unit)));
        Assert.All(list, l => Assert.Equal(shop.TillStaff, l.CashierId));
        Assert.Equal((4, 0), ((await shop.Admin.GetUnrecordedSalesAsync(Day, Day, shop.TillStaff)).Count, (await shop.Admin.GetUnrecordedSalesAsync(Day, Day, shop.TillStaff + 1000)).Count));
        Assert.All(await shop.Admin.GetSalesAsync(Day, Day), s => Assert.True(s.HasUnrecorded));
        Assert.Equal(HttpStatusCode.Forbidden, (await Assert.ThrowsAsync<GymApiException>(() => shop.Till.GetUnrecordedSalesAsync(Day, Day))).StatusCode);
    });

    /// <summary>Nothing was ever entered: 3 sold say nothing about the cashier. Then 5 come in (2 left): 3 more are 1 above it.</summary>
    [Fact]
    public Task An_item_that_never_had_a_quantity_is_not_marked() => InShopAsync(async shop =>
    {
        var croissant = await shop.Admin.CreateProductAsync(new SaveProductRequest("Croissant", "كروسان", shop.Barazek.CategoryId, 10_000m));
        Assert.False(croissant.HasQuantity);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(0m, Assert.Single((await shop.SellAsync(new SaleLineRequest(croissant.Id, 1))).Lines).Unrecorded);
        }

        var item = await shop.Admin.GetProductAsync(croissant.Id);
        Assert.Equal((-3m, false, 0m), (item.Stock, item.HasQuantity, item.NotEntered));
        Assert.Empty(await shop.Admin.GetUnrecordedSalesAsync(Day, Day));

        await shop.Admin.StockInAsync(new StockInRequest(croissant.Id, 5m));
        Assert.Equal(1m, Assert.Single((await shop.SellAsync(new SaleLineRequest(croissant.Id, 3))).Lines).Unrecorded);
        Assert.Equal((-1m, 1m), (await shop.StockAsync(croissant), (await shop.Admin.GetProductAsync(croissant.Id)).NotEntered));
    });

    private static async Task<ReceiptDto> PushAsync(Shop shop, DateTime at, SaleCreateOp sale)
    {
        var operation = new SyncOperationDto(Guid.NewGuid(), SyncOpKinds.SaleCreate, at, shop.TillStaff, true, JsonSerializer.SerializeToElement(sale, GymJson.Options));
        var result = Assert.Single((await shop.Till.PushSyncAsync(new SyncPushRequest("till-9", "Till", SyncScopeNames.Cafeteria, [operation]))).Results);
        Assert.True(result.Status == SyncOpStatus.Applied, $"{result.Code}: {result.Message}");
        return await shop.Admin.GetSaleAsync(result.Outcome!.SaleId!.Value);
    }

    /// <summary>Ways that are left out of a save are switched off, never deleted; an app that does not know them changes none.</summary>
    [Fact]
    public Task Ways_of_selling_are_switched_off_and_follow_the_currency() => InShopAsync(async shop =>
    {
        var item = shop.Barazek;
        var old = await shop.Admin.UpdateProductAsync(item.Id, new SaveProductRequest("Barazek", "برازق", item.CategoryId, 75_000m));
        Assert.Equal(item.Options, old.Options);
        var one = await shop.Admin.UpdateProductAsync(item.Id, new SaveProductRequest("Barazek", "برازق", item.CategoryId, 0m, Icon: "barazek", WholesalePrice: 60_000m, Options:
            [new(shop.Half, "Half-kilo box", "علبة نص كيلو", ProductOptionKind.Pack, 0.5m, 42_000m, 36_000m, 1)]));
        Assert.Equal((84_000m, "barazek", 60_000m), (one.Price, one.Icon, one.WholesalePrice)); // 42,000 for half a kilo
        Assert.Equal([(shop.Half, true), (shop.Kilo, false)], one.Options!.Select(o => (o.Id, o.IsActive)));
        Assert.Equal(shop.Half, Assert.Single(one.ActiveOptions).Id);

        await shop.Admin.ChangeInputCurrencyAsync(new ChangeCurrencyRequest(Currency.Usd, 10_000m));
        var dollars = await shop.Admin.GetProductAsync(item.Id);
        Assert.Equal((8.40m, 6m, 4.20m, 3.60m, 7.50m), (dollars.Price, dollars.WholesalePrice, dollars.Options![0].Price, dollars.Options[0].WholesalePrice, dollars.Options[1].Price));
        Assert.Equal("option_not_found", await CodeAsync(() => shop.Till.CreateSaleAsync(new CreateSaleRequest("Till", [new(shop.Samoon.Id, 1, shop.Half)]))));
        Assert.Equal("weight_required", await CodeAsync(() => shop.Till.CreateSaleAsync(new CreateSaleRequest("Till", [new(shop.Samoon.Id, 1, shop.Weight)]))));
    });
}
