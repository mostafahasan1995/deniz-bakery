using System.Text.Json;
using Gym.Client;

namespace Gym.IntegrationTests.Api;

/// <summary>
/// The four decisions of the owner after the accounting audit, each with figures worked out by hand first (debit and credit in
/// the comments): cash differences are in the profit, what the management takes is not, a salary below zero is carried over, and
/// a paid payroll can be cancelled. A gym of its own per test.
/// </summary>
public sealed class AccountingDecisionsTests
{
    private const int MainBox = AccountingIds.MainBox;
    private const int BarBox = AccountingIds.BarBox;
    private const int CafeteriaBox = AccountingIds.CafeteriaBox;
    private static readonly DateOnly Day = new(2027, 10, 4);

    private static CurrencyAmounts Usd(decimal amount) => new(amount);

    private static CurrencyAmounts Both(decimal usd, decimal syp) => new(usd, syp);

    private static async Task<string?> CodeAsync(Func<Task> call) => (await Assert.ThrowsAsync<GymApiException>(call)).Code;

    private static async Task<CurrencyAmounts> HeldAsync(GymApiClient admin, int box) => (await admin.GetCashBoxesAsync()).Single(b => b.Id == box).Balance;

    /// <summary>A new gym on <see cref="Day"/> with the dollar at 10,000.</summary>
    private static async Task InNewGymAsync(Func<ApiFactory, GymApiClient, Task> test)
    {
        var gym = new ApiFactory();
        try
        {
            await gym.InitializeAsync();
            gym.Time.SetToday(Day);
            var admin = await gym.AdminAsync();
            await admin.SetExchangeRateAsync(new SetExchangeRateRequest(10_000m));
            await test(gym, admin);
        }
        finally
        {
            await ((IAsyncLifetime)gym).DisposeAsync();
        }
    }

    // 1. Cash differences

    /// <summary>The differences of some days on every report that shows them; the profit is only those here.</summary>
    private static async Task DifferenceIsAsync(GymApiClient admin, decimal expected, DateOnly from, DateOnly to, int? section, decimal otherProfit = 0)
    {
        var profit = await admin.GetProfitReportAsync(from, to);
        Assert.Equal((expected, expected + otherProfit), (profit.CashDifferences, profit.Profit));
        Assert.Equal((expected, expected + otherProfit), (profit.ByMonth.Sum(m => m.CashDifferences), profit.ByMonth.Sum(m => m.Profit)));
        var sections = await admin.GetSectionProfitAsync(from, to);
        Assert.Equal((expected, expected + otherProfit), (sections.CashDifferences, sections.Profit));
        Assert.Equal(expected, sections.Sections.Single(s => s.SectionId == section).CashDifferences);
        Assert.All(sections.Sections.Where(s => s.SectionId != section), s => Assert.Equal(0m, s.CashDifferences));
    }

    /// <summary>
    /// The cafeteria box starts with 100 dollars and 500,000 pounds, the dollar at 10,000. The shift opens with 97 (3 short) and
    /// 520,000 (20,000 = 2 over): −1. A sale of 12.50; it closes with 110 (0.50 over 109.50) and 500,000 (20,000 = 2 short): −1.50.
    /// The next day at 20,000 the next shift finds 480,000 (20,000 = 1 short): −1. The old day stays −2.50.
    /// </summary>
    [Fact]
    public Task A_till_that_is_short_lowers_the_profit_and_one_that_is_over_raises_it() => InNewGymAsync(async (gym, admin) =>
    {
        var item = await admin.NewProductAsync(price: 12.50m, stock: 10);
        var cashier = await gym.CashierAsync();
        await admin.SetOpeningBalanceAsync(CafeteriaBox, new SetOpeningBalanceRequest(Both(100m, 500_000m)));
        await DifferenceIsAsync(admin, 0m, Day, Day, null); // an opening balance is no profit

        gym.Time.Advance(TimeSpan.FromMinutes(10));
        var shift = await cashier.OpenShiftAsync(new OpenShiftRequest("Till", Opening: Both(97m, 520_000m), CashBoxId: CafeteriaBox));
        await DifferenceIsAsync(admin, -1m, Day, Day, AccountingIds.CafeteriaSection);
        gym.Time.Advance(TimeSpan.FromMinutes(10));
        await cashier.CreateSaleAsync(new CreateSaleRequest("Till", [new(item.Id, 1)], Payment: new PaymentRequest(Currency.Usd, CashBoxId: CafeteriaBox)));
        gym.Time.Advance(TimeSpan.FromMinutes(10));
        await cashier.CloseShiftAsync(shift.Id, new CloseShiftRequest(Counted: Both(110m, 500_000m)));
        await DifferenceIsAsync(admin, -2.50m, Day, Day, AccountingIds.CafeteriaSection, 12.50m);

        gym.Time.SetToday(Day.AddDays(1));
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(20_000m));
        gym.Time.Advance(TimeSpan.FromMinutes(10));
        await cashier.OpenShiftAsync(new OpenShiftRequest("Till", Opening: Both(110m, 480_000m), CashBoxId: CafeteriaBox));
        await DifferenceIsAsync(admin, -1m, Day.AddDays(1), Day.AddDays(1), AccountingIds.CafeteriaSection);
        await DifferenceIsAsync(admin, -2.50m, Day, Day, AccountingIds.CafeteriaSection, 12.50m);
        await DifferenceIsAsync(admin, -3.50m, Day, Day.AddDays(1), AccountingIds.CafeteriaSection, 12.50m);
        var week = (await admin.GetWeeklyReportAsync(Day)).Week;
        Assert.Equal((-3.50m, 9m), (week.CashDifferences, week.Profit));
    });

    /// <summary>
    /// Prices in pounds at 10,000: 10 dollars before, 8 counted, 2 short = −20,000 pounds. The main box is nobody's section: General.
    /// </summary>
    [Fact]
    public Task A_box_without_a_section_is_generals_also_with_prices_in_pounds() => InNewGymAsync(async (gym, admin) =>
    {
        await admin.ChangeInputCurrencyAsync(new ChangeCurrencyRequest(Currency.Syp, 10_000m));
        await admin.SetOpeningBalanceAsync(MainBox, new SetOpeningBalanceRequest(Both(10m, 300_000m)));
        gym.Time.Advance(TimeSpan.FromMinutes(10));

        await admin.CreateCashCollectionAsync(new CreateCashCollectionRequest([new(MainBox, Both(8m, 300_000m))], MainBox));

        await DifferenceIsAsync(admin, -20_000m, Day, Day, null);
        Assert.Equal(Currency.Syp, (await admin.GetProfitReportAsync(Day, Day)).Currency);
    });

    /// <summary>
    /// Nobody typed what the bar box had. The first count finds 50: that is its opening balance and no profit. Then 45 is typed: the
    /// count found 5 more. Corrected to 50: no difference. Corrected to nothing: unknown again, no difference.
    /// </summary>
    [Fact]
    public Task The_first_count_of_a_box_is_its_opening_balance_and_not_a_profit() => InNewGymAsync(async (gym, admin) =>
    {
        var cashier = await gym.CashierAsync();
        var shift = await cashier.OpenShiftAsync(new OpenShiftRequest("Till", Opening: Usd(50m), CashBoxId: BarBox));
        await DifferenceIsAsync(admin, 0m, Day, Day, null);

        gym.Time.SetToday(Day.AddDays(2));
        foreach (var (opening, difference) in new[] { (45m, 5m), (50m, 0m), (0m, 0m), (60m, -10m) })
        {
            gym.Time.Advance(TimeSpan.FromMinutes(10));
            await admin.SetOpeningBalanceAsync(BarBox, new SetOpeningBalanceRequest(Usd(opening), Day));
            Assert.Equal(Usd(50m), await HeldAsync(admin, BarBox));
            await DifferenceIsAsync(admin, difference, Day, Day, difference == 0 ? null : AccountingIds.BarSection); // on the day of the count
            await DifferenceIsAsync(admin, difference, Day, gym.Today, difference == 0 ? null : AccountingIds.BarSection);
        }

        // 60 before, 50 counted then, 48 now: 10 short that day and 2 today.
        await cashier.CloseShiftAsync(shift.Id, new CloseShiftRequest(Counted: Usd(48m)));
        await DifferenceIsAsync(admin, -2m, gym.Today, gym.Today, AccountingIds.BarSection);
        await DifferenceIsAsync(admin, -12m, Day, gym.Today, AccountingIds.BarSection);
    });

    /// <summary>
    /// 100 in the box, a sale of 10 on a till without network, 110 counted: 10 over. The sale arrives: nothing was over, the 10 are
    /// sales. Once, not twice.
    /// </summary>
    [Fact]
    public Task A_sale_that_arrives_after_the_count_is_a_sale_and_no_longer_a_difference() => InNewGymAsync(async (gym, admin) =>
    {
        var item = await admin.NewProductAsync(price: 10m, stock: 10);
        var (cashier, staff) = await gym.StaffAsync(StaffRole.Cashier);
        await admin.SetOpeningBalanceAsync(CafeteriaBox, new SetOpeningBalanceRequest(Usd(100m)));
        gym.Time.Advance(TimeSpan.FromMinutes(10));
        var sold = gym.Time.GetUtcNow().UtcDateTime;
        gym.Time.Advance(TimeSpan.FromMinutes(10));
        await cashier.OpenShiftAsync(new OpenShiftRequest("Till", Opening: Usd(110m), CashBoxId: CafeteriaBox));
        await DifferenceIsAsync(admin, 10m, Day, Day, AccountingIds.CafeteriaSection);

        gym.Time.SetToday(Day.AddDays(1));
        var payload = new SaleCreateOp(
            new CreateSaleRequest("Till", [new(item.Id, 1)], Payment: new PaymentRequest(Currency.Usd, CashBoxId: CafeteriaBox)), "L-1", [new SaleLinePrice(item.Id, 10m, Currency.Usd)]);
        var operation = new SyncOperationDto(Guid.NewGuid(), SyncOpKinds.SaleCreate, sold, staff.Id, true, JsonSerializer.SerializeToElement(payload, GymJson.Options));
        var result = Assert.Single((await cashier.PushSyncAsync(new SyncPushRequest("till-9", "Till", SyncScopeNames.Cafeteria, [operation]))).Results);
        Assert.True(result.Status == SyncOpStatus.Applied, $"{result.Code}: {result.Message}");

        Assert.Equal(Usd(110m), await HeldAsync(admin, CafeteriaBox));
        await DifferenceIsAsync(admin, 0m, Day, Day, null, 10m);
        await DifferenceIsAsync(admin, 0m, Day, gym.Today, null, 10m);
    });

    /// <summary>
    /// Two boxes of 100 are counted with 92 (8 short each). The next day the bar's shift counts 92 again. On the third day the
    /// record is cancelled: nobody counted the boxes on the first day. The cafeteria box is not short any more (+8 on the third
    /// day); the bar's 8 are missing all the same, found by the shift.
    /// </summary>
    [Fact]
    public Task Cancelling_a_count_takes_its_difference_out_of_the_profit() => InNewGymAsync(async (gym, admin) =>
    {
        var cashier = await gym.CashierAsync();
        await admin.SetOpeningBalanceAsync(BarBox, new SetOpeningBalanceRequest(Usd(100m)));
        await admin.SetOpeningBalanceAsync(CafeteriaBox, new SetOpeningBalanceRequest(Usd(100m)));
        gym.Time.Advance(TimeSpan.FromMinutes(10));
        var record = (await admin.CreateCashCollectionAsync(new CreateCashCollectionRequest(
            [new(BarBox, Usd(92m), CurrencyAmounts.Zero), new(CafeteriaBox, Usd(92m), CurrencyAmounts.Zero)], MainBox))).Item;
        Assert.Equal((-16m, -16m), ((await admin.GetProfitReportAsync(Day, Day)).CashDifferences, (await admin.GetProfitReportAsync(Day, Day)).Profit));
        gym.Time.SetToday(Day.AddDays(1));
        await cashier.OpenShiftAsync(new OpenShiftRequest("Till", Opening: Usd(92m), CashBoxId: BarBox));
        await DifferenceIsAsync(admin, 0m, gym.Today, gym.Today, null);

        gym.Time.SetToday(Day.AddDays(2));
        await admin.CancelCashCollectionAsync(record.Id, new CancelRequest("Counted the wrong boxes"));

        Assert.Equal((Usd(92m), Usd(100m)), (await HeldAsync(admin, BarBox), await HeldAsync(admin, CafeteriaBox)));
        await DifferenceIsAsync(admin, 8m, gym.Today, gym.Today, AccountingIds.CafeteriaSection);
        await DifferenceIsAsync(admin, -8m, Day, gym.Today, AccountingIds.BarSection);
        Assert.Equal(-16m, (await admin.GetProfitReportAsync(Day, Day)).CashDifferences); // the first day stays as it was reported
    });

    // 2. What the management takes for itself

    /// <summary>
    /// 50 dollars, 100,000 pounds at 10,000 (= 10) with the old name "other payment" and 7 more, cancelled. Rent 40. The profit is
    /// −40; the withdrawals are 60 beside it. The box: −50 − 40 dollars and −100,000 pounds.
    /// </summary>
    [Fact]
    public Task What_the_management_takes_is_shown_beside_the_profit_and_never_in_it() => InNewGymAsync(async (gym, admin) =>
    {
        async Task<VoucherDto> TakeAsync(VoucherPurpose purpose, Currency currency, decimal amount) =>
            (await admin.CreateVoucherAsync(new CreateVoucherRequest(purpose, MainBox, currency, amount, Reason: "Private"))).Item;
        async Task ShowsAsync(decimal withdrawals)
        {
            var (profit, sections) = (await admin.GetProfitReportAsync(Day, Day), await admin.GetSectionProfitAsync(Day, Day));
            Assert.Equal((-40m, withdrawals), (profit.Profit, profit.Withdrawals));
            Assert.Equal((-40m, withdrawals), (sections.Profit, sections.Withdrawals));
        }

        var rent = (await admin.GetExpenseCategoriesAsync()).First(c => c.Code == ExpenseCategoryCodes.Rent).Id;
        await admin.CreateExpenseAsync(new SaveExpenseRequest(rent, Day, 40m, CashBoxId: MainBox));
        var now = await TakeAsync(VoucherPurpose.ManagementWithdrawal, Currency.Usd, 50m);
        var old = await TakeAsync(VoucherPurpose.OtherPayment, Currency.Syp, 100_000m); // an older station still sends it
        var wrong = await TakeAsync(VoucherPurpose.OtherPayment, Currency.Usd, 7m);
        await admin.CancelVoucherAsync(wrong.Id, new CancelRequest("Typed twice"));
        await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.ManagementDeposit, MainBox, Currency.Usd, 0.50m));
        await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.ManagementWithdrawal, MainBox, Currency.Usd, 0.50m, Day.AddDays(-1)));

        await ShowsAsync(60m);
        Assert.Equal(Both(-90m, -100_000m), await HeldAsync(admin, MainBox));

        // The list of the withdrawals has the old ones too; nothing of them was rewritten.
        var listed = await admin.GetVouchersAsync(Day, Day, purpose: VoucherPurpose.ManagementWithdrawal);
        Assert.Equal(new[] { now.Id, old.Id, wrong.Id }.Order(), listed.Select(v => v.Id).Order());
        Assert.Equal(VoucherPurpose.OtherPayment, (await admin.GetVoucherAsync(old.Id)).Purpose);
        await admin.CancelVoucherAsync(old.Id, new CancelRequest("Not taken"));
        await ShowsAsync(50m);
        Assert.Equal(Both(-90m, 0m), await HeldAsync(admin, MainBox));
    });

    // 3. A salary below zero is carried over

    private static Task AdjustAsync(GymApiClient admin, int staff, int year, int month, decimal net)
    {
        return admin.CreatePayAdjustmentAsync(new SavePayAdjustmentRequest(
            staff, year, month, net > 0 ? PayAdjustmentKind.Bonus : PayAdjustmentKind.Deduction, Math.Abs(net), "Typed"));
    }

    /// <summary>Hired on 1 September, so the payroll of September has a line for the person.</summary>
    private static async Task<StaffDto> HiredInSeptemberAsync(ApiFactory gym, StaffRole role)
    {
        gym.Time.SetToday(new DateOnly(2027, 9, 1));
        var (_, staff) = await gym.StaffAsync(role);
        gym.Time.SetToday(Day);
        return staff;
    }

    private static async Task<CurrencyAmounts> OwesAsync(GymApiClient admin, int staff) =>
        (await admin.GetDebtorsAsync(includeSettled: true)).SingleOrDefault(d => d.StaffId == staff)?.Balance ?? CurrencyAmounts.Zero;

    /// <summary>
    /// October: pay 100, deductions 150, net −50. He gets nothing and owes 50: Dr debtor 50 / Cr salaries 50, cash 0.
    /// November: pay 100. Dr salaries 100 / Cr debtor 50 / Cr cash 50. Two months: salaries −50 + 100 = 50 = the cash paid; he owes 0.
    /// In dollars, and in pounds with 10,000 times the amounts.
    /// </summary>
    [Theory]
    [InlineData(Currency.Usd, 1)]
    [InlineData(Currency.Syp, 10_000)]
    public Task A_salary_below_zero_is_owed_and_taken_from_the_next_one(Currency currency, int times) => InNewGymAsync(async (gym, admin) =>
    {
        if (currency == Currency.Syp)
        {
            await admin.ChangeInputCurrencyAsync(new ChangeCurrencyRequest(Currency.Syp, 10_000m));
        }

        CurrencyAmounts Money(decimal amount) => CurrencyAmounts.Of(currency, amount * times);
        var (_, staff) = await gym.StaffAsync(StaffRole.Cashier);
        await AdjustAsync(admin, staff.Id, 2027, 10, 100m * times);
        await AdjustAsync(admin, staff.Id, 2027, 10, -150m * times);
        var draft = await admin.GetPayrollAsync(2027, 10);
        var line = draft.Lines.Single(l => l.StaffId == staff.Id);
        Assert.Equal((-50m * times, 0m, 50m * times, 0m), (line.Net, line.DebtDeduction, line.CarriedOver, line.ToPay));
        Assert.Equal((-50m * times, 0m, 50m * times), (draft.TotalNet, draft.TotalToPay, draft.TotalCarriedOver));
        Assert.Equal(50m * times, (await admin.GetPayslipAsync(2027, 10, staff.Id)).Line.CarriedOver);
        Assert.Equal(CurrencyAmounts.Zero, await OwesAsync(admin, staff.Id)); // a draft books nothing

        var october = new DateOnly(2027, 11, 1);
        gym.Time.SetToday(october);
        var paid = await admin.PayPayrollAsync(2027, 10, new PayPayrollRequest(CashBoxId: MainBox));

        // The whole run is below zero: the cost is −50, no money moved.
        Assert.Equal((-50m * times, 0m, 50m * times), (paid.TotalNet, paid.TotalToPay, paid.TotalCarriedOver));
        Assert.Equal(CurrencyAmounts.Zero, await HeldAsync(admin, MainBox));
        Assert.Empty((await admin.GetCashBoxStatementAsync(MainBox, october, october)).Movements);
        Assert.Equal(Money(50m), await OwesAsync(admin, staff.Id));
        var owed = Assert.Single((await admin.GetDebtorStatementAsync(staff.Id, null, october, october)).Entries);
        Assert.Equal((AccountEntryKind.PayrollCarriedOver, currency, 50m * times, "10/2027"), (owed.Kind, owed.Currency, owed.Amount, owed.Note));
        Assert.Equal(paid.RunId, (int?)owed.DocumentId);
        var report = await admin.GetProfitReportAsync(october, october);
        Assert.Equal((-50m * times, 50m * times), (report.Expenses, report.Profit));
        Assert.Equal(report.Profit, (await admin.GetSectionProfitAsync(october, october)).Profit);

        // November takes it; the manager could take less.
        await AdjustAsync(admin, staff.Id, 2027, 11, 100m * times);
        line = (await admin.SetPayrollDebtAsync(2027, 11, staff.Id, new SetPayrollDebtRequest(20m * times))).Lines.Single(l => l.StaffId == staff.Id);
        Assert.Equal((Money(50m), 20m * times, 80m * times), (line.Debt!, line.DebtDeduction, line.ToPay));
        line = (await admin.SetPayrollDebtAsync(2027, 11, staff.Id, new SetPayrollDebtRequest(null))).Lines.Single(l => l.StaffId == staff.Id);
        Assert.Equal((100m * times, 50m * times, 0m, 50m * times), (line.Net, line.DebtDeduction, line.CarriedOver, line.ToPay));
        var november = new DateOnly(2027, 12, 1);
        gym.Time.SetToday(november);
        await admin.PayPayrollAsync(2027, 11, new PayPayrollRequest(CashBoxId: MainBox));

        Assert.Equal(-100m * times, (await admin.GetProfitReportAsync(november, november)).Profit);
        Assert.Equal((-50m * times, Money(-50m)), ((await admin.GetProfitReportAsync(october, november)).Profit, await HeldAsync(admin, MainBox)));
        Assert.Equal(CurrencyAmounts.Zero, await OwesAsync(admin, staff.Id));
    });

    // 4. A paid payroll is cancelled

    /// <summary>
    /// One earned 500 and owes 60 (an advance from the box), the other one is at −100. Paid: Dr salaries 400, Dr debtor 100 / Cr
    /// debtor 60, Cr cash 440. Cancelled: exactly the opposite. The second one's deduction is then 30: paid again with salaries 470,
    /// debtor 30 / debtor 60, cash 440.
    /// </summary>
    [Theory]
    [InlineData(Currency.Usd, 1)]
    [InlineData(Currency.Syp, 10_000)]
    public Task A_cancelled_payroll_leaves_nothing_and_can_be_changed_and_paid_again(Currency currency, int times) => InNewGymAsync(async (gym, admin) =>
    {
        if (currency == Currency.Syp)
        {
            await admin.ChangeInputCurrencyAsync(new ChangeCurrencyRequest(Currency.Syp, 10_000m));
        }

        CurrencyAmounts Money(decimal amount) => CurrencyAmounts.Of(currency, amount * times);
        var (one, two) = (await HiredInSeptemberAsync(gym, StaffRole.Reception), await HiredInSeptemberAsync(gym, StaffRole.Cashier));
        await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.StaffAdvance, MainBox, currency, 60m * times, StaffId: one.Id));
        await AdjustAsync(admin, one.Id, 2027, 9, 500m * times);
        await AdjustAsync(admin, two.Id, 2027, 9, -100m * times);

        async Task StandsAsync(decimal cost, decimal cash, decimal oneOwes, decimal twoOwes)
        {
            Assert.Equal(-cost * times, (await admin.GetProfitReportAsync(Day, gym.Today)).Profit);
            Assert.Equal(-cost * times, (await admin.GetSectionProfitAsync(Day, gym.Today)).Profit);
            Assert.Equal(Money(-60m - cash), await HeldAsync(admin, MainBox));
            Assert.Equal((Money(oneOwes), Money(twoOwes)), (await OwesAsync(admin, one.Id), await OwesAsync(admin, two.Id)));
        }

        await StandsAsync(0m, 0m, 60m, 0m);
        gym.Time.Advance(TimeSpan.FromMinutes(5));
        var paid = await admin.PayPayrollAsync(2027, 9, new PayPayrollRequest(CashBoxId: MainBox));
        await StandsAsync(400m, 440m, 0m, 100m);
        Assert.Equal("payroll_paid", await CodeAsync(() => AdjustAsync(admin, two.Id, 2027, 9, 70m)));

        gym.Time.SetToday(Day.AddDays(2));
        var result = await admin.CancelPayrollAsync(2027, 9, new CancelPayrollRequest("The deduction was wrong", paid.RunId));

        await StandsAsync(0m, 0m, 60m, 0m);
        Assert.Equal((PayrollStatus.Draft, (int?)null, (long?)null), (result.Item.Status, result.Item.RunId, result.Item.ExpenseId));
        var kept = Assert.Single(result.Item.Cancelled!);
        Assert.Equal((paid.RunId ?? 0, Day, currency), (kept.RunId, kept.PaidOn, kept.Currency));
        Assert.Equal((400m * times, 440m * times, 60m * times, 100m * times), (kept.TotalNet, kept.PaidOut, kept.DebtDeductions, kept.CarriedOver));
        Assert.Equal(("The deduction was wrong", paid.PaidBy, gym.Today), (kept.Cancelled.Reason, kept.Cancelled.By, DateOnly.FromDateTime(kept.Cancelled.At)));
        Assert.DoesNotContain(await admin.GetExpensesAsync(Day, gym.Today), x => x.IsFromPayroll);
        Assert.Equal(PayrollStatus.Draft, (await admin.GetPayrollsAsync()).Single(p => (p.Year, p.Month) == (2027, 9)).Status);

        // Both sides are on the box and on the accounts, the opposite one today with the reason.
        var cash = (await admin.GetCashBoxStatementAsync(MainBox, Day, gym.Today)).Movements.Where(m => m.Type == CashMovementType.Payroll).ToList();
        Assert.Equal(new[] { (Day, -440m * times), (gym.Today, 440m * times) }, cash.Select(m => (m.Day, m.Amount)));
        Assert.Equal((cash[0].Id, "The deduction was wrong"), (cash[1].ReversesId ?? 0, cash[1].Note));
        Assert.Equal(
            new[] { (AccountEntryKind.PayrollCarriedOver, 100m * times), (AccountEntryKind.PayrollCarriedOver, -100m * times) },
            (await admin.GetDebtorStatementAsync(two.Id, null, Day, gym.Today)).Entries.Select(e => (e.Kind, e.Amount)));
        Assert.Equal(
            new[] { (AccountEntryKind.Advance, 60m * times), (AccountEntryKind.PayrollDeduction, -60m * times), (AccountEntryKind.PayrollDeduction, 60m * times) },
            (await admin.GetDebtorStatementAsync(one.Id, null, Day, gym.Today)).Entries.Select(e => (e.Kind, e.Amount)));

        await AdjustAsync(admin, two.Id, 2027, 9, 70m * times);
        gym.Time.Advance(TimeSpan.FromMinutes(5));
        var again = await admin.PayPayrollAsync(2027, 9, new PayPayrollRequest(CashBoxId: MainBox));
        await StandsAsync(470m, 440m, 0m, 30m);
        Assert.NotEqual(paid.RunId, again.RunId);
        Assert.Equal(paid.RunId, Assert.Single(again.Cancelled!).RunId);
        Assert.Equal("already_cancelled", await CodeAsync(() => admin.CancelPayrollAsync(2027, 9, new CancelPayrollRequest("Again", paid.RunId)))); // the old window
        await StandsAsync(470m, 440m, 0m, 30m);
        await admin.CancelPayrollAsync(2027, 9, new CancelPayrollRequest("Again"));
        await StandsAsync(0m, 0m, 60m, 0m);
    });

    /// <summary>
    /// September −50 is carried over and October (100) took it: cost 50, cash 50, he owes 0. September is cancelled: he was never at
    /// −50, so the gym took 50 too much: a credit of 50, and the answer says so. September paid again with −50 settles it; with +20
    /// instead he gets the 20 and keeps the credit of 50.
    /// </summary>
    [Theory]
    [InlineData(-50, 0, 50, 50)]
    [InlineData(20, -50, 120, 70)]
    public Task A_carried_debt_that_a_later_payroll_took_becomes_a_credit(int again, int owes, int cost, int cash) => InNewGymAsync(async (gym, admin) =>
    {
        var staff = await HiredInSeptemberAsync(gym, StaffRole.Cashier);
        await AdjustAsync(admin, staff.Id, 2027, 9, -50m);
        await AdjustAsync(admin, staff.Id, 2027, 10, 100m);
        await admin.PayPayrollAsync(2027, 9, new PayPayrollRequest(CashBoxId: MainBox));
        gym.Time.Advance(TimeSpan.FromMinutes(5));
        await admin.PayPayrollAsync(2027, 10, new PayPayrollRequest(CashBoxId: MainBox));
        Assert.Equal((Usd(-50m), CurrencyAmounts.Zero), (await HeldAsync(admin, MainBox), await OwesAsync(admin, staff.Id)));

        gym.Time.Advance(TimeSpan.FromMinutes(5));
        var result = await admin.CancelPayrollAsync(2027, 9, new CancelPayrollRequest("Wrong deduction"));

        var warning = Assert.Single(result.Warnings, w => w.Kind == AccountingWarningKind.CarriedDebtSettled);
        Assert.Equal((staff.FullName, 50m, Currency.Usd, staff.Id), (warning.NameEn, warning.Value, warning.Currency ?? default, warning.Id ?? 0));
        Assert.Equal((Usd(-50m), Usd(-50m)), (await HeldAsync(admin, MainBox), await OwesAsync(admin, staff.Id)));
        Assert.Equal(-100m, (await admin.GetProfitReportAsync(Day, Day)).Profit); // cash 50 + the credit of 50
        if (again > 0)
        {
            await AdjustAsync(admin, staff.Id, 2027, 9, 50m + again);
        }

        gym.Time.Advance(TimeSpan.FromMinutes(5));
        await admin.PayPayrollAsync(2027, 9, new PayPayrollRequest(CashBoxId: MainBox));
        Assert.Equal((Usd(-cash), Usd(owes), (decimal)-cost), (await HeldAsync(admin, MainBox), await OwesAsync(admin, staff.Id), (await admin.GetProfitReportAsync(Day, Day)).Profit));
    });

    /// <summary>Twice, by two people at the same time, without a reason, a month that is not paid: 100 come back once.</summary>
    [Fact]
    public Task A_payroll_is_cancelled_once() => InNewGymAsync(async (gym, admin) =>
    {
        var staff = await HiredInSeptemberAsync(gym, StaffRole.Cashier);
        await AdjustAsync(admin, staff.Id, 2027, 9, 100m);
        Assert.Equal("payroll_not_paid", await CodeAsync(() => admin.CancelPayrollAsync(2027, 9, new CancelPayrollRequest("Wrong"))));
        await admin.PayPayrollAsync(2027, 9, new PayPayrollRequest(CashBoxId: MainBox));
        gym.Time.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal("reason_required", await CodeAsync(() => admin.CancelPayrollAsync(2027, 9, new CancelPayrollRequest(" "))));
        Assert.Equal(Usd(-100m), await HeldAsync(admin, MainBox));
        var (cashier, _) = await gym.StaffAsync(StaffRole.Cashier);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await Assert.ThrowsAsync<GymApiException>(() => cashier.CancelPayrollAsync(2027, 9, new CancelPayrollRequest("Mine")))).StatusCode);

        var second = await gym.AdminAsync();
        var codes = await Task.WhenAll(Enumerable.Range(0, 6).Select(async i =>
        {
            try
            {
                await (i % 2 == 0 ? admin : second).CancelPayrollAsync(2027, 9, new CancelPayrollRequest("Wrong " + i));
                return "ok";
            }
            catch (GymApiException e)
            {
                return e.Code;
            }
        }));

        Assert.Equal(1, codes.Count(c => c == "ok"));
        Assert.Equal(5, codes.Count(c => c == "already_cancelled"));
        Assert.Equal(CurrencyAmounts.Zero, await HeldAsync(admin, MainBox));
        Assert.Equal(0m, (await admin.GetProfitReportAsync(Day, Day)).Profit);
        Assert.Single((await admin.GetPayrollAsync(2027, 9)).Cancelled!);
    });

    /// <summary>
    /// 100 paid from a box with nothing, then the management takes 30: −130. Cancelled, the 100 are back: −30, still below zero, so
    /// the answer warns. In a closed month nothing is cancelled; opened again it is.
    /// </summary>
    [Fact]
    public Task The_money_comes_back_into_a_box_that_was_emptied_unless_the_month_is_closed() => InNewGymAsync(async (gym, admin) =>
    {
        var staff = await HiredInSeptemberAsync(gym, StaffRole.Cashier);
        await AdjustAsync(admin, staff.Id, 2027, 9, 100m);
        await admin.PayPayrollAsync(2027, 9, new PayPayrollRequest(CashBoxId: MainBox));
        await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.ManagementWithdrawal, MainBox, Currency.Usd, 30m));
        gym.Time.SetToday(new DateOnly(2027, 11, 2));
        await admin.CloseMonthAsync(2027, 10, new MonthCloseRequest());

        Assert.Equal("month_closed", await CodeAsync(() => admin.CancelPayrollAsync(2027, 9, new CancelPayrollRequest("Wrong"))));
        Assert.Equal((Usd(-130m), PayrollStatus.Paid), (await HeldAsync(admin, MainBox), (await admin.GetPayrollAsync(2027, 9)).Status));

        await admin.ReopenMonthAsync(2027, 10, new MonthCloseRequest());
        var result = await admin.CancelPayrollAsync(2027, 9, new CancelPayrollRequest("Wrong"));
        var warning = Assert.Single(result.Warnings);
        Assert.Equal((AccountingWarningKind.BoxBelowZero, -30m), (warning.Kind, warning.Value));
        Assert.Equal(Usd(-30m), await HeldAsync(admin, MainBox));
        Assert.Equal((-100m, 100m), (
            (await admin.GetCashBoxStatementAsync(MainBox, Day, Day)).Movements.Single(m => m.Type == CashMovementType.Payroll).Amount,
            (await admin.GetCashBoxStatementAsync(MainBox, gym.Today, gym.Today)).Movements.Single(m => m.Type == CashMovementType.Payroll).Amount));
    });

    /// <summary>
    /// 208 a month for 208 hours: a penalty of one day of 8 hours is 8, and stays 8 when it is paid. The payment is cancelled and
    /// the salary corrected to 416: the same day is 16 in the draft.
    /// </summary>
    [Fact]
    public Task A_deduction_by_days_is_worked_out_again_after_the_cancel() => InNewGymAsync(async (gym, admin) =>
    {
        gym.Time.SetToday(new DateOnly(2027, 10, 1));
        var supervisor = (await admin.GetPositionsAsync()).Single(p => p.Code == PositionCodes.Supervisor);
        var position = supervisor.Id;
        var hours = (await admin.GetWorkShiftsAsync()).First(s => s.Group == supervisor.ShiftGroup);
        var staff = await admin.CreateStaffAsync(new CreateStaffRequest("Days", StaffType.Other, PositionId: position));
        await admin.UpdateEmploymentAsync(staff.Id, new UpdateEmploymentRequest(position, hours.Id, DayOfWeek.Friday, null, HiredOn: new DateOnly(2026, 1, 1)));
        await admin.SetPositionTermsAsync(position, new SetPositionTermsRequest(new DateOnly(2027, 10, 1), 208m, 208));
        gym.Time.SetToday(new DateOnly(2027, 10, 20));
        await admin.CreatePenaltyAsync(new CreatePenaltyRequest(staff.Id, PenaltyStep.Deduction, new DateOnly(2027, 10, 12), "Absent", DeductionDays: 1m));
        async Task<decimal> PenaltyAsync() => (await admin.GetPayrollAsync(2027, 10)).Lines.Single(l => l.StaffId == staff.Id).PenaltyDeductions;
        var before = await PenaltyAsync();
        await admin.PayPayrollAsync(2027, 10, new PayPayrollRequest());
        Assert.Equal((8m, 8m), (before, await PenaltyAsync()));
        var terms = new SetPositionTermsRequest(new DateOnly(2027, 10, 1), 416m, 208);
        Assert.Equal("payroll_paid", await CodeAsync(() => admin.SetPositionTermsAsync(position, terms)));

        await admin.CancelPayrollAsync(2027, 10, new CancelPayrollRequest("The salary was wrong"));

        Assert.Equal(8m, await PenaltyAsync());
        await admin.SetPositionTermsAsync(position, terms);
        Assert.Equal(16m, await PenaltyAsync());
        Assert.Equal(16m, (await admin.GetPenaltiesAsync(staff.Id)).Single().DeductionValue);
    });
}
