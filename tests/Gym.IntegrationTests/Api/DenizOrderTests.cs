using System.Net;
using Gym.Client;

namespace Gym.IntegrationTests.Api;

/// <summary>The invoice, the cake orders (docs/PLAN.md "Cake orders (Deniz)") and a whole day of all of it together, with figures worked out by hand.</summary>
public sealed partial class DenizSellingTests
{
    /// <summary>A cake for 8 people at 120,000, or as the customer wants it. Made to order: no stock.</summary>
    private static Task<ProductDto> CakeAsync(Shop shop) => shop.Admin.CreateProductAsync(new SaveProductRequest(
        "Cake", "كيك", shop.Barazek.CategoryId, 0m, TracksStock: false, Options:
        [new(null, "For 8 people", "8 أشخاص", ProductOptionKind.Size, 1m, 120_000m, null, 1), new(null, "As ordered", "حسب الطلب", ProductOptionKind.Custom, 1m, 0m, null, 2)]));

    private static SaveCakeOrderRequest Order(ProductDto cake, string customer, decimal price, decimal deposit, int way = 0, string? text = null) => new(
        customer, "0933111222", cake.Id, cake.Options![way].Id, text, 8, "Happy birthday", null, new DateTime(2027, 10, 5, 14, 0, 0, DateTimeKind.Utc), price, deposit, CashBoxId: Box);

    private static async Task<decimal> OwedByAsync(Shop shop, int person) =>
        (await shop.Admin.GetDebtorsAsync(includeSettled: true)).Where(d => d.PersonId == person).Sum(d => d.Balance.Syp);

    private static async Task<decimal> ProfitAsync(Shop shop) => (await shop.Admin.GetProfitReportAsync(Day, Day)).Profit;

    /// <summary>
    /// Two half kilos for a trader (70,000), 30,000 paid: before 0, after 40,000. Then a kilo (75,000), nothing paid: before 40,000,
    /// after 115,000. The first invoice still says 40,000. The payment is cancelled: it says 0 paid and 70,000.
    /// </summary>
    [Fact]
    public Task An_invoice_shows_the_account_before_and_after_the_sale() => InShopAsync(async shop =>
    {
        var trader = await shop.Admin.CreatePersonAsync(new SavePersonRequest("Corner shop", "0933111000", IsTrader: true));
        async Task<ReceiptDto> SellAsync(decimal? paid, params SaleLineRequest[] lines)
        {
            shop.Later();
            return await shop.Till.CreateSaleAsync(new CreateSaleRequest(
                "Till", lines, Payment: new PaymentRequest(Currency.Syp, CashBoxId: Box), OnAccount: new OnAccountRequest(PersonId: trader.Id), PaidNow: paid));
        }

        var first = await SellAsync(30_000m, shop.Halves(2));
        var second = await SellAsync(null, shop.Kilos(1));
        var invoice = await shop.Till.GetSaleInvoiceAsync(first.Id);
        Assert.Equal((trader.Phone, 30_000m, Syp(0), Syp(40_000m)), (invoice.Phone, invoice.Paid, invoice.Before, invoice.After));
        var next = await shop.Till.GetSaleInvoiceAsync(second.Id);
        Assert.Equal((0m, Syp(40_000m), Syp(115_000m)), (next.Paid, next.Before, next.After));

        shop.Later();
        var payment = Assert.Single(await shop.Admin.GetVouchersAsync(Day, Day));
        await shop.Admin.CancelVoucherAsync(payment.Id, new CancelRequest("Never paid"));
        invoice = await shop.Till.GetSaleInvoiceAsync(first.Id);
        Assert.Equal((0m, Syp(0), Syp(70_000m)), (invoice.Paid, invoice.Before, invoice.After));

        var cash = await shop.Till.GetSaleInvoiceAsync((await shop.SellAsync(shop.Bread(1m))).Id);
        Assert.Equal((9_000m, null, null), (cash.Paid, cash.Before, cash.After));
    });

    /// <summary>
    /// The box has 100,000. A cake of 120,000 with 40,000 in advance: 140,000 in the box, 40,000 in the customer's favour, no income;
    /// delivered, he pays 80,000: 220,000, account 0, income 120,000. One of 90,000 with 30,000 given back: 250,000, then 220,000
    /// and no income. One of 150,000 with 50,000 kept: 270,000, income 170,000, account 0. One of 100,000 without a deposit, he
    /// pays 60,000 at the delivery: 330,000, he owes 40,000, income 270,000.
    /// </summary>
    [Fact]
    public Task Cake_orders_are_delivered_given_back_or_kept() => InShopAsync(async shop =>
    {
        var cake = await CakeAsync(shop);
        shop.Later();
        var request = Order(cake, "Abu Karim", 120_000m, 40_000m) with { RequestId = Guid.NewGuid() };
        var first = await shop.Till.CreateCakeOrderAsync(request);
        Assert.Equal(first.Id, (await shop.Till.CreateCakeOrderAsync(request)).Id); // Save pressed twice
        Assert.Equal((1L, 80_000m, "8 أشخاص", CakeOrderState.Ordered), (first.Number, first.Rest, first.OptionName, first.State));
        Assert.Equal((Syp(140_000m), -40_000m, 0m), (await shop.HeldAsync(), await OwedByAsync(shop, first.PersonId), await ProfitAsync(shop)));

        shop.Later();
        Assert.Equal(CakeOrderState.Ready, (await shop.Till.SetCakeOrderReadyAsync(first.Id)).State);
        var delivered = await shop.Till.DeliverCakeOrderAsync(first.Id, new DeliverCakeOrderRequest("Till", CashBoxId: Box));
        Assert.Equal((CakeOrderState.Delivered, true), (delivered.State, delivered.SaleNumber > 0));
        Assert.Equal((Syp(220_000m), 0m, 120_000m), (await shop.HeldAsync(), await OwedByAsync(shop, first.PersonId), await ProfitAsync(shop)));
        var sale = await shop.Till.GetSaleAsync(delivered.SaleId!.Value);
        Assert.Equal((120_000m, 80_000m, "كيك · 8 أشخاص"), (sale.Total, sale.PaidNow, Assert.Single(sale.Lines).NameAr));
        var statement = await shop.Admin.GetDebtorStatementAsync(null, first.PersonId, Day, Day);
        Assert.Equal([-40_000m, 80_000m, 0m], statement.Entries.Select(e => e.Balance));
        Assert.Equal("order_closed", await CodeAsync(() => shop.Till.DeliverCakeOrderAsync(first.Id, new DeliverCakeOrderRequest("Till", CashBoxId: Box))));

        // Given back: from the box it was put in.
        shop.Later();
        var second = await shop.Till.CreateCakeOrderAsync(Order(cake, "Layla", 90_000m, 30_000m, way: 1, text: "Two layers"));
        Assert.Equal(("Two layers", Syp(250_000m)), (second.OptionName, await shop.HeldAsync()));
        shop.Later();
        var refused = await Assert.ThrowsAsync<GymApiException>(() => shop.Till.CancelCakeOrderAsync(second.Id, new CancelCakeOrderRequest("No party", KeepDeposit: false)));
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode); // the manager decides what happens with the money
        var back = await shop.Admin.CancelCakeOrderAsync(second.Id, new CancelCakeOrderRequest("No party", KeepDeposit: false));
        Assert.Equal((CakeOrderState.Cancelled, false, null), (back.State, back.DepositKept, back.SaleId));
        Assert.Equal((Syp(220_000m), 0m, 120_000m), (await shop.HeldAsync(), await OwedByAsync(shop, second.PersonId), await ProfitAsync(shop)));

        // Kept: income of today, and no goods.
        shop.Later();
        var third = await shop.Till.CreateCakeOrderAsync(Order(cake, "Nour", 150_000m, 50_000m, way: 1, text: "Three layers"));
        shop.Later();
        var kept = await shop.Admin.CancelCakeOrderAsync(third.Id, new CancelCakeOrderRequest("Never came", KeepDeposit: true));
        Assert.True(kept.DepositKept);
        Assert.Equal((Syp(270_000m), 0m, 170_000m), (await shop.HeldAsync(), await OwedByAsync(shop, third.PersonId), await ProfitAsync(shop)));

        shop.Later();
        var fourth = await shop.Till.CreateCakeOrderAsync(Order(cake, "Huda", 110_000m, 0m));
        fourth = await shop.Till.UpdateCakeOrderAsync(fourth.Id, Order(cake, "Huda", 100_000m, 0m));
        shop.Later();
        await shop.Till.DeliverCakeOrderAsync(fourth.Id, new DeliverCakeOrderRequest("Till", 60_000m, Box));
        Assert.Equal((Syp(330_000m), 40_000m, 270_000m), (await shop.HeldAsync(), await OwedByAsync(shop, fourth.PersonId), await ProfitAsync(shop)));

        Assert.Empty(await shop.Till.GetCakeOrdersAsync());
        Assert.Equal([fourth.Id, third.Id, second.Id, first.Id], (await shop.Till.GetCakeOrdersAsync(closed: true, Day, Day)).Select(o => o.Id));
        Assert.Equal(330_000m, (await shop.Till.GetShiftSummaryAsync(shop.Shift.Id)).ExpectedCash);
    });

    /// <summary>The voucher of the deposit was cancelled (20,000 left the box again): the order has no deposit any more, the rest is all of it.</summary>
    [Fact]
    public Task A_cancelled_deposit_voucher_is_no_deposit() => InShopAsync(async shop =>
    {
        var cake = await CakeAsync(shop);
        shop.Later();
        var order = await shop.Till.CreateCakeOrderAsync(Order(cake, "Samer", 120_000m, 20_000m));
        shop.Later();
        await shop.Admin.CancelVoucherAsync(Assert.Single(await shop.Admin.GetVouchersAsync(Day, Day)).Id, new CancelRequest("Typed twice"));
        order = Assert.Single(await shop.Till.GetCakeOrdersAsync());
        Assert.Equal((0m, 120_000m, Syp(100_000m)), (order.Deposit, order.Rest, await shop.HeldAsync()));

        shop.Later();
        var cancelled = await shop.Admin.CancelCakeOrderAsync(order.Id, new CancelCakeOrderRequest("Off", KeepDeposit: true));
        Assert.Equal((null, Syp(100_000m), 0m, 0m), (cancelled.SaleId, await shop.HeldAsync(), await OwedByAsync(shop, order.PersonId), await ProfitAsync(shop)));
    });

    /// <summary>
    /// One day. The box and the income, from 100,000 and 0: a half kilo, 0.735 kg of bread and a kilo (40,000 + 6,500 + 75,000 =
    /// 121,500): 221,500 and 121,500. The half kilo comes back: 181,500 and 81,500. A trader takes two half kilos (70,000) and pays
    /// 30,000: 211,500 and 151,500, he owes 40,000. A cake of 120,000 (40,000 before, 80,000 at the delivery): 331,500 and 271,500. A
    /// deposit of 30,000 given back: the same. One of 50,000 kept: 381,500 and 321,500. A kilo that is not in the stock any more
    /// (75,000, 1 kg above it): 456,500 and 396,500. A half kilo sold without the server (40,000, 0.5 kg above it): 496,500 and
    /// 436,500. The cashier pays 50,000 for the gas: 446,500 and 386,500. Barazek: 2 − 0.5 − 1 + 0.5 − 1 − 1 − 0.5 = −1.5.
    /// </summary>
    [Fact]
    public Task A_day_with_everything_adds_up() => InShopAsync(async shop =>
    {
        var cake = await CakeAsync(shop);
        var trader = await shop.Admin.CreatePersonAsync(new SavePersonRequest("Corner shop", IsTrader: true));
        var sale = await shop.SellAsync(shop.Halves(1), shop.Bread(0.735m), shop.Kilos(1));
        shop.Later();
        await shop.Admin.RefundSaleAsync(sale.Id, new RefundSaleRequest("Changed his mind", [new(shop.Barazek.Id, 1, LineId: sale.Lines.Single(l => l.OptionId == shop.Half).LineId)]));
        shop.Later();
        await shop.Till.CreateSaleAsync(new CreateSaleRequest(
            "Till", [shop.Halves(2)], Payment: new PaymentRequest(Currency.Syp, CashBoxId: Box), OnAccount: new OnAccountRequest(PersonId: trader.Id), PaidNow: 30_000m));
        Assert.Equal((Syp(211_500m), 151_500m), (await shop.HeldAsync(), await ProfitAsync(shop)));

        foreach (var (name, price, deposit) in new[] { ("Karim", 120_000m, 40_000m), ("Layla", 90_000m, 30_000m), ("Nour", 150_000m, 50_000m) })
        {
            shop.Later();
            await shop.Till.CreateCakeOrderAsync(Order(cake, name, price, deposit));
        }

        Assert.Equal((Syp(331_500m), 151_500m), (await shop.HeldAsync(), await ProfitAsync(shop))); // 120,000 of deposits, no income
        var orders = (await shop.Till.GetCakeOrdersAsync()).ToDictionary(o => o.CustomerName, o => o.Id);
        shop.Later();
        await shop.Till.DeliverCakeOrderAsync(orders["Karim"], new DeliverCakeOrderRequest("Till", CashBoxId: Box));
        await shop.Admin.CancelCakeOrderAsync(orders["Layla"], new CancelCakeOrderRequest("Off", KeepDeposit: false));
        await shop.Admin.CancelCakeOrderAsync(orders["Nour"], new CancelCakeOrderRequest("Never came", KeepDeposit: true));
        Assert.Equal((Syp(381_500m), 321_500m), (await shop.HeldAsync(), await ProfitAsync(shop)));

        Assert.Equal(1m, Assert.Single((await shop.SellAsync(shop.Kilos(1))).Lines).Unrecorded);
        shop.Later();
        var sold = shop.Gym.Time.GetUtcNow().UtcDateTime;
        shop.Later();
        var late = await PushAsync(shop, sold, new SaleCreateOp(
            new CreateSaleRequest("Till", [shop.Halves(1)], Payment: new PaymentRequest(Currency.Syp, CashBoxId: Box)), "L-3",
            [new SaleLinePrice(shop.Barazek.Id, 40_000m, Currency.Syp, 0, 0.5m, "علبة نص كيلو")]));
        Assert.Equal(0.5m, Assert.Single(late.Lines).Unrecorded);

        // The cashier's own payment voucher; the profit and the payroll stay closed for him.
        var category = (await shop.Till.GetExpenseCategoriesAsync())[0].Id;
        await shop.Till.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.Expense, Box, Currency.Syp, 50_000m, ExpenseCategoryId: category, Reason: "Gas"));
        Assert.Equal(HttpStatusCode.Forbidden, (await Assert.ThrowsAsync<GymApiException>(() => shop.Till.GetProfitReportAsync(Day, Day))).StatusCode);

        Assert.Equal((Syp(446_500m), 386_500m), (await shop.HeldAsync(), await ProfitAsync(shop)));
        Assert.Equal(386_500m, (await shop.Admin.GetSectionProfitAsync(Day, Day)).Profit);
        Assert.Equal(446_500m, (await shop.Till.GetShiftSummaryAsync(shop.Shift.Id)).ExpectedCash);
        Assert.Equal((-1.5m, 0.265m, 0m), (await shop.StockAsync(shop.Barazek), await shop.StockAsync(shop.Samoon), await shop.StockAsync(cake)));
        var owing = Assert.Single(await shop.Admin.GetDebtorsAsync());
        Assert.Equal((trader.Id, 40_000m), (owing.PersonId, owing.Balance.Syp));

        // 121,500 + 70,000 + 120,000 + 50,000 + 75,000 + 40,000, and 40,000 given back.
        var report = await shop.Admin.GetSalesReportAsync(Day, Day);
        Assert.Equal((476_500m, 40_000m), (report.Total, report.Refunds));
    });

    /// <summary>
    /// The owner, 2026-12-29: a cashier pays out of his own box only and sees only his own vouchers. 100,000 in the box: gas 10,000
    /// and flour paid at once 20,000 leave 70,000. The main box and the bank refuse him, also inside a bill (which is then not
    /// saved). The manager's advance and withdrawal are not in his list, and cannot be opened by their number.
    /// </summary>
    [Fact]
    public Task A_cashier_pays_from_his_own_box_and_sees_his_own_vouchers() => InShopAsync(async shop =>
    {
        var category = (await shop.Till.GetExpenseCategoriesAsync())[0].Id;
        var supplier = await shop.Admin.CreateSupplierAsync(new SaveSupplierRequest("Mill"));
        var advance = (await shop.Admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.StaffAdvance, AccountingIds.MainBox, Currency.Syp, 5_000m, StaffId: shop.TillStaff))).Item;
        await shop.Admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.ManagementWithdrawal, Box, Currency.Syp, 1_000m, Reason: "Owner"));
        await shop.Admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.OtherReceipt, Box, Currency.Syp, 1_000m, Reason: "Owner"));
        CreateVoucherRequest Gas(int box) => new(VoucherPurpose.Expense, box, Currency.Syp, 10_000m, ExpenseCategoryId: category, Reason: "Gas");
        CreatePurchaseBillRequest Flour(int box) => new(
            supplier.Id, Currency.Syp, AccountingIds.CafeteriaWarehouse, [new(shop.Barazek.Id, 1m, 20_000m)], Payment: new(box, Currency.Syp, 20_000m));

        foreach (var box in new[] { AccountingIds.MainBox, AccountingIds.BankBox })
        {
            Assert.Equal("not_own_box", await CodeAsync(() => shop.Till.CreateVoucherAsync(Gas(box))));
            Assert.Equal("not_own_box", await CodeAsync(() => shop.Till.CreatePurchaseBillAsync(Flour(box))));
        }

        Assert.Empty(await shop.Admin.GetPurchasesAsync(Day, Day));
        Assert.Equal([Box], (await shop.Till.GetCashBoxesAsync()).Where(b => !b.BalanceHidden).Select(b => b.Id)); // the boxes his payment form offers

        shop.Later();
        var gas = (await shop.Till.CreateVoucherAsync(Gas(Box))).Item;
        var bill = (await shop.Till.CreatePurchaseBillAsync(Flour(Box))).Item;
        Assert.Equal(Syp(70_000m), await shop.HeldAsync());

        var paid = Assert.Single(bill.Payments);
        Assert.Equal([gas.Id, paid.Id], (await shop.Till.GetVouchersAsync(Day, Day)).Select(v => v.Id).Order());
        Assert.Equal(5, (await shop.Admin.GetVouchersAsync(Day, Day)).Count);
        Assert.Equal(gas.Id, (await shop.Till.GetVoucherAsync(gas.Id)).Id);
        Assert.Equal("voucher_not_found", await CodeAsync(() => shop.Till.GetVoucherAsync(advance.Id)));

        // The manager pays from any box, and a payment of his on a bill the cashier can open stays readable there.
        await shop.Admin.CreateVoucherAsync(Gas(AccountingIds.MainBox));
        var more = (await shop.Admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.SupplierPayment, AccountingIds.MainBox, Currency.Syp, 1_000m, BillId: bill.Id))).Item;
        Assert.Equal(more.Id, (await shop.Till.GetVoucherAsync(more.Id)).Id);
        Assert.Equal(2, (await shop.Till.GetVouchersAsync(Day, Day)).Count);
    });
}
