using Gym.Client;

namespace Gym.IntegrationTests.Api;

/// <summary>
/// Worked examples of an accounting audit: every figure is computed by hand from the principles (each amount counts once, a
/// reversal cancels exactly, a count is the truth, the same money has one value), not from the code. Own days per test.
/// </summary>
public sealed class AccountingProofTests(ApiFactory fx) : IClassFixture<ApiFactory>
{
    private const int Main = 1;

    private static CurrencyAmounts Usd(decimal amount) => new(amount);

    private static string Unique(string name) => name + " " + Guid.NewGuid().ToString("N")[..6];

    private static async Task<string?> CodeAsync(Func<Task> call) => (await Assert.ThrowsAsync<GymApiException>(call)).Code;

    private static async Task<int> BoxAsync(GymApiClient admin) =>
        (await admin.CreateCashBoxAsync(new SaveCashBoxRequest(Unique("Box"), "صندوق", SectionId: AccountingIds.CafeteriaSection))).Id;

    private static async Task<CurrencyAmounts> HeldAsync(GymApiClient admin, int box) => (await admin.GetCashBoxesAsync()).Single(b => b.Id == box).Balance;

    private static async Task<int> SupplierAsync(GymApiClient admin) => (await admin.CreateSupplierAsync(new SaveSupplierRequest(Unique("Supplier")))).Id;

    private static async Task<CurrencyAmounts> OwedAsync(GymApiClient admin, int supplier) => (await admin.GetSuppliersAsync()).Single(s => s.Id == supplier).Balance;

    private static async Task<ProductDto> ItemAsync(GymApiClient admin, decimal price = 5m, ProductUnit unit = ProductUnit.Kilogram) =>
        await admin.CreateProductAsync(new SaveProductRequest(Unique("Item"), "صنف", (await admin.GetCategoriesAsync())[0].Id, price, Unit: unit));

    private void Later(int minutes = 5) => fx.Time.Advance(TimeSpan.FromMinutes(minutes));

    private void On(DateOnly day) => fx.Time.SetToday(day);

    /// <summary>A gym of its own (a rate or a currency switch changes everything in it).</summary>
    private static async Task InNewGymAsync(Func<ApiFactory, GymApiClient, Task> test)
    {
        var gym = new ApiFactory();
        try
        {
            await gym.InitializeAsync();
            await test(gym, await gym.AdminAsync());
        }
        finally
        {
            await ((IAsyncLifetime)gym).DisposeAsync();
        }
    }

    // Payroll

    /// <summary>
    /// Net 500 and net −100: the second one gets nothing and owes the 100 (debtor 100 against salaries 100), so the month cost
    /// 400. Cost = cash out + debts settled − debts made: 440 + 60 − 100.
    /// </summary>
    [Fact]
    public async Task A_net_below_zero_is_owed_to_the_gym_and_lowers_the_salary_cost()
    {
        var day = new DateOnly(2026, 8, 10);
        On(day);
        try
        {
            var admin = await fx.AdminAsync();
            var (_, one) = await fx.StaffAsync(StaffRole.Reception);
            var (_, two) = await fx.StaffAsync(StaffRole.Reception);
            await admin.SetStaffSectionAsync(one.Id, new SetStaffSectionRequest(AccountingIds.ReceptionSection));
            await admin.SetStaffSectionAsync(two.Id, new SetStaffSectionRequest(AccountingIds.BarSection));
            var box = await BoxAsync(admin);
            await admin.CreatePayAdjustmentAsync(new SavePayAdjustmentRequest(one.Id, 2026, 8, PayAdjustmentKind.Bonus, 500m, "Net of 500"));
            await admin.CreatePayAdjustmentAsync(new SavePayAdjustmentRequest(two.Id, 2026, 8, PayAdjustmentKind.Deduction, 100m, "Net of -100"));
            await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.StaffAdvance, box, Currency.Usd, 60m, StaffId: one.Id));
            var draft = await admin.GetPayrollAsync(2026, 8);
            Assert.Equal((500m, -100m), (draft.Lines.Single(l => l.StaffId == one.Id).Net, draft.Lines.Single(l => l.StaffId == two.Id).Net));
            Assert.All(draft.Lines.Where(l => l.StaffId != one.Id && l.StaffId != two.Id), l => Assert.Equal(0m, l.Net));

            var paid = await admin.PayPayrollAsync(2026, 8, new PayPayrollRequest(CashBoxId: box));

            Assert.Equal(-60m - 440m, (await HeldAsync(admin, box)).Usd); // the advance, then the rest
            Assert.Equal(400m, Assert.Single(await admin.GetExpensesAsync(day, day), x => x.Id == paid.ExpenseId).Amount);
            Assert.Equal((400m, 440m, 60m, 100m), (paid.TotalNet, paid.TotalToPay, paid.TotalDebtDeductions, paid.TotalCarriedOver));
            Assert.Equal(Usd(100m), Assert.Single(await admin.GetDebtorsAsync(), d => d.StaffId == two.Id).Balance);
            Assert.Equal(-400m, (await admin.GetProfitReportAsync(day, day)).Profit);
            var sections = await admin.GetSectionProfitAsync(day, day);
            Assert.Equal((500m, -100m, 0m), (
                sections.Sections.Single(s => s.SectionId == AccountingIds.ReceptionSection).Salaries,
                sections.Sections.Single(s => s.SectionId == AccountingIds.BarSection).Salaries,
                sections.Sections.Single(s => s.SectionId is null).Salaries));
        }
        finally
        {
            fx.Time.Set(TestTimeProvider.DefaultStart);
        }
    }

    // Purchases

    /// <summary>1,300,000 pounds at 13,000 cost 100 dollars. All of it given back when the dollar is at 26,000 costs nothing: not 100 − 50.</summary>
    [Fact]
    public async Task Everything_given_back_to_a_supplier_leaves_no_cost_whatever_the_rate_is_then()
    {
        var day = new DateOnly(2027, 4, 1);
        On(day);
        var admin = await fx.AdminAsync();
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(13_000m));
        var (item, supplier) = (await ItemAsync(admin), await SupplierAsync(admin));
        var bill = (await admin.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(supplier, Currency.Syp, Main, [new(item.Id, 10m, 130_000m)], day))).Item;
        Assert.Equal(-100m, (await admin.GetProfitReportAsync(day, day)).Profit);

        On(day.AddDays(2));
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(26_000m));
        await admin.CreatePurchaseReturnAsync(new CreatePurchaseReturnRequest(supplier, Currency.Syp, Main, [new(item.Id, 4m, 130_000m)], bill.Id));
        Assert.Equal(40m, (await admin.GetProfitReportAsync(fx.Today, fx.Today)).Profit);
        await admin.CreatePurchaseReturnAsync(new CreatePurchaseReturnRequest(supplier, Currency.Syp, Main, [new(item.Id, 6m, 130_000m)], bill.Id));

        Assert.Equal(CurrencyAmounts.Zero, await OwedAsync(admin, supplier));
        Assert.Equal(0m, (await admin.GetProfitReportAsync(day, fx.Today)).Purchases);
        Assert.Equal(0m, (await admin.GetPurchasesReportAsync(day, fx.Today)).Total);
    }

    /// <summary>100 kg at 0.4255 are 42.55. Given back in ten times 10 kg (4.255 each) they are 42.55 again, not 10 × 4.26 = 42.60.</summary>
    [Fact]
    public async Task A_bill_given_back_in_parts_is_worth_what_was_billed_to_the_cent()
    {
        On(new DateOnly(2027, 4, 5));
        var admin = await fx.AdminAsync();
        var (item, supplier) = (await ItemAsync(admin), await SupplierAsync(admin));
        var bill = (await admin.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(supplier, Currency.Usd, Main, [new(item.Id, 100m, 0.4255m)]))).Item;
        Assert.Equal(42.55m, bill.Total);

        for (var part = 1; part <= 10; part++)
        {
            await admin.CreatePurchaseReturnAsync(new CreatePurchaseReturnRequest(supplier, Currency.Usd, Main, [new(item.Id, 10m, 0.4255m)], bill.Id));
        }

        Assert.Equal((42.55m, 0m), ((await admin.GetPurchaseAsync(bill.Id)).Summary.Returned, (await admin.GetPurchaseAsync(bill.Id)).Remaining));
        Assert.Equal(CurrencyAmounts.Zero, await OwedAsync(admin, supplier));
    }

    /// <summary>Two items of 1,000 pounds at 13,000 are 2,000 / 13,000 = 0.15 dollars together: the items must not say 0.08 + 0.08.</summary>
    [Fact]
    public async Task The_items_of_the_purchases_report_add_up_to_its_total()
    {
        var day = new DateOnly(2027, 4, 9);
        On(day);
        var admin = await fx.AdminAsync();
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(13_000m));
        var (one, two) = (await ItemAsync(admin), await ItemAsync(admin));
        await admin.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(await SupplierAsync(admin), Currency.Syp, Main, [new(one.Id, 1m, 1_000m), new(two.Id, 1m, 1_000m)], day));

        var report = await admin.GetPurchasesReportAsync(day, day);
        Assert.Equal((0.15m, 0.15m), (report.Total, report.ByItem.Sum(i => i.Total)));
    }

    // Refunds

    /// <summary>
    /// A membership of 20 dollars paid with 230,000 pounds at 11,500. All 230,000 given back when the dollar is at 23,000:
    /// the gym earned nothing, not 20 − 10.
    /// </summary>
    [Fact]
    public Task A_membership_given_back_in_full_earned_nothing_whatever_the_rate_is_then() => InNewGymAsync(async (gym, admin) =>
    {
        var day = new DateOnly(2027, 4, 13);
        gym.Time.SetToday(day);
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(11_500m));
        var plan = await admin.CreatePlanAsync(new SavePlanRequest(17, 20m));
        var box = await BoxAsync(admin);
        var member = await admin.NewMemberAsync(planMonths: null);
        var payment = await admin.RenewMemberAsync(member.Id, plan.Id, new PaymentRequest(Currency.Syp, CashBoxId: box));
        Assert.Equal((20m, 230_000m), (payment.PricePaid, payment.PaidAmount));

        gym.Time.SetToday(day.AddDays(1));
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(23_000m));
        await admin.RefundSubscriptionAsync(payment.Id, new RefundSubscriptionRequest("Travelling", 115_000m, Currency.Syp, box));
        Assert.Equal(-10m, (await admin.GetProfitReportAsync(gym.Today, gym.Today)).Subscriptions); // half of it
        await admin.RefundSubscriptionAsync(payment.Id, new RefundSubscriptionRequest("Travelling", 115_000m, Currency.Syp, box));

        Assert.Equal(CurrencyAmounts.Zero, await HeldAsync(admin, box));
        Assert.Equal((0m, 0m), ((await admin.GetProfitReportAsync(day, gym.Today)).Subscriptions, (await admin.GetProfitReportAsync(day, gym.Today)).Profit));
        Assert.Equal(-20m, (await admin.GetDashboardAsync()).RevenueSubscriptions);

        // Given back in the other currency there is no such share: 5 dollars are 5 dollars.
        gym.Time.SetToday(day.AddDays(2));
        await admin.RefundSubscriptionAsync(payment.Id, new RefundSubscriptionRequest("Kindness", 5m, Currency.Usd, box));
        Assert.Equal(-5m, (await admin.GetProfitReportAsync(gym.Today, gym.Today)).Subscriptions);
    });

    /// <summary>1.25 + 1.25 dollars at 11,777 were paid with 29,443 pounds. Each item is worth 14,721.5: the lines of the refund must add up to what is given back.</summary>
    [Fact]
    public Task The_lines_of_a_refund_add_up_to_what_is_given_back() => InNewGymAsync(async (gym, admin) =>
    {
        gym.Time.SetToday(new DateOnly(2027, 4, 17));
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(11_777m));
        var box = await BoxAsync(admin);
        var (one, two) = (await admin.NewProductAsync(price: 1.25m, stock: 9), await admin.NewProductAsync(price: 1.25m, stock: 9));
        Task<ReceiptDto> SellAsync() => admin.CreateSaleAsync(new CreateSaleRequest("Till", [new(one.Id, 1), new(two.Id, 1)], Payment: new PaymentRequest(Currency.Syp, CashBoxId: box)));
        var (whole, parts) = (await SellAsync(), await SellAsync());
        Assert.Equal(29_443m, whole.PaidAmount);

        var all = (await admin.RefundSaleAsync(whole.Id, new RefundSaleRequest("Cold"))).Item;
        var first = (await admin.RefundSaleAsync(parts.Id, new RefundSaleRequest("Cold", [new(one.Id, 1)]))).Item;
        var last = (await admin.RefundSaleAsync(parts.Id, new RefundSaleRequest("Cold", [new(two.Id, 1)]))).Item;

        Assert.Equal((29_443m, 29_443m), (all.Amount, first.Amount + last.Amount));
        Assert.All(new[] { all, first, last }, r => Assert.Equal(r.Amount, r.Lines!.Sum(l => l.Amount)));
        Assert.Equal(CurrencyAmounts.Zero, await HeldAsync(admin, box));
    });

    // Boxes: what was counted is what the box held

    /// <summary>
    /// 50,000 typed by mistake as the opening balance of a box with 500,000. The shift counts 500,000 (+ 450,000). The opening is
    /// corrected: the box still holds the 500,000 that were counted, and there was no difference.
    /// </summary>
    [Fact]
    public async Task Correcting_the_opening_balance_after_a_count_does_not_change_what_was_counted()
    {
        var day = new DateOnly(2027, 4, 21);
        On(day);
        var admin = await fx.AdminAsync();
        var cashier = await fx.CashierAsync();
        var box = await BoxAsync(admin);
        await admin.SetOpeningBalanceAsync(box, new SetOpeningBalanceRequest(new CurrencyAmounts(0m, 50_000m)));
        Later();
        var shift = await cashier.OpenShiftAsync(new OpenShiftRequest("Till", Opening: new CurrencyAmounts(0m, 500_000m), CashBoxId: box));
        Later();
        await cashier.CloseShiftAsync(shift.Id, new CloseShiftRequest(Counted: new CurrencyAmounts(0m, 500_000m)));
        Later();

        On(day.AddDays(3));
        await admin.SetOpeningBalanceAsync(box, new SetOpeningBalanceRequest(new CurrencyAmounts(0m, 500_000m), day));
        Assert.Equal(500_000m, (await HeldAsync(admin, box)).Syp);
        var statement = await admin.GetCashBoxStatementAsync(box, day, fx.Today);
        Assert.Equal((500_000m, 0m), (statement.Closing.Syp, statement.Movements.Where(m => m.Type == CashMovementType.CountDifference).Sum(m => m.Amount)));
        Assert.Equal(500_000m, (await admin.GetCashBoxStatementAsync(box, day, day)).Closing.Syp);

        // Corrected once more, and the next shift counts the same money: still no difference.
        await admin.SetOpeningBalanceAsync(box, new SetOpeningBalanceRequest(new CurrencyAmounts(0m, 480_000m), day));
        Assert.Equal(500_000m, (await HeldAsync(admin, box)).Syp);
        Later();
        var next = await cashier.OpenShiftAsync(new OpenShiftRequest("Till", Opening: new CurrencyAmounts(0m, 500_000m), CashBoxId: box));
        Assert.True((await admin.GetShiftSummaryAsync(next.Id)).Cash!.OpeningDifference is null or { IsZero: true });
    }

    /// <summary>
    /// A box of 100 is emptied: 90 counted (10 missing) and taken. The shift then counts 0. The record is cancelled and the 90 are
    /// back: the box holds 90. The 10 are still missing: the later count did not find them either.
    /// </summary>
    [Fact]
    public async Task Cancelling_a_collection_after_a_later_count_brings_back_only_what_was_taken()
    {
        On(new DateOnly(2027, 4, 26));
        var admin = await fx.AdminAsync();
        var cashier = await fx.CashierAsync();
        var (box, target) = (await BoxAsync(admin), await BoxAsync(admin));
        var shift = await cashier.OpenShiftAsync(new OpenShiftRequest("Till", Opening: Usd(100m), CashBoxId: box));
        Later();
        var collection = (await admin.CreateCashCollectionAsync(new CreateCashCollectionRequest([new(box, Usd(90m), Usd(90m))], target))).Item;
        Later();
        var closed = await cashier.CloseShiftAsync(shift.Id, new CloseShiftRequest(Counted: CurrencyAmounts.Zero));
        Assert.Equal(CurrencyAmounts.Zero, closed.Cash!.Difference);
        Later();

        await admin.CancelCashCollectionAsync(collection.Id, new CancelRequest("Not taken after all"));

        Assert.Equal((90m, 0m), ((await HeldAsync(admin, box)).Usd, (await HeldAsync(admin, target)).Usd));
        Assert.Equal(CurrencyAmounts.Zero, (await admin.GetShiftSummaryAsync(shift.Id)).Cash!.Difference); // the closed shift's figures stay
    }

    /// <summary>
    /// The first count of a box finds 100 dollars and no pounds. Only then somebody types what it had before: 150 dollars and
    /// 5,000 pounds. The box still holds the 100 that were counted (50 and 5,000 were missing), after one count or after two.
    /// </summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    public async Task An_opening_balance_typed_after_the_first_count_leaves_what_was_counted(int times, bool whenEmptied)
    {
        var day = new DateOnly(2027, 5, 10 + (times * 2) + (whenEmptied ? 1 : 0));
        On(day);
        var admin = await fx.AdminAsync();
        var cashier = await fx.CashierAsync();
        var (box, target) = (await BoxAsync(admin), await BoxAsync(admin));
        CashCollectionDto? collection = null;
        ShiftDto? shift = null;
        for (var i = 0; i < times; i++)
        {
            if (whenEmptied)
            {
                var made = (await admin.CreateCashCollectionAsync(new CreateCashCollectionRequest([new(box, Usd(100m), CurrencyAmounts.Zero)], target))).Item;
                collection ??= made;
            }
            else if (shift is null)
            {
                shift = await cashier.OpenShiftAsync(new OpenShiftRequest("Till", Opening: Usd(100m), CashBoxId: box));
            }
            else
            {
                await cashier.CloseShiftAsync(shift.Id, new CloseShiftRequest(Counted: Usd(100m)));
            }

            Later();
        }

        foreach (var typed in new[] { new CurrencyAmounts(150m, 5_000m), new CurrencyAmounts(0m, 7_000m), new CurrencyAmounts(150m, 5_000m) })
        {
            await admin.SetOpeningBalanceAsync(box, new SetOpeningBalanceRequest(typed));
            Assert.Equal(Usd(100m), await HeldAsync(admin, box));
            var statement = await admin.GetCashBoxStatementAsync(box, day, day);
            CurrencyAmounts Of(CashMovementType type) => CurrencyAmounts.Sum(statement.Movements.Where(m => m.Type == type).Select(m => (m.Currency, m.Amount)));
            Assert.Equal((Usd(100m), typed, Usd(100m).Minus(typed)), (statement.Closing, Of(CashMovementType.OpeningBalance), Of(CashMovementType.CountDifference)));
            Later();
        }

        if (shift is not null)
        {
            var cash = (await admin.GetShiftSummaryAsync(shift.Id)).Cash!;
            Assert.Equal((Usd(100m), Usd(100m)), (cash.Opening, cash.Expected));
        }

        if (times == 1 && collection is not null)
        {
            // The only count is cancelled: nobody counted, so the box holds what was typed.
            await admin.CancelCashCollectionAsync(collection.Id, new CancelRequest("Another box"));
            Assert.Equal(new CurrencyAmounts(150m, 5_000m), await HeldAsync(admin, box));
        }
    }

    // Amounts

    [Fact]
    public async Task An_amount_that_rounds_to_nothing_is_refused()
    {
        On(new DateOnly(2027, 5, 1));
        var admin = await fx.AdminAsync();
        var (_, staff) = await fx.StaffAsync(StaffRole.Cashier);
        var category = (await admin.GetExpenseCategoriesAsync()).First(c => c.Code == ExpenseCategoryCodes.Other).Id;
        var box = await BoxAsync(admin);
        foreach (var (amount, currency) in new[] { (0.004m, Currency.Usd), (0.4m, Currency.Syp) })
        {
            Assert.Equal("invalid_amount", await CodeAsync(() => admin.CreateExpenseAsync(new SaveExpenseRequest(category, fx.Today, amount, Currency: currency, CashBoxId: box))));
        }

        Assert.Equal("invalid_amount", await CodeAsync(() => admin.CreatePayAdjustmentAsync(new SavePayAdjustmentRequest(staff.Id, 2027, 5, PayAdjustmentKind.Bonus, 0.004m, "Nothing"))));
    }

    /// <summary>
    /// Ten people pay from one box at once, and ten refunds of the same three pieces arrive together: each payment counts once,
    /// only three refunds can go through, and what was taken is given back once.
    /// </summary>
    [Fact]
    public async Task Work_done_at_the_same_time_is_counted_once_each()
    {
        On(new DateOnly(2027, 5, 5));
        var admin = await fx.AdminAsync();
        var box = await BoxAsync(admin);
        var item = await admin.NewProductAsync(price: 3.33m, stock: 9);
        var sale = await admin.CreateSaleAsync(new CreateSaleRequest("Till", [new(item.Id, 3)], Payment: new PaymentRequest(Currency.Usd, CashBoxId: box)));
        Assert.Equal(9.99m, (await HeldAsync(admin, box)).Usd);
        Later();

        await Task.WhenAll(Enumerable.Range(1, 10).Select(i => admin.CreateVoucherAsync(
            new CreateVoucherRequest(VoucherPurpose.ManagementDeposit, box, Currency.Usd, i, PartyName: "Partner"))));
        var refunded = 0;
        await Task.WhenAll(Enumerable.Range(1, 10).Select(async _ =>
        {
            try
            {
                await admin.RefundSaleAsync(sale.Id, new RefundSaleRequest("Cold", [new(item.Id, 1)]));
                Interlocked.Increment(ref refunded);
            }
            catch (GymApiException)
            {
                // refused: nothing left to refund
            }
        }));

        Assert.Equal((3, 55m), (refunded, (await HeldAsync(admin, box)).Usd));
        Assert.Equal(9.99m, (await admin.GetSaleRefundsAsync(sale.Id)).Sum(r => r.Amount));

        // The same document sent five times at once is one document.
        var request = new CreateVoucherRequest(VoucherPurpose.ManagementWithdrawal, box, Currency.Usd, 5m, PartyName: "Partner", RequestId: Guid.NewGuid());
        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => admin.CreateVoucherAsync(request)));
        Assert.Single(answers.Select(a => a.Item.Id).Distinct());
        Assert.Equal(50m, (await HeldAsync(admin, box)).Usd);
    }

    // The value of money on a day

    /// <summary>Two rates: 10,000 on the 10th, 20,000 on the 20th. 1,000,000 pounds spent on the 5th are worth the nearest one: 100 dollars, not 50.</summary>
    [Fact]
    public Task A_day_before_the_first_rate_uses_the_first_rate() => InNewGymAsync(async (gym, admin) =>
    {
        gym.Time.SetToday(new DateOnly(2027, 6, 10));
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(10_000m));
        gym.Time.SetToday(new DateOnly(2027, 6, 20));
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(20_000m));
        var category = (await admin.GetExpenseCategoriesAsync()).First(c => c.Code == ExpenseCategoryCodes.Rent).Id;
        foreach (var (day, worth) in new[] { (5, 100m), (10, 100m), (15, 100m), (20, 50m), (21, 50m) })
        {
            var date = new DateOnly(2027, 6, day);
            gym.Time.SetToday(new DateOnly(2027, 6, 25));
            await admin.CreateExpenseAsync(new SaveExpenseRequest(category, date, 1_000_000m, Currency: Currency.Syp));
            Assert.Equal(worth, (await admin.GetProfitReportAsync(date, date)).Expenses);
        }
    });

    /// <summary>
    /// Prices in pounds, and nobody enters a rate meanwhile (the last one is 11,500). Sold for 1,500,000, bought for 1,500,000,
    /// spent nothing. Then the prices go to dollars at 15,000: both are 100 dollars and the profit is 0, not 100 − 130.43.
    /// </summary>
    [Fact]
    public Task A_time_in_pounds_seen_in_dollars_gives_the_same_pounds_the_same_value() => InNewGymAsync(async (gym, admin) =>
    {
        var day = new DateOnly(2027, 9, 1);
        gym.Time.SetToday(day);
        await admin.ChangeInputCurrencyAsync(new ChangeCurrencyRequest(Currency.Syp, 11_500m));
        gym.Time.SetToday(day.AddDays(10));
        var item = await admin.NewProductAsync(price: 150_000m, stock: 20);
        await admin.CreateSaleAsync(new CreateSaleRequest("Till", [new(item.Id, 10)]));
        var supplier = await SupplierAsync(admin);
        var bill = (await admin.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(supplier, Currency.Syp, Main, [new(item.Id, 10m, 150_000m)]))).Item;
        Assert.Equal(0m, (await admin.GetProfitReportAsync(day, gym.Today)).Profit);

        gym.Time.SetToday(day.AddDays(20));
        await admin.ChangeInputCurrencyAsync(new ChangeCurrencyRequest(Currency.Usd, 15_000m));
        var profit = await admin.GetProfitReportAsync(day, gym.Today);
        Assert.Equal((Currency.Usd, 100m, 100m, 0m), (profit.Currency, profit.Cafeteria, profit.Purchases, profit.Profit));

        // Given back after the switch: the cost of the bill goes, all of it.
        gym.Time.Advance(TimeSpan.FromMinutes(5));
        await admin.CreatePurchaseReturnAsync(new CreatePurchaseReturnRequest(supplier, Currency.Syp, Main, [new(item.Id, 10m, 150_000m)], bill.Id));
        Assert.Equal(0m, (await admin.GetProfitReportAsync(day, gym.Today)).Purchases);
    });

    /// <summary>
    /// Prices in pounds from the 1st to the 20th, the last rate is 11,500, then dollars at 15,000. 1,500,000 pounds of the 5th are
    /// 100 dollars, whether they were entered on the 5th or on the 21st; 1,500,000 of the 21st are at that day's rate.
    /// </summary>
    [Fact]
    public Task An_amount_entered_later_for_a_day_with_prices_in_pounds_is_worth_the_same() => InNewGymAsync(async (gym, admin) =>
    {
        var (first, fifth) = (new DateOnly(2027, 9, 1), new DateOnly(2027, 9, 5));
        gym.Time.SetToday(first);
        await admin.ChangeInputCurrencyAsync(new ChangeCurrencyRequest(Currency.Syp, 11_500m));
        var (item, supplier) = (await ItemAsync(admin, 150_000m), await SupplierAsync(admin));
        var rent = (await admin.GetExpenseCategoriesAsync()).First(c => c.Code == ExpenseCategoryCodes.Rent).Id;
        async Task EnterAsync(DateOnly day)
        {
            await admin.CreateExpenseAsync(new SaveExpenseRequest(rent, day, 1_500_000m, Currency: Currency.Syp));
            await admin.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(supplier, Currency.Syp, Main, [new(item.Id, 10m, 150_000m)], day));
        }

        gym.Time.SetToday(fifth);
        await EnterAsync(fifth);
        gym.Time.SetToday(first.AddDays(19));
        await admin.ChangeInputCurrencyAsync(new ChangeCurrencyRequest(Currency.Usd, 15_000m));
        gym.Time.SetToday(first.AddDays(20));
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(20_000m));
        await EnterAsync(fifth);
        await EnterAsync(gym.Today);

        var (then, now) = (await admin.GetProfitReportAsync(fifth, fifth), await admin.GetProfitReportAsync(gym.Today, gym.Today));
        Assert.Equal((200m, 200m, 75m, 75m), (then.Expenses, then.Purchases, now.Expenses, now.Purchases));
        Assert.Equal((200m, 200m), ((await admin.GetPurchasesReportAsync(fifth, fifth)).Total, (await admin.GetSectionProfitAsync(fifth, fifth)).Sections.Single(s => s.SectionId is null).Expenses));
    });

    /// <summary>
    /// Goods for 1,500,000 pounds, bought while the prices were in pounds, cost 100 dollars once the prices are in dollars at
    /// 15,000. Moved to the bar after that, they take exactly these 100 along: nothing is left on General.
    /// </summary>
    [Fact]
    public Task Goods_bought_before_the_prices_went_to_dollars_take_their_whole_cost_along() => InNewGymAsync(async (gym, admin) =>
    {
        var day = new DateOnly(2027, 9, 1);
        gym.Time.SetToday(day);
        await admin.ChangeInputCurrencyAsync(new ChangeCurrencyRequest(Currency.Syp, 11_500m));
        var item = await ItemAsync(admin, 150_000m);
        gym.Time.SetToday(day.AddDays(4));
        await admin.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(await SupplierAsync(admin), Currency.Syp, Main, [new(item.Id, 10m, 150_000m)]));
        gym.Time.SetToday(day.AddDays(19));
        await admin.ChangeInputCurrencyAsync(new ChangeCurrencyRequest(Currency.Usd, 15_000m));
        gym.Time.Advance(TimeSpan.FromMinutes(5));
        await admin.CreateStockTransferAsync(new CreateStockTransferRequest(Main, AccountingIds.BarWarehouse, [new(item.Id, 6m)]));
        gym.Time.SetToday(day.AddDays(25));
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(30_000m));
        await admin.CreateStockTransferAsync(new CreateStockTransferRequest(Main, AccountingIds.BarWarehouse, [new(item.Id, 4m)]));

        var report = await admin.GetSectionProfitAsync(day, gym.Today);
        var (general, bar) = (report.Sections.Single(s => s.SectionId is null), report.Sections.Single(s => s.SectionId == AccountingIds.BarSection));
        Assert.Equal((100m, -100m, 0m, 100m, -100m), (general.Purchases, general.GoodsMoved, general.Profit, bar.GoodsMoved, bar.Profit));
    });

    /// <summary>
    /// 1.25 + 1.25 dollars at 11,777 were paid with 29,443 pounds. Then the prices go to pounds: the sale is worth those 29,443,
    /// so its two items are too (14,721.5 each: 14,722 and 14,721), on the sales report and in the shift.
    /// </summary>
    [Fact]
    public Task The_items_sold_add_up_to_the_sales_after_the_prices_went_to_pounds() => InNewGymAsync(async (gym, admin) =>
    {
        gym.Time.SetToday(new DateOnly(2027, 9, 1));
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(11_777m));
        var (one, two) = (await admin.NewProductAsync(price: 1.25m, stock: 9), await admin.NewProductAsync(price: 1.25m, stock: 9));
        var sale = await admin.CreateSaleAsync(new CreateSaleRequest("Till", [new(one.Id, 1), new(two.Id, 1)], Payment: new PaymentRequest(Currency.Syp)));
        Assert.Equal(29_443m, sale.PaidAmount);
        gym.Time.Advance(TimeSpan.FromMinutes(5));
        await admin.ChangeInputCurrencyAsync(new ChangeCurrencyRequest(Currency.Syp));

        var report = await admin.GetSalesReportAsync(gym.Today, gym.Today);
        Assert.Equal((29_443m, 29_443m), (report.Total, report.ByProduct.Sum(p => p.Total)));
        var shift = await admin.GetShiftSummaryAsync(sale.ShiftId!.Value);
        Assert.Equal((29_443m, 29_443m), (shift.SalesTotal, shift.Products.Sum(p => p.Total)));
    });

    /// <summary>
    /// The trainer pays 3 months at 30 dollars with 900,000 pounds (10,000). A third is given back when the dollar is at 20,000: 30 of
    /// the 90 dollars, not 15. It is private training on every report, no membership.
    /// </summary>
    [Fact]
    public Task Private_training_given_back_lowers_the_private_training() => InNewGymAsync(async (gym, admin) =>
    {
        var day = new DateOnly(2027, 9, 1);
        gym.Time.SetToday(day);
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(10_000m));
        await admin.UpdateSettingsAsync(await admin.GetSettingsAsync() with { PrivateTrainingMonthlyFee = 30m });
        var trainer = await admin.NewMemberAsync(planMonths: null, type: MemberType.PrivateTrainer);
        var payment = await admin.AddPrivateServiceAsync(trainer.Id, 3, new PaymentRequest(Currency.Syp, CashBoxId: AccountingIds.ReceptionBox));
        Assert.Equal((90m, 900_000m), (payment.PricePaid, payment.PaidAmount));
        gym.Time.SetToday(day.AddDays(1));
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(20_000m));
        await admin.RefundSubscriptionAsync(payment.Id, new RefundSubscriptionRequest("Ill", 300_000m, Currency.Syp, AccountingIds.ReceptionBox));

        var profit = await admin.GetProfitReportAsync(day, gym.Today);
        Assert.Equal((0m, 60m, 60m), (profit.Subscriptions, profit.PrivateTraining, profit.Profit));
        Assert.Equal((0m, -30m), ((await admin.GetDashboardAsync()).RevenueSubscriptions, (await admin.GetDashboardAsync()).RevenuePrivateTraining));
        var report = await admin.GetSubscriptionReportAsync(day, gym.Today);
        Assert.Equal((90m, 30m, 30m, 60m), (report.Total, report.Refunds, report.PrivateTrainingRefunds, report.NetTotal));
        Assert.Equal((gym.Today, 30m), report.RefundsByDay!.Select(d => (d.Date, d.Total)).Single());
        var reception = (await admin.GetSectionProfitAsync(day, gym.Today)).Sections.Single(s => s.SectionId == AccountingIds.ReceptionSection);
        Assert.Equal((0m, 60m), (reception.Subscriptions, reception.PrivateTraining));
    });

    /// <summary>
    /// Prices in pounds: earned 1,000,000 and 400,000, the second one with 500,000 to deduct. One owes 20 dollars (200,000 at 10,000).
    /// The month costs 900,000 (the 100,000 too much are owed); 800,000 leave the box. The month is closed, and the payslip keeps 10,000 when the rate is 20,000.
    /// </summary>
    [Fact]
    public Task A_payroll_and_a_closed_month_with_prices_in_pounds() => InNewGymAsync(async (gym, admin) =>
    {
        gym.Time.SetToday(new DateOnly(2027, 9, 20));
        await admin.ChangeInputCurrencyAsync(new ChangeCurrencyRequest(Currency.Syp, 10_000m));
        var ((_, one), (_, two)) = (await gym.StaffAsync(StaffRole.Reception), await gym.StaffAsync(StaffRole.Cashier));
        var box = await BoxAsync(admin);
        await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.StaffAdvance, box, Currency.Usd, 20m, StaffId: one.Id));
        await admin.CreatePayAdjustmentAsync(new SavePayAdjustmentRequest(one.Id, 2027, 9, PayAdjustmentKind.Bonus, 1_000_000m, "Worked"));
        await admin.CreatePayAdjustmentAsync(new SavePayAdjustmentRequest(two.Id, 2027, 9, PayAdjustmentKind.Bonus, 400_000m, "Worked"));
        await admin.CreatePayAdjustmentAsync(new SavePayAdjustmentRequest(two.Id, 2027, 9, PayAdjustmentKind.Deduction, 500_000m, "Broken"));

        var payDay = new DateOnly(2027, 10, 1);
        gym.Time.SetToday(payDay);
        await admin.PayPayrollAsync(2027, 9, new PayPayrollRequest(CashBoxId: box));
        await admin.CloseMonthAsync(2027, 9, new MonthCloseRequest());
        gym.Time.SetToday(payDay.AddDays(5));
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(20_000m));

        Assert.Equal(new CurrencyAmounts(-20m, -800_000m), await HeldAsync(admin, box));
        var debtor = Assert.Single(await admin.GetDebtorsAsync());
        Assert.Equal((two.Id, new CurrencyAmounts(0m, 100_000m)), (debtor.StaffId ?? 0, debtor.Balance));
        Assert.Equal((Currency.Syp, -900_000m), ((await admin.GetProfitReportAsync(payDay, payDay)).Currency, (await admin.GetProfitReportAsync(payDay, payDay)).Profit));
        var rent = (await admin.GetExpenseCategoriesAsync()).First(c => c.Code == ExpenseCategoryCodes.Rent).Id;
        Assert.Equal("month_closed", await CodeAsync(() => admin.CreateExpenseAsync(new SaveExpenseRequest(rent, new DateOnly(2027, 9, 30), 5_000m))));
        var slip = await admin.GetPayslipAsync(2027, 9, one.Id);
        Assert.Equal((PayrollStatus.Paid, Currency.Syp, 1_000_000m, 200_000m, 10_000m), (slip.Status, slip.Currency, slip.Line.Net, slip.Line.DebtDeduction, slip.ExchangeRate));
        Assert.Null((await admin.GetPayslipAsync(2027, 10, one.Id)).ExchangeRate); // not paid yet
    });

    /// <summary>
    /// Four items on one receipt, the dollar at 13,000: 4 × 0.50 + 2 × 3.25 + 3 × 1.75 + 1 × 2.20 = 2 + 6.50 + 5.25 + 2.20 = 15.95
    /// = 207,350 pounds. The second item given back: 6.50 = 84,500 pounds, so 9.45 = 122,850 stay. Then the rest: nothing stays.
    /// </summary>
    [Fact]
    public Task A_receipt_of_four_items_given_back_one_item_first_and_then_the_rest() => InNewGymAsync(async (gym, admin) =>
    {
        var day = new DateOnly(2027, 11, 3);
        gym.Time.SetToday(day);
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(13_000m));
        var box = await BoxAsync(admin);
        var items = new List<int>();
        foreach (var price in new[] { 0.50m, 3.25m, 1.75m, 2.20m })
        {
            items.Add((await admin.NewProductAsync(price: price, stock: 10)).Id);
        }

        async Task HoldsAsync(decimal pounds, decimal sold, decimal refunded, params decimal[] stock)
        {
            Assert.Equal(new CurrencyAmounts(0m, pounds), await HeldAsync(admin, box));
            var rows = (await admin.GetWarehouseStockAsync()).Rows;
            Assert.Equal(stock, items.Select(i => rows.Single(r => r.ProductId == i).QuantityIn(AccountingIds.CafeteriaWarehouse)));
            var sales = await admin.GetSalesReportAsync(day, day);
            Assert.Equal((sold, refunded, sold - refunded), (sales.Total, sales.Refunds, sales.NetTotal));
            var profit = await admin.GetProfitReportAsync(day, day);
            Assert.Equal((sold - refunded, sold - refunded), (profit.Cafeteria, profit.Profit));
        }

        await HoldsAsync(0m, 0m, 0m, 10m, 10m, 10m, 10m);
        var sale = await admin.CreateSaleAsync(new CreateSaleRequest(
            "Till", [new(items[0], 4), new(items[1], 2), new(items[2], 3), new(items[3], 1)], Payment: new PaymentRequest(Currency.Syp, CashBoxId: box)));
        Assert.Equal((15.95m, 207_350m), (sale.Total, sale.PaidAmount));
        await HoldsAsync(207_350m, 15.95m, 0m, 6m, 8m, 7m, 9m);

        var one = (await admin.RefundSaleAsync(sale.Id, new RefundSaleRequest("Not fresh", [new(items[1], 2)]))).Item;
        Assert.Equal(84_500m, one.Amount);
        await HoldsAsync(122_850m, 15.95m, 6.50m, 6m, 10m, 7m, 9m);

        var rest = (await admin.RefundSaleAsync(sale.Id, new RefundSaleRequest("Changed their mind"))).Item;
        Assert.Equal(122_850m, rest.Amount);
        await HoldsAsync(0m, 15.95m, 15.95m, 10m, 10m, 10m, 10m);
    });

    /// <summary>
    /// 100 kg at 10 = 1,000 dollars owed. 6,500,000 pounds at 13,000 pay 500, 7,500,000 at 15,000 pay the other 500: 14,000,000 left
    /// the box. The goods cost 1,000 all the way, also when the next bill has them at 12.
    /// </summary>
    [Fact]
    public Task A_dollar_bill_paid_in_pounds_at_two_rates_costs_what_was_billed() => InNewGymAsync(async (gym, admin) =>
    {
        var day = new DateOnly(2027, 11, 10);
        gym.Time.SetToday(day);
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(13_000m));
        var (box, item, supplier) = (await BoxAsync(admin), await ItemAsync(admin), await SupplierAsync(admin));
        var bill = (await admin.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(supplier, Currency.Usd, Main, [new(item.Id, 100m, 10m)], day))).Item.Id;

        async Task StandsAsync(decimal poundsOut, decimal owed)
        {
            Assert.Equal(new CurrencyAmounts(0m, -poundsOut), await HeldAsync(admin, box));
            var now = await admin.GetPurchaseAsync(bill);
            Assert.Equal((1_000m, 1_000m - owed, owed), (now.Total, now.Paid, now.Remaining));
            Assert.Equal((1_000m, -1_000m), ((await admin.GetProfitReportAsync(day, day)).Purchases, (await admin.GetProfitReportAsync(day, day)).Profit));
            Assert.Equal(1_000m, (await admin.GetPurchasesReportAsync(day, day)).Total);
        }

        Task PayAsync(decimal pounds) => admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.SupplierPayment, box, Currency.Syp, pounds, BillId: bill));

        await StandsAsync(0m, 1_000m);
        await PayAsync(6_500_000m);
        await StandsAsync(6_500_000m, 500m);
        Assert.Equal(Usd(500m), await OwedAsync(admin, supplier));

        gym.Time.SetToday(day.AddDays(5));
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(15_000m));
        await StandsAsync(6_500_000m, 500m); // the new rate alone changes nothing
        await PayAsync(7_500_000m);
        await StandsAsync(14_000_000m, 0m);
        Assert.Equal(CurrencyAmounts.Zero, await OwedAsync(admin, supplier));
        Assert.Equal((1_000m, -1_000m), ((await admin.GetProfitReportAsync(day, gym.Today)).Purchases, (await admin.GetProfitReportAsync(day, gym.Today)).Profit)); // paying is no cost

        gym.Time.SetToday(day.AddDays(8));
        await admin.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(supplier, Currency.Usd, Main, [new(item.Id, 1m, 12m)], gym.Today));
        await StandsAsync(14_000_000m, 0m);
        Assert.Equal(1_012m, (await admin.GetProfitReportAsync(day, gym.Today)).Purchases);
    });

    /// <summary>
    /// One small month by hand (dollars, the pound at 10,000). Sold: 2 × 12.50 cash, 1 × 12.50 for 125,000 pounds, 1 × 12.50 on
    /// account; one of the first two given back. Membership 30. Bought: 200 less 20 discount, a tenth given back. Rent 40.
    /// Partner takes 50, an advance of 25, 100 moved to the main box, the debt paid.
    /// </summary>
    [Fact]
    public Task A_small_month_adds_up_by_hand() => InNewGymAsync(async (gym, admin) =>
    {
        var day = new DateOnly(2027, 10, 4);
        gym.Time.SetToday(day);
        void Next() => gym.Time.Advance(TimeSpan.FromMinutes(5));
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(10_000m));
        var (_, staff) = await gym.StaffAsync(StaffRole.Cashier);
        var item = await admin.NewProductAsync(price: 12.50m, stock: 10);
        var plan = await admin.CreatePlanAsync(new SavePlanRequest(17, 30m));
        var (box, mainBox) = (AccountingIds.CafeteriaBox, AccountingIds.MainBox);
        await admin.SetOpeningBalanceAsync(box, new SetOpeningBalanceRequest(new CurrencyAmounts(200m, 1_000_000m)));
        Next();

        var cash = await admin.CreateSaleAsync(new CreateSaleRequest("Till", [new(item.Id, 2)], Payment: new PaymentRequest(Currency.Usd, CashBoxId: box)));
        await admin.CreateSaleAsync(new CreateSaleRequest("Till", [new(item.Id, 1)], Payment: new PaymentRequest(Currency.Syp, CashBoxId: box)));
        await admin.CreateSaleAsync(new CreateSaleRequest("Till", [new(item.Id, 1)], OnAccount: new OnAccountRequest(PersonName: "Neighbour")));
        await admin.RefundSaleAsync(cash.Id, new RefundSaleRequest("Cold", [new(item.Id, 1)]));
        var member = await admin.NewMemberAsync(planMonths: null);
        await admin.RenewMemberAsync(member.Id, plan.Id, new PaymentRequest(Currency.Usd, CashBoxId: box));
        var supplier = await SupplierAsync(admin);
        var bill = (await admin.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(
            supplier, Currency.Usd, AccountingIds.CafeteriaWarehouse, [new(item.Id, 40m, 5m)], Discount: 20m, SectionId: AccountingIds.CafeteriaSection, Payment: new PurchasePaymentRequest(box, Currency.Usd, 80m)))).Item;
        await admin.CreatePurchaseReturnAsync(new CreatePurchaseReturnRequest(supplier, Currency.Usd, AccountingIds.CafeteriaWarehouse, [new(item.Id, 4m, 5m)], bill.Id));
        await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.SupplierPayment, box, Currency.Syp, 420_000m, BillId: bill.Id));
        var rent = (await admin.GetExpenseCategoriesAsync()).First(c => c.Code == ExpenseCategoryCodes.Rent).Id;
        await admin.CreateExpenseAsync(new SaveExpenseRequest(rent, day, 40m, CashBoxId: box));
        await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.ManagementWithdrawal, box, Currency.Usd, 50m, PartyName: "Partner"));
        await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.StaffAdvance, box, Currency.Usd, 25m, StaffId: staff.Id));
        await admin.CreateCashTransferAsync(new CreateCashTransferRequest(box, mainBox, Currency.Usd, 10m));
        var person = (await admin.GetPeopleAsync()).Single(p => p.Name == "Neighbour").Id;
        await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.DebtPayment, box, Currency.Usd, 12.50m, PersonId: person));

        // Box, dollars: 200 + 25 − 12.50 + 30 − 80 − 40 − 50 − 25 − 10 + 12.50 = 50. Pounds: 1,000,000 + 125,000 − 420,000 = 705,000.
        Assert.Equal((new CurrencyAmounts(50m, 705_000m), Usd(10m)), (await HeldAsync(admin, box), await HeldAsync(admin, mainBox)));

        // Supplier: 180 − 18 returned − 80 − 42 = 40 owed.
        Assert.Equal(Usd(40m), await OwedAsync(admin, supplier));
        Assert.Equal((162m, 40m), (bill.Total - 18m, (await admin.GetPurchaseAsync(bill.Id)).Remaining));
        Assert.Equal(25m, Assert.Single(await admin.GetDebtorsAsync()).Balance.Usd); // only the advance is open

        // Profit: sales 50 − 12.50 = 37.50, membership 30, purchases 162, rent 40. The withdrawal, the advance, the transfer and the debt are not in it.
        var profit = await admin.GetProfitReportAsync(day, day);
        Assert.Equal((30m, 37.50m, 162m, 40m, -134.50m), (profit.Subscriptions, profit.Cafeteria, profit.Purchases, profit.Expenses, profit.Profit));
        var sections = await admin.GetSectionProfitAsync(day, day);
        Assert.Equal((-134.50m, 30m, -124.50m, -40m), (
            sections.Profit,
            sections.Sections.Single(s => s.SectionId == AccountingIds.ReceptionSection).Profit,
            sections.Sections.Single(s => s.SectionId == AccountingIds.CafeteriaSection).Profit,
            sections.Sections.Single(s => s.SectionId is null).Profit));

        // Goods: 10 − 4 + 1 + 40 − 4 = 43 pieces at 180 / 40 = 4.50 each.
        var stock = (await admin.GetWarehouseStockAsync()).Rows.Single(r => r.ProductId == item.Id);
        Assert.Equal((43m, 193.50m), (stock.Total, stock.Value));

        // Assets (cash 60 + 70.50, goods 193.50, debtors 25) less what is owed (40) = the money put in (200 + 100, 6 pieces found
        // = 10 × 4.50 at the start) less the partner's 50, and the profit with the goods still there counted.
        Assert.Equal(60m + 70.50m + 193.50m + 25m - 40m, 300m + (10m * 4.50m) - 50m + profit.Profit + (193.50m - (10m * 4.50m)));
    });
}
