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
    /// Net 500 and net −100: the second one gets nothing and owes nothing, so the month cost the gym the 500 it paid, not 400.
    /// Cost = cash out + debts settled.
    /// </summary>
    [Fact]
    public async Task The_salary_cost_is_what_was_paid_although_somebodys_net_is_below_zero()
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
            Assert.Equal(500m, Assert.Single(await admin.GetExpensesAsync(day, day), x => x.Id == paid.ExpenseId).Amount);
            Assert.Equal(-500m, (await admin.GetProfitReportAsync(day, day)).Profit);
            var sections = await admin.GetSectionProfitAsync(day, day);
            Assert.Equal((500m, 0m, 0m), (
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
