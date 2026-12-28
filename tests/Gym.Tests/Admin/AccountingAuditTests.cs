using Gym.Admin.Logic;
using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Tests.Admin;

/// <summary>The accounting audit: figures the screens and files work out themselves, with the numbers done by hand.</summary>
public sealed class AccountingAuditTests
{
    private static readonly DateOnly Today = new(2026, 12, 27);
    private static readonly DateTime At = new(2026, 12, 27, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Goods_given_back_in_parts_are_worth_what_was_billed_for_them()
    {
        // 10 × 4.255 = 42.55 on the bill; one at a time, the ten returns take off 42.55 and not 10 × 4.26.
        var returned = 0m;
        for (var i = 0; i < 10; i++)
        {
            returned += PurchaseMath.ReturnLine(10m, 42.55m, i, returned, 1m, 4.255m, Currency.Usd);
        }

        Assert.Equal(42.55m, returned);
        Assert.Equal(42.55m, PurchaseMath.ReturnLine(10m, 42.55m, 0m, 0m, 10m, 4.255m, Currency.Usd));
        Assert.Equal(51.06m, PurchaseMath.ReturnLine(10m, 42.55m, 0m, 0m, 12m, 4.255m, Currency.Usd)); // two too many: 42.55 + 8.51
        Assert.Equal(9m, PurchaseMath.ReturnLine(0m, 0m, 0m, 0m, 3m, 3m, Currency.Usd)); // not on the bill at that cost
    }

    [Fact]
    public void The_shares_of_a_value_add_up_to_it()
    {
        // $1.00 for three equal parts: 0.33 + 0.34 + 0.33.
        var parts = Enumerable.Range(0, 3).Select(i => PurchaseMath.ShareOf(1m, 3m, i, 1m, Currency.Usd)).ToList();
        Assert.Equal(new[] { 0.33m, 0.34m, 0.33m }, parts);
        Assert.Equal(0m, PurchaseMath.ShareOf(1m, 0m, 0m, 1m, Currency.Usd));

        // 1.25 + 1.25 dollars were paid with 29,443 pounds: two items of 14,721.5 each, together 29,443.
        Assert.Equal(new[] { 14_722m, 14_721m }, PurchaseMath.LineValues([1.25m, 1.25m], 29_443m, Currency.Syp));
        Assert.Equal(new[] { 0m }, PurchaseMath.LineValues([0m], 0m, Currency.Syp));
    }

    [Fact]
    public void Pounds_of_a_time_with_prices_in_pounds_all_have_the_rate_that_ended_it()
    {
        // Prices in pounds until the change to dollars at 15,000; the bill has an old rate stored with it.
        var money = new MoneyConverter(Currency.Usd, [(At, 15_000m, (Currency?)Currency.Usd)], 16_000m);
        Assert.Equal(100m, money.Amount(Currency.Syp, 1_500_000m, 11_500m, At.AddDays(-1)));
        Assert.Equal(100m, money.Amount(Currency.Syp, 1_500_000m, null, At.AddDays(-1)));
        Assert.Equal(100m, money.Amount(Currency.Syp, 1_200_000m, 12_000m, At.AddDays(1))); // after it: its own rate

        // Before a change to pounds the prices were in dollars: each row keeps its own rate.
        var toPounds = new MoneyConverter(Currency.Usd, [(At, 15_000m, (Currency?)Currency.Syp)], null);
        Assert.Equal(100m, toPounds.Amount(Currency.Syp, 1_200_000m, 12_000m, At.AddDays(-1)));
    }

    [Theory]
    [InlineData(5, "2026-09-05", 100)] // the bill of the 5th entered that day, or after the prices went to dollars on the 20th at 15,000
    [InlineData(21, "2026-09-05", 100)]
    [InlineData(20, "2026-09-20", 100)] // that day before the change
    [InlineData(21, "2026-09-21", 125)] // after it: its own rate
    [InlineData(21, "2026-08-31", 125)] // before the prices were in pounds: its own rate
    public void An_amount_is_worth_what_it_was_on_its_day_also_when_it_is_entered_later(int enteredOn, string day, int worth)
    {
        var (toPounds, toDollars) = (new DateTime(2026, 9, 1, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 9, 20, 9, 0, 0, DateTimeKind.Utc));
        var money = new MoneyConverter(Currency.Usd, [(toPounds, 11_500m, (Currency?)Currency.Syp), (toDollars, 15_000m, (Currency?)Currency.Usd)], null);
        var entered = new DateTime(2026, 9, enteredOn, 8, 0, 0, DateTimeKind.Utc);
        Assert.Equal(worth, money.Amount(Currency.Syp, 1_500_000m, 12_000m, DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture), entered));
    }

    /// <summary>A net of 100 dollars paid when the dollar was at 10,000 says 1,000,000 pounds, also printed again at 20,000. A draft: today's.</summary>
    [Fact]
    public void A_paid_payslip_keeps_the_rate_it_was_paid_at()
    {
        var line = new PayrollLineDto(1, "Rana", null, null, null, 100m, 200, 1.5m, 30, 30, 100m, 0m, 0, 0m, 0m, 0m, 0m, 0, 0m, 0, 0m, 12_000, 12_000, []);
        var paid = new PayslipDto(2026, 11, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), PayrollStatus.Paid, Currency.Usd, line, [], [], [], [], [], At, Today, 10_000m);
        Assert.Contains("1,000,000", PayslipLayout.Build(paid, AppLanguage.English, 20_000m).NetSyp, StringComparison.Ordinal);
        Assert.Contains("2,000,000", PayslipLayout.Build(paid with { Status = PayrollStatus.Draft, ExchangeRate = null }, AppLanguage.English, 20_000m).NetSyp, StringComparison.Ordinal);
    }

    /// <summary>1,000,000 pounds at 10,000 take 100 dollars off a debt; for another day the form does not know the rate and says nothing.</summary>
    [Fact]
    public void The_hint_of_a_voucher_is_only_for_today()
    {
        decimal? Hint(DateOnly? day, VoucherPurpose purpose = VoucherPurpose.DebtPayment, Currency debt = Currency.Usd) =>
            AccountingForms.Settles(purpose, 1_000_000m, Currency.Syp, debt, day, Today, 10_000m);
        Assert.Equal(100m, Hint(Today));
        Assert.Equal(100m, Hint(Today, VoucherPurpose.SupplierPayment));
        Assert.Null(Hint(Today.AddDays(-1)));
        Assert.Null(Hint(null));
        Assert.Null(Hint(Today, VoucherPurpose.ManagementWithdrawal));
        Assert.Null(Hint(Today, debt: Currency.Syp));
    }

    /// <summary>Taken 115,000 pounds for one sale; the one on account of 230,000 brought nothing, the ones in dollars or priced in pounds are not "for dollars".</summary>
    [Fact]
    public void Pounds_collected_do_not_count_sales_on_account()
    {
        static Gym.Cafeteria.Pages.SaleListItem Sale(Currency paidIn, decimal paid, Currency price = Currency.Usd, string? debtor = null) =>
            new(new SaleSummaryDto(1, 1, At, "Till", 1, "Rana", 10m, 1, paidIn, paid, price, DebtorName: debtor), AppLanguage.English);
        Assert.Equal(115_000m, Gym.Cafeteria.Pages.SaleListItem.PoundsCollected(
            [Sale(Currency.Syp, 115_000m), Sale(Currency.Syp, 230_000m, debtor: "Neighbour"), Sale(Currency.Usd, 10m), Sale(Currency.Syp, 50_000m, Currency.Syp)]));
    }

    [Fact]
    public void A_return_shows_its_total_after_its_share_of_the_bills_discount()
    {
        // 10 × 10.00 less a discount of 20.00: half of it back is 50.00 − 10.00.
        var bill = new PurchaseBillDto(
            new PurchaseSummaryDto(1, PurchaseKind.Bill, 1, 1, "Supplier", null, Today, Currency.Usd, 1, null, 1, 80m, 0m, 0m),
            [new PurchaseLineDto(1, "Milk", "حليب", ProductUnit.Litre, 10m, 10m, 100m)], 100m, 20m, null, "Rana", At, []);

        Assert.Equal(40m, GoodsForms.ReturnTotal([new GoodsLineInput(1, "5", "10")], bill, Currency.Usd));
        Assert.Equal(80m, GoodsForms.ReturnTotal([new GoodsLineInput(1, "10", "10")], bill, Currency.Usd));
        Assert.Equal(45m, GoodsForms.ReturnTotal([new GoodsLineInput(1, "5", "9")], bill, Currency.Usd)); // at another cost: the price agreed
        Assert.Equal(50m, GoodsForms.ReturnTotal([new GoodsLineInput(1, "5", "10")], null, Currency.Usd));
    }

    [Fact]
    public void The_weekly_report_shows_the_purchases_that_lower_its_profit()
    {
        var report = new WeeklyReportDto(
            Currency.Usd,
            DayOfWeek.Saturday,
            new WeekFiguresDto(new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 11), 300m, 50m, 120m, [new(5, "Rent", "إيجار", 1, 200m)], Purchases: 90m),
            new WeekFiguresDto(new DateOnly(2026, 11, 28), new DateOnly(2026, 12, 4), 250m, 50m, 100m, [], Purchases: 40m),
            []);
        var document = WeeklyTables.Build(report, AppLanguage.English);

        // 470 − 200 − 90 = 180
        Assert.Equal(["470.00", "200.00", "90.00", "180.00"], document.Totals.Take(4).Select(t => t.Raw));
        Assert.Equal(["470.00", "200.00", "90.00", "180.00"], document.Tables[0].Rows.Select(r => r[1].Raw));
        Assert.Equal(["400.00", "0.00", "40.00", "360.00"], document.Tables[0].Rows.Select(r => r[2].Raw));
        Assert.All(document.Tables[0].Rows, r => Assert.Equal(4, r.Count));
    }

    /// <summary>By hand: 470 − 200 − 3 = 267, the week before 400 + 1 = 401.</summary>
    [Fact]
    public void The_weekly_report_shows_the_cash_differences_that_change_its_profit()
    {
        var report = new WeeklyReportDto(
            Currency.Usd,
            DayOfWeek.Saturday,
            new WeekFiguresDto(new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 11), 300m, 50m, 120m, [new(5, "Rent", "إيجار", 1, 200m)], CashDifferences: -3m),
            new WeekFiguresDto(new DateOnly(2026, 11, 28), new DateOnly(2026, 12, 4), 250m, 50m, 100m, [], CashDifferences: 1m),
            []);
        var document = WeeklyTables.Build(report, AppLanguage.English);

        Assert.Equal(["470.00", "200.00", "-3.00", "267.00"], document.Totals.Take(4).Select(t => t.Raw));
        Assert.Equal(["470.00", "200.00", "-3.00", "267.00"], document.Tables[0].Rows.Select(r => r[1].Raw));
        Assert.Equal(["400.00", "0.00", "1.00", "401.00"], document.Tables[0].Rows.Select(r => r[2].Raw));
    }

    [Fact]
    public void Reports_and_the_chart_show_what_was_given_back()
    {
        var sales = new SalesReportDto(
            Today, Today, 3, 10m, [new DayAmount(Today, 3, 10m)], [new ProductSalesDto(1, "Water", "مياه", 7, 10m)], [],
            Refunds: 4m, RefundsByDay: [new DayAmount(Today, 1, 4m)]);
        Assert.Equal(["3", "10.00", "4.00", "6.00"], ReportTables.Sales(sales, AppLanguage.English).Totals.Take(4).Select(t => t.Raw));

        var subscriptions = new SubscriptionReportDto(
            Today, Today, 1, 50m, [new SubscriptionReportRow(SubscriptionKind.Membership, 0, 1, 50m, Days: 30)], [new DayAmount(Today, 1, 50m)], [], Refunds: 20m);
        Assert.Equal(["1", "50.00", "20.00", "30.00"], ReportTables.Subscriptions(subscriptions, AppLanguage.English).Totals.Take(4).Select(t => t.Raw));

        var days = DashboardSeries.DailyRevenue(Today, 2, subscriptions.ByDay, sales.ByDay, [new DayAmount(Today, 1, 4m), new DayAmount(Today.AddDays(-1), 1, 20m)]);
        Assert.Equal([-20m, 56m], days.Select(d => d.Total));
    }

    [Fact]
    public void A_box_that_is_short_is_not_hidden_by_one_that_has_more()
    {
        var short10 = new CashCollectionLineDto(3, "Bar box", "صندوق البار", new(100m), new(90m), new(90m), WasCounted: true);
        var over10 = new CashCollectionLineDto(4, "Cafeteria box", "صندوق الكافتيريا", new(50m), new(60m), new(60m), WasCounted: true);
        var collection = new CashCollectionDto(1, 1, Today, At, 1, "Main box", "الصندوق الرئيسي", 11, "Rana", null, "Rana", [short10, over10]);

        Assert.Equal("-$10.00 · +$10.00", CollectionForm.DifferenceText(collection, AppLanguage.English));
        var row = CollectionLists.Rows([collection], AppLanguage.English)[0];
        Assert.True(row.IsShort);
        Assert.True(row.HasDifference);
        Assert.False(row.IsMatched);
    }

    [Fact]
    public void What_was_used_up_is_the_sum_of_the_items()
    {
        // Milk: 5 missing at the count; cups: 3 found again. Used up is 5, not 5 − 3.
        var milk = new GoodsAmountsDto(10m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, -5m);
        var cups = new GoodsAmountsDto(10m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 3m);
        var both = new GoodsAmountsDto(20m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, -2m);
        var warehouse = new WarehouseDto(1, "main", "Main", "الرئيسي", true, 1, true);
        var report = new GoodsMovementReportDto(
            Today, Today, Currency.Usd, warehouse,
            [
                new(1, "Milk", "حليب", 1, ProductUnit.Litre, false, milk, 1m, milk, []),
                new(2, "Cups", "أكواب", 1, ProductUnit.Piece, false, cups, 1m, cups, []),
            ],
            both);

        Assert.Equal(5m, report.ConsumedValue);
        var document = AccountingTables.GoodsMovement(report, [warehouse], "", AppLanguage.English);
        Assert.Equal("5.00", document.Totals[0].Raw);
        Assert.Equal("5.00", document.Tables[1].Rows[^1][^1].Raw);
    }

    [Fact]
    public void The_file_of_what_we_owe_has_the_total_of_the_screen()
    {
        // 100 owed to one, 30 paid too much to the other: we owe 100 (the credit is his line).
        var suppliers = new[]
        {
            new SupplierDto(1, "One", null, null, true, CurrencyAmounts.Zero, new(100m)),
            new SupplierDto(2, "Two", null, null, true, CurrencyAmounts.Zero, new(-30m)),
        };
        var document = AccountingTables.Payables(suppliers, Today, AppLanguage.English);
        Assert.Contains(document.Totals, t => t.Raw == "100.00");
        Assert.DoesNotContain(document.Totals, t => t.Raw == "70.00");
        Assert.Equal(2, document.Tables[0].Rows.Count);
    }

    [Fact]
    public void Days_of_pay_are_taken_off_as_the_server_does_it()
    {
        // $480 for 208 hours, 8 hours a day = 18.4615: a day is 18.46, and the days are multiplied after that.
        Assert.Equal(18.46m, PenaltyLadder.DayPay(480m / 208m, 480, Currency.Usd));
        foreach (var (salary, days) in new[] { (480m, 2.5m), (500m, 3m), (333.33m, 0.5m), (610m, 7m) })
        {
            var day = PayrollRules.DayValue(salary / 208m, 480, Currency.Usd);
            Assert.Equal(PayrollRules.PenaltyValue(null, days, day, Currency.Usd), PenaltyLadder.DeductionValue(null, days, salary / 208m, 480, Currency.Usd));
        }
    }

    [Fact]
    public void Too_much_given_back_is_told_as_a_quantity()
    {
        var text = AccountingFormat.Warning(new AccountingWarningDto(AccountingWarningKind.ReturnAboveBought, "Milk", "حليب", 2.5m), AppLanguage.English);
        Assert.Contains("2.5", text, StringComparison.Ordinal);
        Assert.DoesNotContain("SYP", text, StringComparison.Ordinal);
        Assert.DoesNotContain("credit", text, StringComparison.Ordinal);
    }
}
