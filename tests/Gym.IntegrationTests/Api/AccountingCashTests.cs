using System.Net;
using Gym.Client;

namespace Gym.IntegrationTests.Api;

/// <summary>A1, the money: boxes, movements, vouchers, transfers, shifts of both sections, handover, month close.</summary>
public sealed class AccountingCashTests(ApiFactory fx) : IClassFixture<ApiFactory>
{
    private async Task<CashBoxDto> BoxAsync(GymApiClient admin, int id) => (await admin.GetCashBoxesAsync()).Single(b => b.Id == id);

    private async Task<int> NewBoxAsync(GymApiClient admin, int? sectionId = null) =>
        (await admin.CreateCashBoxAsync(new SaveCashBoxRequest("Box " + Guid.NewGuid().ToString("N")[..6], "صندوق", SectionId: sectionId))).Id;

    private static async Task<string?> CodeAsync(Func<Task> call) => (await Assert.ThrowsAsync<GymApiException>(call)).Code;

    [Fact]
    public async Task A_new_server_has_the_three_sections_five_boxes_and_three_warehouses()
    {
        var admin = await fx.AdminAsync();

        Assert.Equal(
            new[] { ("reception", (int?)null), ("bar", 2), ("cafeteria", 3) }, (await admin.GetSectionsAsync()).Take(3).Select(s => (s.Code!, s.WarehouseId)));
        Assert.Equal(
            new[] { "main", "reception", "bar", "cafeteria", "bank" }, (await admin.GetCashBoxesAsync()).Where(b => b.Code is not null).Select(b => b.Code));
        Assert.Equal(new[] { true, false, false }, (await admin.GetWarehousesAsync()).Take(3).Select(w => w.IsMain));

        var cashier = await (await fx.CashierAsync()).GetWorkplaceAsync();
        Assert.Equal((3, 4, 3), (cashier.Section.Id, cashier.CashBox.Id, cashier.Warehouse!.Id));
        var reception = await (await fx.ReceptionAsync()).GetWorkplaceAsync();
        Assert.Equal((1, 2), (reception.Section.Id, reception.CashBox.Id));
        Assert.Null(reception.Warehouse);
    }

    [Fact]
    public async Task Each_currency_and_the_card_go_to_their_own_place_and_the_close_counts_both()
    {
        var admin = await fx.AdminAsync();
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(15_000m));
        var cashier = await fx.CashierAsync();
        var box = await NewBoxAsync(admin, sectionId: 3);
        var item = await cashier.NewProductAsync(price: 2m, stock: 50);
        var card = (await cashier.GetPaymentMethodsAsync()).Single(m => m.Code == PaymentMethodCodes.Card);
        var bankBefore = (await BoxAsync(admin, 5)).Balance;

        var shift = await cashier.OpenShiftAsync(new OpenShiftRequest("Till", Opening: new CurrencyAmounts(10m, 100_000m), CashBoxId: box));
        Assert.Equal(new CurrencyAmounts(10m, 100_000m), (await BoxAsync(admin, box)).Balance); // the first count is its opening balance

        await cashier.CreateSaleAsync(new CreateSaleRequest("Till", [new(item.Id, 2)]));
        await cashier.CreateSaleAsync(new CreateSaleRequest("Till", [new(item.Id, 3)], Payment: new PaymentRequest(Currency.Syp)));
        await cashier.CreateSaleAsync(new CreateSaleRequest("Till", [new(item.Id, 5)], Payment: new PaymentRequest(PaymentMethodId: card.Id)));
        Assert.Equal(new CurrencyAmounts(14m, 190_000m), (await BoxAsync(admin, box)).Balance);
        Assert.Equal(bankBefore.Plus(new CurrencyAmounts(10m)), (await BoxAsync(admin, 5)).Balance);

        var closed = await cashier.CloseShiftAsync(shift.Id, new CloseShiftRequest(Counted: new CurrencyAmounts(13m, 190_000m)));
        Assert.Equal((3, 20m, 10m, 0m), (closed.SaleCount, closed.SalesTotal, closed.NonCashTotal, closed.OnAccountTotal));
        Assert.Equal(new CurrencyAmounts(14m, 190_000m), closed.Cash!.Expected);
        Assert.Equal(new CurrencyAmounts(-1m, 0m), closed.Cash.Difference);

        // The difference is a movement: the box holds what was counted.
        var statement = await admin.GetCashBoxStatementAsync(box, fx.Today, fx.Today);
        Assert.Equal(new CurrencyAmounts(13m, 190_000m), statement.Closing);
        Assert.Equal(-1m, Assert.Single(statement.Movements, m => m.Type == CashMovementType.CountDifference).Amount);
        Assert.Equal(statement.Closing, statement.Opening.Plus(statement.In).Minus(statement.Out));
        Assert.Equal(closed.Cash.Counted, (await BoxAsync(admin, box)).LastCount!.Counted);
    }

    [Fact]
    public async Task The_reception_has_a_shift_and_its_subscriptions_are_in_its_drawer()
    {
        var admin = await fx.AdminAsync();
        var reception = await fx.ReceptionAsync();
        var box = await NewBoxAsync(admin, sectionId: 1);
        var shift = await reception.OpenShiftAsync(new OpenShiftRequest("Reception 1", Opening: new CurrencyAmounts(5m), CashBoxId: box));

        var member = await reception.NewMemberAsync();
        var paid = Assert.Single(await reception.GetMemberSubscriptionsAsync(member.Id)).PricePaid;
        var summary = await reception.CloseShiftAsync(shift.Id, new CloseShiftRequest(Counted: new CurrencyAmounts(5m + paid)));

        Assert.True(paid > 0);
        Assert.Equal((0, 5m + paid, 0m), (summary.SaleCount, summary.ExpectedCash, summary.CashDifference));
        var line = Assert.Single(summary.CashLines!);
        Assert.Equal((CashMovementType.Subscription, Currency.Usd, paid, 1), (line.Type, line.Currency, line.Amount, line.Count));
        var movement = Assert.Single((await admin.GetCashBoxStatementAsync(box, fx.Today, fx.Today)).Movements, m => m.Type == CashMovementType.Subscription);
        Assert.Equal(member.FullName, movement.Note); // only in the statement, not in the row the stations get
    }

    [Fact]
    public async Task A_handover_puts_the_box_on_the_next_name()
    {
        var admin = await fx.AdminAsync();
        var (first, firstStaff) = await fx.StaffAsync(StaffRole.Cashier);
        var (_, second) = await fx.StaffAsync(StaffRole.Cashier);
        var box = await NewBoxAsync(admin, sectionId: 3);
        var shift = await first.OpenShiftAsync(new OpenShiftRequest("Till", Opening: new CurrencyAmounts(20m), CashBoxId: box));
        Assert.Equal(firstStaff.Id, (await BoxAsync(admin, box)).HolderId);

        await first.CloseShiftAsync(shift.Id, new CloseShiftRequest(Counted: new CurrencyAmounts(19m), HandToStaffId: second.Id));

        Assert.Equal(second.Id, (await BoxAsync(admin, box)).HolderId);
        var handover = Assert.Single(await admin.GetHandoversAsync(fx.Today, fx.Today, box));
        Assert.Equal((firstStaff.Id, second.Id, new CurrencyAmounts(-1m)), (handover.FromStaffId, handover.ToStaffId, handover.Difference));
    }

    [Fact]
    public async Task Vouchers_and_transfers_move_money_warn_below_zero_and_are_cancelled_by_reversing_rows()
    {
        var admin = await fx.AdminAsync();
        var from = await NewBoxAsync(admin);
        var to = await NewBoxAsync(admin);
        await admin.SetOpeningBalanceAsync(from, new SetOpeningBalanceRequest(new CurrencyAmounts(100m)));

        var transfer = await admin.CreateCashTransferAsync(new CreateCashTransferRequest(from, to, Currency.Usd, 130m, Note: "To the safe"));
        var warning = Assert.Single(transfer.Warnings);
        Assert.Equal((AccountingWarningKind.BoxBelowZero, -30m), (warning.Kind, warning.Value));
        Assert.Equal(130m, (await BoxAsync(admin, to)).Balance.Usd);

        var receipt = (await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.OtherReceipt, from, Currency.Usd, 50m, PartyName: "Someone"))).Item;
        var payment = (await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.ManagementWithdrawal, from, Currency.Usd, 5m, Reason: "Owner"))).Item;
        var next = (await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.OtherPayment, from, Currency.Usd, 1m))).Item;
        Assert.Equal((VoucherKind.Receipt, VoucherKind.Payment, payment.Number + 1), (receipt.Kind, payment.Kind, next.Number));
        Assert.Equal(14m, (await BoxAsync(admin, from)).Balance.Usd);

        Assert.Equal("reason_required", await CodeAsync(() => admin.CancelVoucherAsync(payment.Id, new CancelRequest(" "))));
        var cancelled = await admin.CancelVoucherAsync(payment.Id, new CancelRequest("Typed twice"));
        Assert.Equal("Typed twice", cancelled.Cancelled!.Reason);
        Assert.Equal("already_cancelled", await CodeAsync(() => admin.CancelVoucherAsync(payment.Id, new CancelRequest("Again"))));
        await admin.CancelCashTransferAsync(transfer.Item.Id, new CancelRequest("Wrong box"));

        Assert.Equal((149m, 0m), ((await BoxAsync(admin, from)).Balance.Usd, (await BoxAsync(admin, to)).Balance.Usd));
        var movements = (await admin.GetCashBoxStatementAsync(from, fx.Today, fx.Today)).Movements;
        Assert.Equal(2, movements.Count(m => m.ReversesId is not null)); // both rows stay
        Assert.Equal("same_cash_box", await CodeAsync(() => admin.CreateCashTransferAsync(new CreateCashTransferRequest(to, to, Currency.Usd, 1m))));
        Assert.Equal("invalid_amount", await CodeAsync(() => admin.CreateCashTransferAsync(new CreateCashTransferRequest(from, to, Currency.Usd, 0m))));
    }

    [Fact]
    public async Task An_expense_from_a_box_leaves_it_and_only_an_expense_voucher_is_a_cost()
    {
        var admin = await fx.AdminAsync();
        var box = await NewBoxAsync(admin);
        var day = new DateOnly(2026, 8, 5);
        var category = (await admin.GetExpenseCategoriesAsync()).First(c => c.Code != ExpenseCategoryCodes.Salaries).Id;
        await admin.SetOpeningBalanceAsync(box, new SetOpeningBalanceRequest(new CurrencyAmounts(500m), day));

        var expense = await admin.CreateExpenseAsync(new SaveExpenseRequest(category, day, 40m, "Paint", CashBoxId: box, SectionId: 2));
        await admin.UpdateExpenseAsync(expense.Id, new SaveExpenseRequest(category, day, 45m, "Paint", CashBoxId: box, SectionId: 2));
        Assert.Equal(455m, (await BoxAsync(admin, box)).Balance.Usd);
        var second = await admin.CreateExpenseAsync(new SaveExpenseRequest(category, day, 5m, CashBoxId: box));
        await admin.DeleteExpenseAsync(second.Id, "Typed twice");
        Assert.Equal(455m, (await BoxAsync(admin, box)).Balance.Usd);

        var voucher = (await admin.CreateVoucherAsync(new CreateVoucherRequest(
            VoucherPurpose.Expense, box, Currency.Usd, 30m, day, Reason: "Lamps", ExpenseCategoryId: category, SectionId: 1))).Item;
        await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.ManagementWithdrawal, box, Currency.Usd, 100m, day));
        Assert.Equal("expense_from_voucher", await CodeAsync(() => admin.DeleteExpenseAsync(voucher.ExpenseId!.Value)));

        var profit = await admin.GetProfitReportAsync(day, day);
        Assert.Equal((75m, -75m), (profit.Expenses, profit.Profit));
        var sections = await admin.GetSectionProfitAsync(day, day);
        Assert.Equal((-30m, -45m, -75m), (sections.Sections.Single(s => s.SectionId == 1).Profit, sections.Sections.Single(s => s.SectionId == 2).Profit, sections.Profit));

        await admin.CancelVoucherAsync(voucher.Id, new CancelRequest("Not bought"));
        Assert.Equal(45m, (await admin.GetProfitReportAsync(day, day)).Expenses);
        Assert.Equal(355m, (await BoxAsync(admin, box)).Balance.Usd);
    }

    [Fact]
    public async Task A_closed_month_refuses_dated_money_until_it_is_opened_again()
    {
        var admin = await fx.AdminAsync();
        var box = await NewBoxAsync(admin);
        var day = new DateOnly(2026, 7, 10);
        var voucher = (await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.OtherReceipt, box, Currency.Usd, 10m, day))).Item;

        Assert.True((await admin.CloseMonthAsync(2026, 7, new MonthCloseRequest("Checked"))).IsClosed);

        Assert.Equal("month_already_closed", await CodeAsync(() => admin.CloseMonthAsync(2026, 7, new MonthCloseRequest())));
        Assert.Equal("month_closed", await CodeAsync(() => admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.OtherReceipt, box, Currency.Usd, 10m, day))));
        Assert.Equal("month_closed", await CodeAsync(() => admin.CancelVoucherAsync(voucher.Id, new CancelRequest("Mistake"))));
        await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.OtherReceipt, box, Currency.Usd, 10m));

        var opened = await admin.ReopenMonthAsync(2026, 7, new MonthCloseRequest("Correction"));
        Assert.False(opened.IsClosed);
        await admin.CancelVoucherAsync(voucher.Id, new CancelRequest("Mistake"));
        Assert.Contains(await admin.GetMonthClosesAsync(), m => m is { Year: 2026, Month: 7, ReopenedBy: not null });
    }

    [Fact]
    public async Task Money_management_needs_its_permissions()
    {
        var reception = await fx.ReceptionAsync();
        foreach (var call in new Func<Task>[]
                 {
                     () => reception.GetCashBoxesAsync(), () => reception.GetVouchersAsync(fx.Today, fx.Today), () => reception.GetSuppliersAsync(),
                     () => reception.GetMonthClosesAsync(), () => reception.GetSectionProfitAsync(fx.Today, fx.Today), () => reception.GetProductCostsAsync(),
                     () => reception.CreateSectionAsync(new SaveSectionRequest("X", "X")),
                 })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await Assert.ThrowsAsync<GymApiException>(call)).StatusCode);
        }

        Assert.NotEmpty(await reception.GetSectionsAsync());
    }
}
