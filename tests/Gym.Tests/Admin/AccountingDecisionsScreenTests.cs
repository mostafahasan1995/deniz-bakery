using Gym.Admin.Logic;
using Gym.Admin.Pages;
using Gym.Client;
using Gym.Client.Sample;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Tests.Admin;

/// <summary>The owner's decisions after the accounting audit on the screens, the papers and the sample data: withdrawals, a salary below zero, a cancelled payroll.</summary>
public sealed class AccountingDecisionsScreenTests
{
    private static readonly DateOnly Today = new(2026, 12, 21);

    private static PayrollLineDto Line(int id, string name, decimal pay, decimal deductions, decimal debt = 0m, decimal carried = 0m) => new(
        id, name, 1, "Receptionist", "موظف استقبال", pay, 200, 1.5m, 30, 30, pay, 0m, 0, 0m, 0m, deductions, 0m, 0, 0m, 0, 0m, 12_000, 12_000, [],
        DebtDeduction: debt, CarriedOver: carried);

    [Fact]
    public void A_new_voucher_offers_one_withdrawal_and_an_old_other_payment_has_its_name()
    {
        Assert.DoesNotContain(VoucherPurpose.OtherPayment, AccountingForms.PaymentPurposes);
        Assert.Contains(VoucherPurpose.ManagementWithdrawal, AccountingForms.PaymentPurposes);
        Assert.Equal("سحب خاص للإدارة", VouchersText.Purpose(VoucherPurpose.ManagementWithdrawal).Ar);
        Assert.Equal(VouchersText.Purpose(VoucherPurpose.ManagementWithdrawal), VouchersText.Purpose(VoucherPurpose.OtherPayment));
        Assert.NotEqual(VouchersText.Withdrawal, VouchersText.Purpose(VoucherPurpose.OtherReceipt));
    }

    /// <summary>
    /// By hand: Rana earned 500 and pays 60 of a debt: gets 440. Sami earned 100 less 150: gets 0 and owes 50. The month costs
    /// 500 − 50 = 450 = 440 paid + 60 of a debt − 50 owed.
    /// </summary>
    [Fact]
    public void The_payroll_sheet_and_the_payslip_say_what_is_carried_to_next_month()
    {
        var (rana, sami) = (Line(1, "Rana", 500m, 0m, debt: 60m), Line(2, "Sami", 100m, 150m, carried: 50m));
        var payroll = new PayrollDto(2026, 11, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), PayrollStatus.Draft, Currency.Usd, [rana, sami]);
        Assert.Equal((450m, 60m, 50m, 440m), (payroll.TotalNet, payroll.TotalDebtDeductions, payroll.TotalCarriedOver, payroll.TotalToPay));

        var document = PayrollSheet.Document(payroll, AppLanguage.English);
        Assert.Equal(["450.00", "60.00", "50.00", "440.00"], document.Totals.Skip(3).Select(t => t.Raw));
        Assert.Equal(["Net", "Taken for debt", "Carried to next month", "To pay"], document.Tables[0].Columns.Skip(19).Take(4).Select(c => c.Header));
        Assert.Equal(["-50.00", "0.00", "50.00", "0.00"], document.Tables[0].Rows[1].Skip(19).Take(4).Select(c => c.Raw));
        Assert.Contains("$50.00", PayrollSheet.DebtDetail(sami, Currency.Usd, AppLanguage.English), StringComparison.Ordinal);
        Assert.Null(PayrollSheet.DebtDetail(Line(3, "Ali", 100m, 0m), Currency.Usd, AppLanguage.English));

        PayslipDocument Slip(PayrollLineDto line) => PayslipLayout.Build(
            new PayslipDto(2026, 11, payroll.From, payroll.To, PayrollStatus.Draft, Currency.Usd, line, [], [], [], [], []), AppLanguage.English);
        Assert.Equal(["-$50.00", "$50.00", "$0.00"], Slip(sami).Closing.Select(r => r.Amount));
        Assert.Equal("Carried to next month", Slip(sami).CarriedOver!.Label);
        Assert.Equal(["$500.00", "-$60.00", "$440.00"], Slip(rana).Closing.Select(r => r.Amount));
        Assert.Equal(["$100.00"], Slip(Line(3, "Ali", 100m, 0m)).Closing.Select(r => r.Amount));
    }

    /// <summary>A month paid before the rule: its minus was forgiven, so it shows no carried amount and costs what was paid.</summary>
    [Fact]
    public void A_month_paid_before_the_rule_reads_as_it_did()
    {
        var old = new PayrollDto(
            2026, 10, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), PayrollStatus.Paid, Currency.Usd, [Line(1, "Rana", 500m, 0m), Line(2, "Sami", 100m, 200m)]);
        Assert.Equal((500m, 0m, 500m), (old.TotalNet, old.TotalCarriedOver, old.TotalToPay));
        Assert.Equal(4, PayrollSheet.Document(old, AppLanguage.English).Totals.Count);
    }

    /// <summary>
    /// The sample follows the server: a person whose deductions are 50 above the pay gets 0 and owes 50; the payment is cancelled
    /// (box, debts and expense as before, the payment kept), then paid again.
    /// </summary>
    [Fact]
    public async Task The_sample_carries_a_minus_over_and_cancels_a_payment()
    {
        var api = new SampleGymApi(Today);
        var draft = await api.GetPayrollAsync(2026, 11);
        Assert.Equal(PayrollStatus.Draft, draft.Status);
        var line = draft.Lines.First(l => l.Net > 0);
        await api.CreatePayAdjustmentAsync(new SavePayAdjustmentRequest(line.StaffId, 2026, 11, PayAdjustmentKind.Deduction, line.Net + 50m, "Broken equipment"));
        var owed = await OwedAsync(api, line.StaffId);
        var box = await BoxAsync(api);

        draft = await api.GetPayrollAsync(2026, 11);
        var minus = draft.Lines.Single(l => l.StaffId == line.StaffId);
        Assert.Equal((-50m, 50m, 0m), (minus.Net, minus.CarriedOver, minus.ToPay));
        Assert.Equal(draft.TotalNet, draft.TotalToPay + draft.TotalDebtDeductions - draft.TotalCarriedOver);

        var paid = await api.PayPayrollAsync(2026, 11, new PayPayrollRequest(Today, null, AccountingIds.MainBox));
        Assert.Equal(owed + 50m, await OwedAsync(api, line.StaffId));
        Assert.Equal(box - paid.TotalToPay, await BoxAsync(api));
        var statement = await api.GetDebtorStatementAsync(line.StaffId, null, Today, Today);
        Assert.Equal(50m, statement.Entries.Single(e => e.Kind == AccountEntryKind.PayrollCarriedOver).Amount);
        Assert.Equal("مُرحَّل من الراتب", AccountingText.Entry(AccountEntryKind.PayrollCarriedOver).Ar);

        var cancelled = (await api.CancelPayrollAsync(2026, 11, new CancelPayrollRequest("A bonus was missing", paid.RunId))).Item;
        Assert.Equal(PayrollStatus.Draft, cancelled.Status);
        Assert.Equal((owed, box), (await OwedAsync(api, line.StaffId), await BoxAsync(api)));
        Assert.DoesNotContain(await api.GetExpensesAsync(Today, Today), x => x.IsFromPayroll);
        var kept = Assert.Single(cancelled.Cancelled!);
        Assert.Equal((paid.TotalNet, paid.TotalToPay, 50m, "A bonus was missing"), (kept.TotalNet, kept.PaidOut, kept.CarriedOver, kept.Cancelled.Reason));
        var text = PayrollSheet.CancelledPayment(kept, AppLanguage.English);
        Assert.Contains("A bonus was missing", text, StringComparison.Ordinal);
        Assert.Contains("carried over $50.00", text, StringComparison.Ordinal);

        Assert.Equal("already_cancelled", (await Assert.ThrowsAsync<GymApiException>(() => api.CancelPayrollAsync(2026, 11, new CancelPayrollRequest("Again", paid.RunId)))).Code);
        Assert.Equal(PayrollStatus.Paid, (await api.PayPayrollAsync(2026, 11, new PayPayrollRequest(Today, null, AccountingIds.MainBox))).Status);
        Assert.Equal((owed + 50m, box - paid.TotalToPay), (await OwedAsync(api, line.StaffId), await BoxAsync(api)));
    }

    [Fact]
    public void The_new_warning_and_the_new_codes_have_words()
    {
        var warning = AccountingFormat.Warning(new AccountingWarningDto(AccountingWarningKind.CarriedDebtSettled, "Rana", "رنا", 50m, Currency.Usd, 3), AppLanguage.English);
        Assert.Contains("Rana", warning, StringComparison.Ordinal);
        Assert.Contains("$50.00", warning, StringComparison.Ordinal);
        Assert.NotNull(FinanceForms.ErrorFor("payroll_not_paid"));
        Assert.NotNull(AccountingErrors.ForCode("already_cancelled"));
    }

    private static async Task<decimal> OwedAsync(SampleGymApi api, int staffId) =>
        (await api.GetDebtorsAsync(true)).FirstOrDefault(d => d.StaffId == staffId)?.Balance.Usd ?? 0m;

    private static async Task<decimal> BoxAsync(SampleGymApi api) => (await api.GetCashBoxesAsync()).Single(b => b.Id == AccountingIds.MainBox).Balance.Usd;
}
