using Gym.Admin;
using Gym.Admin.Logic;
using Gym.Admin.Pages;
using Gym.Client.Sample;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Tests.Admin;

/// <summary>Purchase bills, returns and warehouse documents (A1): what is typed, sent and shown.</summary>
public sealed class AccountingGoodsScreensTests
{
    private static readonly DateOnly Today = new(2026, 11, 27);

    private static PurchaseInput Bill(params GoodsLineInput[] lines) => new(1, Currency.Syp, 1, lines, Today);

    [Theory]
    [InlineData("2.5", "2.5")]
    [InlineData("٢٫٥", "2.5")]
    [InlineData("1,200", "1200")]
    [InlineData("0.125", "0.125")]
    [InlineData("0", null)]
    [InlineData("-1", null)]
    [InlineData("1.2345", null)]
    [InlineData("kg", null)]
    [InlineData("", null)]
    public void Quantities_have_up_to_three_decimals(string typed, string? expected)
    {
        var (value, error) = GoodsForms.Quantity(typed);
        Assert.Equal(expected is null ? null : decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), value);
        Assert.Equal(expected is null, error is not null);
    }

    [Fact]
    public void The_owners_bill_of_three_million_with_two_million_paid()
    {
        var input = Bill(new(101, "100", "20000"), new(102, "10", "100000")) with { PayNow = true, CashBoxId = 1, Paid = "2000000", SupplierBillNo = " 77 " };
        Assert.Equal(3_000_000m, GoodsForms.Total(input.Lines, "", Currency.Syp));
        var request = GoodsForms.Bill(input).Request!;
        Assert.Equal(new PurchasePaymentRequest(1, Currency.Syp, 2_000_000m), request.Payment);
        Assert.Equal((1, 1, "77", 0m), (request.SupplierId, request.WarehouseId, request.SupplierBillNo, request.Discount));
        Assert.Equal([new PurchaseLineRequest(101, 100m, 20_000m), new PurchaseLineRequest(102, 10m, 100_000m)], request.Lines);
        Assert.Null(GoodsForms.Bill(input with { PayNow = false }).Request!.Payment); // pay later: the typed amount is not sent
    }

    [Fact]
    public void A_bill_says_what_is_missing_line_by_line()
    {
        var empty = GoodsForms.Bill(new PurchaseInput(null, Currency.Syp, null, [], null, PayNow: true));
        Assert.Null(empty.Request);
        Assert.Equal(AccountingErrors.SupplierRequired, empty.SupplierError);
        Assert.Equal(AccountingErrors.EmptyBill, empty.LinesError);
        Assert.Equal(AdminText.Required, empty.BoxError);
        Assert.NotNull(empty.PaidError);

        var lines = GoodsForms.Bill(Bill(new(101, "2", "5"), new(102, "", "5"), new(103, "1", "")));
        Assert.Null(lines.Request);
        Assert.Equal([true, false, false], lines.LineErrors.Select(e => e.IsValid));
        Assert.Equal(PurchasesText.DiscountTooBig, GoodsForms.Bill(Bill(new GoodsLineInput(101, "2", "5")) with { Discount = "11" }).DiscountError);
        Assert.Equal(7m, GoodsForms.Total([new(101, "2", "5"), new(102, "", "9")], "3", Currency.Syp));
        Assert.Equal(0.0125m, GoodsForms.UnitCost("0.0125", Currency.Usd).Value);
    }

    [Fact]
    public void A_return_of_a_bill_sends_only_the_items_with_a_quantity()
    {
        var input = Bill(new(101, "4", "15500"), new(102, "", "140000"), new(103, "0", "1")) with { BillId = 9 };
        Assert.Equal([new PurchaseLineRequest(101, 4m, 15_500m)], GoodsForms.Return(input).Request!.Lines);
        Assert.Equal(AccountingErrors.EmptyDocument, GoodsForms.Return(Bill(new GoodsLineInput(101, "", "5")) with { BillId = 9 }).LinesError);
        Assert.False(GoodsForms.Return(Bill(new GoodsLineInput(101, "", "5"))).LineErrors[0].IsValid); // without a bill every line counts
    }

    [Fact]
    public void Goods_move_between_two_warehouses_and_waste_needs_a_reason()
    {
        IReadOnlyList<GoodsLineInput> lines = [new(101, "2.5")];
        var transfer = GoodsForms.Transfer(1, 3, lines, Today, 4, null, "");
        Assert.Equal([new StockLineRequest(101, 2.5m)], transfer.Request!.Lines);
        Assert.Equal((1, 3, 4, null), (transfer.Request.FromWarehouseId, transfer.Request.ToWarehouseId, transfer.Request.GivenById, transfer.Request.ReceivedById));
        Assert.Equal(AccountingErrors.SameWarehouse, GoodsForms.Transfer(1, 1, lines, Today, null, null, null).ToError);

        Assert.Equal(AdminText.Required, GoodsForms.Issue(StockDocumentKind.Waste, 3, lines, Today, " ").ReasonError);
        Assert.Equal((StockDocumentKind.Waste, "تالف"), (GoodsForms.Issue(StockDocumentKind.Waste, 3, lines, Today, "تالف").Request!.Kind, "تالف"));
        Assert.Equal(AccountingErrors.EmptyDocument, GoodsForms.Issue(StockDocumentKind.Issue, 3, [], Today, "x").LinesError);
    }

    [Theory]
    [InlineData(AppLanguage.Arabic)]
    [InlineData(AppLanguage.English)]
    public async Task Bills_on_paper_and_in_the_list_add_up(AppLanguage language)
    {
        var api = new SampleGymApi(Today);
        var bills = await api.GetPurchasesAsync(Today.AddDays(-30), Today);
        foreach (var bill in bills)
        {
            var full = await api.GetPurchaseAsync(bill.Id);
            var paid = full.Payments.Where(p => p.Cancelled is null).Sum(p => p.SettledAmount ?? p.Amount);
            Assert.Equal(bill.Paid, paid);
            Assert.Equal(full.Subtotal - full.Discount, full.Total);
            var slip = SlipLayout.Purchase(full, language);
            Assert.Equal(full.Lines.Count, slip.Lines!.Rows.Count);
            Assert.Equal(bill.Kind == PurchaseKind.Return, slip.Total is null);
            if (slip.Total is { } left)
            {
                Assert.Equal(Money.Format(bill.Currency, full.Total - paid - bill.Returned, language), left.Value);
            }
        }

        var (total, rest) = PurchaseLists.Totals(bills);
        Assert.Equal(bills.Where(b => b.Currency == Currency.Syp).Sum(b => b.Kind == PurchaseKind.Return ? -b.Total : b.Total), total.Syp);
        Assert.Equal(bills.Where(b => b.Currency == Currency.Syp).Sum(b => Math.Max(0, b.Remaining)), rest.Syp);
        Assert.Contains(bills, b => PurchaseLists.State(b).Text == PurchasesText.PartPaid);
        Assert.Contains(bills, b => PurchaseLists.State(b).Text == PurchasesText.Returned);

        foreach (var document in await api.GetStockDocumentsAsync(Today.AddDays(-30), Today))
        {
            var slip = SlipLayout.StockDocument(document, language);
            Assert.Equal(document.Lines.Count, slip.Lines!.Rows.Count);
            Assert.Equal(document.Kind == StockDocumentKind.Transfer ? 2 : 0, slip.Signatures.Count);
            Assert.False(string.IsNullOrWhiteSpace(WarehouseLists.Items(document, language)));
        }
    }

    [Fact]
    public async Task The_stock_lists_every_warehouse_and_can_show_only_the_low_items()
    {
        var api = new SampleGymApi(Today);
        var report = await api.GetWarehouseStockAsync();
        var all = WarehouseLists.Lines(report, null, lowOnly: false, AppLanguage.English);
        Assert.Equal(report.Rows.Count, all.Count);
        Assert.All(all, l => Assert.Equal(report.Warehouses.Count, l.Quantities.Count));
        Assert.All(report.Rows, r => Assert.Equal(r.Total, report.Warehouses.Sum(w => r.QuantityIn(w.Id))));
        Assert.Equal(report.Rows.Count(r => r.IsLow), WarehouseLists.Lines(report, "", lowOnly: true, AppLanguage.English).Count);
        Assert.Equal("Milk", Assert.Single(WarehouseLists.Lines(report, " حليب ", lowOnly: false, AppLanguage.English), l => l.Name == "Milk").Name);
    }
}
