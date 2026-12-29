using Gym.Admin.Logic;
using Gym.Admin.Pages;
using Gym.Client.Sample;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Tests.Admin;

/// <summary>What accounting (A1) added to the pages that were there: refunds, expenses, payroll debts, item costs, the profit.</summary>
public sealed class AccountingExistingPagesTests
{
    private static readonly DateOnly Today = new(2026, 11, 27);

    private static ReceiptDto Sale(decimal paid = 9m, Currency currency = Currency.Usd, string? debtor = null) => new(
        7, 70, DateTime.UtcNow, "Till", 1, "Hiba", 3,
        [new ReceiptLineDto(1, "Water", "ماء", 3, 1m, 3m), new ReceiptLineDto(2, "Coffee", "قهوة", 2, 3m, 6m)],
        9m, null, null, currency, paid, DebtorName: debtor);

    private static RefundDto Refund(ReceiptDto sale, decimal amount, params (int Product, int Quantity)[] lines) => new(
        1, 1, RefundKind.Sale, Today, DateTime.UtcNow, sale.Currency, amount, null, "x", "admin", SaleId: sale.Id,
        Lines: lines.Select(l => new RefundLineDto(l.Product, "", "", l.Quantity, 0m, false)).ToList());

    [Fact]
    public void A_sale_gives_back_what_is_left_of_each_item()
    {
        var sale = Sale();
        var before = Refund(sale, 1m, (1, 1));

        var lines = RefundForms.Lines(sale, [before]);

        Assert.Equal([(1, 3, 2), (2, 2, 2)], lines.Select(l => (l.ProductId, l.Sold, l.Left)));
        Assert.Equal(3m, RefundForms.Amount(sale, [before], [new RefundSaleLineRequest(2, 1)]));
        Assert.Equal(8m, RefundForms.Amount(sale, [before], [new RefundSaleLineRequest(1, 2), new RefundSaleLineRequest(2, 2)]));
    }

    [Fact]
    public void A_full_refund_gives_back_exactly_what_was_paid_in_its_currency()
    {
        var sale = Sale(paid: 103_500m, currency: Currency.Syp);

        Assert.Equal(103_500m, RefundForms.Amount(sale, [], [new RefundSaleLineRequest(1, 3), new RefundSaleLineRequest(2, 2)]));
        Assert.Equal(11_500m, RefundForms.Amount(sale, [], [new RefundSaleLineRequest(1, 1)]));
    }

    [Fact]
    public void The_sale_refund_form_sends_the_typed_items_only()
    {
        var lines = RefundForms.Lines(Sale(), []);

        var good = RefundForms.Sale([new(lines[0], "2", true), new(lines[1], "", false)], "Cold", 4, onAccount: false);
        Assert.Equal("Cold", good.Request!.Reason);
        Assert.Equal(4, good.Request.CashBoxId);
        Assert.Equal(new RefundSaleLineRequest(1, 2, true), Assert.Single(good.Request.Lines!));

        Assert.Null(RefundForms.Sale([new(lines[0], "2", false)], "Cold", 4, onAccount: true).Request!.CashBoxId);
        var tooMany = RefundForms.Sale([new(lines[0], "4", false), new(lines[1], "x", false)], "Cold", 4, onAccount: false);
        Assert.Null(tooMany.Request);
        Assert.All(tooMany.LineErrors, e => Assert.Equal(RefundsText.UpToLeft, e));
        var empty = RefundForms.Sale([new(lines[0], "", false)], " ", null, onAccount: false);
        Assert.Null(empty.Request);
        Assert.NotNull(empty.LinesError);
        Assert.NotNull(empty.ReasonError);
        Assert.NotNull(empty.BoxError);
    }

    [Fact]
    public void The_subscription_refund_form_needs_an_amount_a_reason_and_a_box()
    {
        Assert.Equal(new RefundSubscriptionRequest("Moved away", 10m, Currency.Usd, 2, true), RefundForms.Subscription("10", Currency.Usd, " Moved away ", 2, true).Request);
        var bad = RefundForms.Subscription("0", Currency.Usd, "", null, false);
        Assert.Null(bad.Request);
        Assert.NotNull(bad.AmountError);
        Assert.NotNull(bad.ReasonError);
        Assert.NotNull(bad.BoxError);
    }

    [Theory]
    [InlineData(AppLanguage.English)]
    [InlineData(AppLanguage.Arabic)]
    public async Task The_refund_lists_find_a_sale_and_add_up(AppLanguage language)
    {
        var api = new SampleGymApi(Today);
        var sales = await api.GetSalesAsync(Today.AddDays(-7), Today);
        var all = RefundLists.Sales(sales, null, language);
        Assert.Equal(sales.Count(s => !s.IsProvisional), all.Count);
        var one = sales.First(s => !s.IsProvisional);
        Assert.Contains(RefundLists.Sales(sales, one.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), language), r => r.SaleId == one.Id);
        Assert.Empty(RefundLists.Sales(sales, "zzz-nobody", language));
        Assert.Contains(all, r => r.Detail2 == BidiText.Ltr("Cafeteria 1")); // the PC's name is not turned around in Arabic

        var refunds = await api.GetRefundsAsync(Today.AddMonths(-3), Today);
        Assert.Equal(refunds.Count, RefundLists.Refunds(refunds, await api.GetCashBoxesAsync(true), language).Count);
        Assert.Equal(refunds.Where(r => !r.OnAccount && r.Currency == Currency.Usd).Sum(r => r.Amount), RefundLists.Total(refunds).Usd);
    }

    [Fact]
    public async Task An_expense_leaves_the_main_box_in_cash_and_the_methods_box_otherwise()
    {
        var api = new SampleGymApi(Today);
        var boxes = await api.GetCashBoxesAsync();
        var methods = await api.GetPaymentMethodsAsync();
        var card = methods.First(m => !m.IsCash);

        Assert.Equal(AccountingIds.MainBox, FinanceForms.BoxOf(null, boxes));
        Assert.Equal(AccountingIds.MainBox, FinanceForms.BoxOf(methods.First(m => m.IsCash), boxes));
        Assert.Equal(AccountingIds.BankBox, FinanceForms.BoxOf(card with { CashBoxId = null }, boxes));
        Assert.Equal(AccountingIds.ReceptionBox, FinanceForms.BoxOf(card with { CashBoxId = AccountingIds.ReceptionBox }, boxes));
        Assert.Null(FinanceForms.BoxOf(null, boxes.Where(b => b.Id != AccountingIds.MainBox).ToList()));
    }

    [Fact]
    public void The_margin_follows_the_typed_price_and_cost()
    {
        var hint = ItemCosts.Hint("5", "2", Currency.Usd, null, AppLanguage.English);
        Assert.Contains("$3.00", hint, StringComparison.Ordinal);
        Assert.Contains("60", hint, StringComparison.Ordinal);
        Assert.Null(ItemCosts.Hint("5", "", Currency.Usd, null, AppLanguage.English));
        Assert.Equal(0m, ItemCosts.Minimum("0").Value);
        Assert.Equal(1.5m, ItemCosts.Minimum("1.5").Value);
        Assert.NotNull(ItemCosts.Minimum("").Error);
        Assert.NotNull(ItemCosts.Minimum("-1").Error);
    }

    [Fact]
    public async Task The_payroll_shows_what_is_taken_for_debts_and_what_is_paid()
    {
        var api = new SampleGymApi(Today);
        var payroll = await api.GetPayrollAsync(2026, 11);
        var line = payroll.Lines.First(l => l.Debt is { IsZero: false } && l.Net > 0);

        var changed = await api.SetPayrollDebtAsync(2026, 11, line.StaffId, new SetPayrollDebtRequest(5m));

        var now = changed.Lines.Single(l => l.StaffId == line.StaffId);
        Assert.Equal(5m, now.DebtDeduction);
        Assert.Equal(now.Net - 5m, now.ToPay);
        var csv = CsvExport.Build(PayrollSheet.Document(changed, AppLanguage.English), AppLanguage.English);
        Assert.Contains("Taken for debt", csv, StringComparison.Ordinal);
        Assert.Contains("To pay out", csv, StringComparison.Ordinal);
    }

    [Fact]
    public void The_payslip_shows_the_debt_only_when_something_is_taken()
    {
        var line = new PayrollLineDto(
            1, "Rana", 1, "Receptionist", "موظف استقبال", 400m, 200, 1.5m, 30, 30, 400m, 0m, 0, 0m, 0m, 0m, 0m, 0, 0m, 0, 0m, 12_000, 12_000, []);
        PayslipDto Slip(PayrollLineDto l) => new(
            2026, 11, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), PayrollStatus.Draft, Currency.Usd, l, [], [], [], [], []);

        Assert.Null(PayslipLayout.Build(Slip(line), AppLanguage.English, 11_500m).DebtTaken);
        var document = PayslipLayout.Build(Slip(line with { DebtDeduction = 50m }), AppLanguage.English, 11_500m);
        Assert.Contains("$50.00", document.DebtTaken!.Amount, StringComparison.Ordinal);
        Assert.Equal(Money.Format(line.Net - 50m, AppLanguage.English), document.ToPay!.Amount);
    }

    [Fact]
    public async Task The_profit_page_says_what_is_not_part_of_the_profit()
    {
        var report = await new SampleGymApi(Today).GetProfitReportAsync(Today.AddMonths(-3), Today);

        Assert.Equal(report.Revenue - report.Purchases - report.Expenses + report.CashDifferences, report.Profit);
        var notes = ProfitTables.Notes(report with { Refunds = 12m, StockValue = 80m, RawMaterialsExpenses = 0m, Withdrawals = 0m }, AppLanguage.English);
        Assert.Contains(notes, n => n.Contains("$12.00", StringComparison.Ordinal));
        Assert.Contains(notes, n => n.Contains("$80.00", StringComparison.Ordinal));
        Assert.Equal(2, notes.Count);
    }
}
