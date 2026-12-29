using Gym.Admin;
using Gym.Admin.Logic;
using Gym.Admin.Pages;
using Gym.Client.Sample;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Tests.Admin;

/// <summary>What the accounting money screens (A1) check, send and show.</summary>
public sealed class AccountingScreensTests
{
    private static readonly DateOnly Day = new(2026, 12, 20);
    private static readonly DateTime At = new(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc);

    private static VoucherInput Input(VoucherPurpose purpose, string? amount = "250000") => new(
        purpose, 1, Currency.Syp, amount, Day, "أبو خالد", " سبب ", SupplierId: 7, BillId: 9, StaffId: 11, PersonId: 13, CategoryId: 15, SectionId: 3, SettleCurrency: Currency.Usd);

    [Fact]
    public void A_voucher_sends_only_what_its_purpose_uses()
    {
        CreateVoucherRequest Of(VoucherPurpose purpose) => AccountingForms.Voucher(Input(purpose)).Request!;

        var bill = Of(VoucherPurpose.SupplierPayment);
        Assert.Equal((7, 9, null, null, null), (bill.SupplierId, bill.BillId, bill.StaffId, bill.ExpenseCategoryId, bill.PartyName));
        Assert.Null(bill.SettleCurrency); // the bill's own currency decides
        Assert.Equal((250_000m, "سبب", Day), (bill.Amount, bill.Reason, bill.Date));

        var account = AccountingForms.Voucher(Input(VoucherPurpose.SupplierPayment) with { BillId = null }).Request!;
        Assert.Equal(Currency.Usd, account.SettleCurrency);

        var expense = Of(VoucherPurpose.Expense);
        Assert.Equal((15, 3, null, null), (expense.ExpenseCategoryId, expense.SectionId, expense.SupplierId, expense.SettleCurrency));

        var advance = Of(VoucherPurpose.StaffAdvance);
        Assert.Equal((11, null, null), (advance.StaffId, advance.PersonId, advance.SettleCurrency));

        var person = AccountingForms.Voucher(Input(VoucherPurpose.DebtPayment) with { StaffId = null }).Request!;
        Assert.Equal((null, 13, Currency.Usd), (person.StaffId, person.PersonId, person.SettleCurrency));

        var deposit = Of(VoucherPurpose.ManagementDeposit);
        Assert.Equal(("أبو خالد", null, null), (deposit.PartyName, deposit.SupplierId, deposit.StaffId));
    }

    [Fact]
    public void A_voucher_says_what_is_missing()
    {
        var empty = AccountingForms.Voucher(new VoucherInput(VoucherPurpose.SupplierPayment, null, Currency.Syp, "", null));
        Assert.Null(empty.Request);
        Assert.Equal(AccountingErrors.SupplierRequired, empty.WhoError);
        Assert.Equal(AdminText.Required, empty.BoxError);
        Assert.Equal(AdminText.Required, empty.DateError);
        Assert.NotNull(empty.AmountError);

        Assert.Equal(AccountingErrors.DebtorRequired, AccountingForms.Voucher(new VoucherInput(VoucherPurpose.DebtPayment, 1, Currency.Syp, "5", Day)).WhoError);
        Assert.Equal(AccountingErrors.StaffRequired, AccountingForms.Voucher(new VoucherInput(VoucherPurpose.StaffAdvance, 1, Currency.Syp, "5", Day)).WhoError);
        Assert.Equal(AccountingErrors.CategoryRequired, AccountingForms.Voucher(new VoucherInput(VoucherPurpose.Expense, 1, Currency.Syp, "5", Day)).WhoError);
        Assert.Null(AccountingForms.Voucher(new VoucherInput(VoucherPurpose.OtherReceipt, 1, Currency.Usd, "0", Day)).Request);
        // Every purpose can be chosen but the old "other payment": it is a withdrawal now.
        Assert.All(Enum.GetValues<VoucherPurpose>().Where(p => p != VoucherPurpose.OtherPayment), p => Assert.Contains(p, AccountingForms.Purposes(VoucherRules.KindOf(p))));
    }

    [Fact]
    public void A_transfer_needs_two_boxes_and_an_opening_balance_may_be_empty()
    {
        Assert.Equal(new CreateCashTransferRequest(4, 1, Currency.Syp, 500_000m, Day), AccountingForms.Transfer(4, 1, Currency.Syp, "500000", Day, " ").Request);
        Assert.Equal(CashBoxesText.SameBox, AccountingForms.Transfer(1, 1, Currency.Syp, "5", Day, null).ToError);
        Assert.Null(AccountingForms.Transfer(1, null, Currency.Syp, "5", Day, null).Request);

        Assert.Equal(new CurrencyAmounts(20m, 0m), AccountingForms.Pair("", "20").Value);
        var wrong = AccountingForms.Pair("abc", "");
        Assert.Null(wrong.Value);
        Assert.NotNull(wrong.SypError);
        Assert.Null(wrong.UsdError);

        Assert.Equal(("المستودع", "المستودع"), (AccountingForms.Names(" ", "المستودع").En, AccountingForms.Names(null, "المستودع").Ar));
        Assert.Equal(AdminText.Required, AccountingForms.Names(null, "").ArError);
    }

    [Fact]
    public void Amounts_and_balances_are_written_per_currency_pounds_first()
    {
        Assert.Equal("0 SYP", AccountingFormat.Pair(CurrencyAmounts.Zero, AppLanguage.English));
        var both = AccountingFormat.Pair(new CurrencyAmounts(20m, 1_000_000m), AppLanguage.English);
        Assert.True(both.IndexOf("1,000,000", StringComparison.Ordinal) < both.IndexOf("20.00", StringComparison.Ordinal), both);
        Assert.Equal(SuppliersText.Settled.En, AccountingFormat.Supplier(CurrencyAmounts.Zero, AppLanguage.English));
        var mixed = AccountingFormat.Supplier(new CurrencyAmounts(-5m, 1_000_000m), AppLanguage.English);
        Assert.Contains("1,000,000", mixed, StringComparison.Ordinal);
        Assert.Contains("5.00", mixed, StringComparison.Ordinal);
        Assert.DoesNotContain("-", mixed, StringComparison.Ordinal); // in words, no minus sign
        Assert.Equal(new CurrencyAmounts(3m, 10m), AccountingFormat.OwedTotal([new(3m, -4m), new(-1m, 10m)]));
        Assert.True(AccountingFormat.IsBelowZero(new CurrencyAmounts(0m, -1m)));
    }

    [Fact]
    public void A_payment_takes_off_the_debt_in_its_own_currency_first()
    {
        Assert.Null(AccountingFormat.SettleCurrency(new CurrencyAmounts(10m, 5m), Currency.Syp));
        Assert.Equal(Currency.Usd, AccountingFormat.SettleCurrency(new CurrencyAmounts(10m), Currency.Syp));
        Assert.Equal(Currency.Syp, AccountingFormat.SettleCurrency(new CurrencyAmounts(0m, 9m), Currency.Usd));
        Assert.Null(AccountingFormat.SettleCurrency(CurrencyAmounts.Zero, Currency.Usd));
        Assert.Null(AccountingFormat.SettleCurrency(null, Currency.Usd));
        Assert.Equal(1_150_000m, AccountingFormat.Convert(100m, Currency.Usd, Currency.Syp, 11_500m));
        Assert.Null(AccountingFormat.Convert(100m, Currency.Usd, Currency.Syp, null));
        Assert.Equal(100m, AccountingFormat.Convert(100m, Currency.Usd, Currency.Usd, null));
    }

    [Fact]
    public void Only_a_finished_month_can_be_closed()
    {
        var closed = new MonthCloseDto(2026, 11, true, At, "Rana");
        var old = new MonthCloseDto(2025, 2, true, At, "Rana");
        var months = AccountingLists.Months([closed, old], new DateOnly(2026, 12, 27));

        Assert.Equal(13, months.Count);
        Assert.Equal((2026, 12), (months[0].Year, months[0].Month));
        Assert.Equal((2025, 2), (months[^1].Year, months[^1].Month));
        Assert.False(months[0].CanClose(new DateOnly(2026, 12, 31)));
        Assert.True(months[0].CanClose(new DateOnly(2027, 1, 1)));
        Assert.False(months[1].CanClose(new DateOnly(2026, 12, 27))); // closed already
        Assert.True(months[2].CanClose(new DateOnly(2026, 12, 27)));
    }

    [Theory]
    [InlineData(AppLanguage.Arabic)]
    [InlineData(AppLanguage.English)]
    public async Task The_statements_and_vouchers_on_screen_add_up(AppLanguage language)
    {
        var today = new DateOnly(2026, 11, 27);
        var api = new SampleGymApi(today);
        var from = today.AddDays(-30);

        foreach (var box in await api.GetCashBoxesAsync())
        {
            var statement = await api.GetCashBoxStatementAsync(box.Id, from, today);
            Assert.Equal(box.Balance, statement.Closing);
            Assert.Equal(statement.Closing, statement.Opening.Plus(statement.In).Minus(statement.Out));
            var model = StatementModel.OfBox(statement, language);
            Assert.Equal(4, model.Totals.Count);
            Assert.Equal(statement.Movements.Count, model.Lines.Count);
            Assert.All(model.Lines, l => Assert.False(string.IsNullOrWhiteSpace(l.What)));
        }

        var main = StatementModel.OfBox(await api.GetCashBoxStatementAsync(1, from, today), language);
        var kinds = main.Lines.Select(l => l.Source).OfType<StatementSource>().Select(s => s.Kind).ToHashSet();
        Assert.Contains(StatementSourceKind.Voucher, kinds);
        Assert.Contains(StatementSourceKind.Transfer, kinds);

        var vouchers = await api.GetVouchersAsync(from, today);
        var (into, outOf) = AccountingLists.VoucherTotals(vouchers);
        Assert.Equal(vouchers.Where(v => v is { Cancelled: null, Kind: VoucherKind.Receipt, Currency: Currency.Syp }).Sum(v => v.Amount), into.Syp);
        Assert.Equal(vouchers.Where(v => v is { Cancelled: null, Kind: VoucherKind.Payment, Currency: Currency.Usd }).Sum(v => v.Amount), outOf.Usd);
        Assert.Contains(vouchers, v => v.Cancelled is not null);
        foreach (var voucher in vouchers)
        {
            var slip = SlipLayout.Voucher(voucher, language);
            Assert.Equal(Money.Format(voucher.Currency, voucher.Amount, language), slip.Total!.Value);
            Assert.Equal(voucher.Cancelled is null, slip.Cancelled is null);
            Assert.All(slip.Rows, r => Assert.False(string.IsNullOrWhiteSpace(r.Value), r.Label));
        }

        var supplier = (await api.GetSuppliersAsync()).First(s => s.OpenBills > 0);
        var account = StatementModel.OfSupplier(await api.GetSupplierStatementAsync(supplier.Id, from, today), language);
        Assert.Contains(account.Lines, l => l.Source is StatementSource { Kind: StatementSourceKind.Bill });
        Assert.Contains(account.Lines, l => l.Source is StatementSource { Kind: StatementSourceKind.Voucher });
    }

    [Fact]
    public async Task Every_section_line_is_revenue_minus_its_costs_and_the_last_is_the_gym()
    {
        var today = new DateOnly(2026, 11, 27);
        var api = new SampleGymApi(today);
        var report = await api.GetSectionProfitAsync(today.AddDays(-40), today);
        var rows = SectionProfitRows.Of(report, AppLanguage.English);

        Assert.Equal(report.Sections.Count + 1, rows.Count);
        Assert.All(report.Sections, s => Assert.Equal(s.Revenue - s.Purchases - s.GoodsMoved - s.Salaries - s.Expenses + s.CashDifferences, s.Profit));
        Assert.Equal(0m, report.Sections.Sum(s => s.GoodsMoved));
        Assert.Equal(report.Sections.Sum(s => s.Profit), report.Profit);
        Assert.Equal(AccountingText.WholeGym.En, rows[^1].Name);
        Assert.Equal(Money.Format(report.Currency, report.Profit, AppLanguage.English), rows[^1].Profit);
        Assert.Equal(report.Profit < 0, rows[^1].IsLoss);
        Assert.Contains(SectionProfitRows.Notes(report, AppLanguage.English), n => n.Value == Money.Format(report.Currency, report.StockValue, AppLanguage.English));
    }

    [Fact]
    public void Renaming_a_payment_method_keeps_its_box()
    {
        var entry = new ListEntry(3, "Card", "بطاقة", false, true, true, 2, CashBoxId: 5);
        Assert.Equal(new SavePaymentMethodRequest("Visa", "فيزا", 2, true, 5), ListsLogic.PaymentMethod("Visa", "فيزا", entry, 9));
    }
}
