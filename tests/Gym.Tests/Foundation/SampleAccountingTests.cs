using Gym.Client;
using Gym.Client.Sample;
using Gym.Contracts;
using Gym.Domain;

namespace Gym.Tests.Foundation;

/// <summary>Accounting (A1) on the sample API: the figures the pages show add up, with the server's rules.</summary>
public sealed class SampleAccountingTests
{
    private static readonly DateOnly Today = new(2026, 12, 16);

    private readonly SampleGymApi api = new(Today);

    [Fact]
    public async Task Every_box_balance_is_the_closing_of_its_statement()
    {
        var boxes = await api.GetCashBoxesAsync();

        Assert.Equal(5, boxes.Count);
        Assert.Contains(boxes, b => b.Kind == CashBoxKind.Bank && b.Balance.Usd > 640m);
        foreach (var box in boxes)
        {
            var statement = await api.GetCashBoxStatementAsync(box.Id, Today.AddDays(-7), Today);
            Assert.Equal(box.Balance, statement.Closing);
            Assert.Equal(statement.Closing, statement.Opening.Plus(statement.In).Minus(statement.Out));
        }
    }

    [Fact]
    public async Task A_transfer_moves_the_amount_between_two_boxes_and_a_box_below_zero_only_warns()
    {
        var boxes = await api.GetCashBoxesAsync();
        var (main, bar) = (boxes.Single(b => b.Code == "main"), boxes.Single(b => b.Code == "bar"));

        var result = await api.CreateCashTransferAsync(new CreateCashTransferRequest(bar.Id, main.Id, Currency.Usd, bar.Balance.Usd + 5m));

        var warning = Assert.Single(result.Warnings);
        Assert.Equal((AccountingWarningKind.BoxBelowZero, -5m), (warning.Kind, warning.Value));
        var after = await api.GetCashBoxesAsync();
        Assert.Equal(main.Balance.Usd + bar.Balance.Usd + 5m, after.Single(b => b.Id == main.Id).Balance.Usd);

        await api.CancelCashTransferAsync(result.Item.Id, new CancelRequest("wrong box"));
        Assert.Equal(bar.Balance, (await api.GetCashBoxesAsync()).Single(b => b.Id == bar.Id).Balance);
        Assert.NotNull((await api.GetCashTransfersAsync(Today, Today.AddYears(5))).Single(t => t.Id == result.Item.Id).Cancelled);
    }

    [Fact]
    public async Task The_owners_bill_of_three_million_is_paid_in_parts_until_nothing_is_left()
    {
        var supplier = await api.CreateSupplierAsync(new SaveSupplierRequest("Test supplier"));
        var bill = (await api.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(
            supplier.Id, Currency.Syp, 1, [new PurchaseLineRequest(101, 200m, 15_000m)], Payment: new PurchasePaymentRequest(1, Currency.Syp, 2_000_000m)))).Item;

        Assert.Equal((3_000_000m, 2_000_000m, 1_000_000m), (bill.Total, bill.Paid, bill.Remaining));
        Assert.Equal(1_000_000m, (await api.GetSuppliersAsync()).Single(s => s.Id == supplier.Id).Balance.Syp);

        await api.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.SupplierPayment, 1, Currency.Syp, 1_000_000m, BillId: bill.Id));

        var paid = await api.GetPurchaseAsync(bill.Id);
        Assert.Equal((0m, true, 2), (paid.Remaining, paid.Summary.IsPaid, paid.Payments.Count));
        Assert.True((await api.GetSuppliersAsync()).Single(s => s.Id == supplier.Id).Balance.IsZero);
        var statement = await api.GetSupplierStatementAsync(supplier.Id, Today.AddYears(-1), Today.AddYears(1));
        Assert.Equal(3, statement.Entries.Count);
        Assert.Equal(0m, statement.Entries[^1].Balance);
    }

    [Fact]
    public async Task A_sale_on_account_brings_no_cash_and_is_paid_later()
    {
        await api.LoginAsync("ahmad", SampleGymApi.SamplePassword);
        var shift = (await api.GetCurrentShiftAsync())!;
        var before = await api.GetShiftSummaryAsync(shift.Id);

        var sale = await api.CreateSaleAsync(new CreateSaleRequest("Cafeteria 1", [new SaleLineRequest(105, 2)], OnAccount: new OnAccountRequest(PersonName: "Coach", PersonPhone: "0944")));

        Assert.Equal((true, "Coach", (decimal?)null), (sale.IsOnAccount, sale.DebtorName, sale.CashReceived));
        var after = await api.GetShiftSummaryAsync(shift.Id);
        Assert.Equal(before.ExpectedCash, after.ExpectedCash);
        Assert.Equal(before.SalesTotal + 2m, after.SalesTotal);
        var debtor = (await api.GetDebtorsAsync()).Single(d => d.Name == "Coach");
        Assert.Equal(2m, debtor.Balance.Usd);

        await api.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.DebtPayment, 4, Currency.Usd, 2m, PersonId: debtor.PersonId));
        Assert.DoesNotContain(await api.GetDebtorsAsync(), d => d.Name == "Coach");
        Assert.Equal(before.Cash!.Expected.Usd + 2m, (await api.GetShiftSummaryAsync(shift.Id)).Cash!.Expected.Usd);
    }

    [Fact]
    public async Task The_payroll_takes_an_advance_once_and_the_salary_cost_stays_whole()
    {
        var month = Today.AddMonths(-1);
        var line = (await api.GetPayrollAsync(month.Year, month.Month)).Lines.Single(l => l.StaffId == 6);
        Assert.True(line.DebtDeduction >= 60m);
        Assert.Equal(line.Net - line.DebtDeduction, line.ToPay);

        var changed = await api.SetPayrollDebtAsync(month.Year, month.Month, 6, new SetPayrollDebtRequest(20m));
        Assert.Equal(20m, changed.Lines.Single(l => l.StaffId == 6).DebtDeduction);

        var debtBefore = (await api.GetDebtorsAsync()).Single(d => d.StaffId == 6).Balance.Usd;
        var paid = await api.PayPayrollAsync(month.Year, month.Month, new PayPayrollRequest(CashBoxId: 1));

        Assert.Equal(debtBefore - 20m, (await api.GetDebtorsAsync()).Single(d => d.StaffId == 6).Balance.Usd);
        var expense = (await api.GetExpensesAsync(Today, Today)).Single(x => x.Id == paid.ExpenseId);
        Assert.Equal(paid.TotalNet, expense.Amount);
        var movement = (await api.GetCashBoxStatementAsync(1, Today, Today)).Movements.Single(m => m.Type == CashMovementType.Payroll);
        Assert.Equal(-paid.TotalToPay, movement.Amount);
    }

    [Fact]
    public async Task The_sections_add_up_to_the_profit_report()
    {
        var from = Today.AddDays(-40);

        var whole = await api.GetProfitReportAsync(from, Today);
        var sections = await api.GetSectionProfitAsync(from, Today);

        Assert.Equal(whole.Profit, sections.Profit);
        Assert.Equal(whole.Purchases, sections.Purchases);
        Assert.Equal(whole.Expenses, sections.Salaries + sections.Expenses);
        Assert.Equal(4, sections.Sections.Count);
        Assert.True(sections.UnassignedPurchases > 0);
        Assert.Equal(whole.StockValue, sections.StockValue);
        Assert.True(whole.Refunds > 0);
    }

    [Fact]
    public async Task Stock_moves_between_warehouses_in_decimals_and_raw_materials_are_not_for_sale()
    {
        var before = (await api.GetWarehouseStockAsync()).Rows.Single(r => r.ProductId == 102);

        await api.CreateStockTransferAsync(new CreateStockTransferRequest(1, 3, [new StockLineRequest(102, 1.125m)], GivenById: 1, ReceivedById: 4));

        var after = (await api.GetWarehouseStockAsync()).Rows.Single(r => r.ProductId == 102);
        Assert.Equal(before.Total, after.Total);
        Assert.Equal(before.QuantityIn(3) + 1.125m, after.QuantityIn(3));
        Assert.False(after.IsForSale);
        var short_ = await api.CreateStockIssueAsync(new CreateStockIssueRequest(StockDocumentKind.Waste, 3, [new StockLineRequest(103, 100m)], "test"));
        Assert.Equal(AccountingWarningKind.StockBelowZero, Assert.Single(short_.Warnings).Kind);
    }

    [Fact]
    public async Task A_full_refund_gives_back_what_was_paid_and_the_goods()
    {
        await api.LoginAsync("ahmad", SampleGymApi.SamplePassword);
        var stock = (await api.GetProductAsync(1)).Stock;
        var sale = await api.CreateSaleAsync(new CreateSaleRequest("Cafeteria 1", [new SaleLineRequest(1, 3)], 1m));

        var part = (await api.RefundSaleAsync(sale.Id, new RefundSaleRequest("changed", [new RefundSaleLineRequest(1, 1)]))).Item;
        var rest = (await api.RefundSaleAsync(sale.Id, new RefundSaleRequest("changed"))).Item;

        Assert.Equal((0.25m, 0.50m), (part.Amount, rest.Amount));
        Assert.Equal(stock, (await api.GetProductAsync(1)).Stock);
        Assert.Equal(2, (await api.GetSaleRefundsAsync(sale.Id)).Count);
        var again = await Assert.ThrowsAsync<GymApiException>(() => api.RefundSaleAsync(sale.Id, new RefundSaleRequest("again")));
        Assert.Equal("invalid_refund", again.Code);
    }

    [Fact]
    public async Task A_closed_month_takes_no_more_records_until_it_is_opened_again()
    {
        await api.CloseMonthAsync(2026, 11, new MonthCloseRequest());
        var request = new CreateCashTransferRequest(1, 2, Currency.Usd, 5m, new DateOnly(2026, 11, 20));

        var refused = await Assert.ThrowsAsync<GymApiException>(() => api.CreateCashTransferAsync(request));
        Assert.Equal("month_closed", refused.Code);

        await api.ReopenMonthAsync(2026, 11, new MonthCloseRequest("late bill"));
        await api.CreateCashTransferAsync(request);
        Assert.Contains(await api.GetMonthClosesAsync(), m => m is { Month: 11, IsClosed: false, ReopenedBy: not null });
    }

    [Fact]
    public async Task A_shift_is_counted_per_currency_and_handed_to_the_next_employee()
    {
        await api.LoginAsync("ahmad", SampleGymApi.SamplePassword);
        var shift = (await api.GetCurrentShiftAsync())!;
        var expected = (await api.GetShiftSummaryAsync(shift.Id)).Cash!.Expected;

        var closed = await api.CloseShiftAsync(shift.Id, new CloseShiftRequest(Counted: new CurrencyAmounts(expected.Usd - 1m, expected.Syp), HandToStaffId: 5));

        Assert.Equal(new CurrencyAmounts(-1m), closed.Cash!.Difference);
        var box = (await api.GetWorkplaceAsync()).CashBox;
        Assert.Equal((5, new CurrencyAmounts(expected.Usd - 1m, expected.Syp)), (box.HolderId, box.LastCount!.Counted));
        var handover = (await api.GetHandoversAsync(Today.AddDays(-1), Today.AddDays(400)))[0];
        Assert.Equal((4, 5, shift.Id), (handover.FromStaffId, handover.ToStaffId, handover.ShiftId));
    }

    [Fact]
    public async Task Emptying_the_boxes_leaves_zero_shows_the_difference_and_the_open_shift_still_adds_up()
    {
        await api.LoginAsync("ahmad", SampleGymApi.SamplePassword);
        var shift = (await api.GetCurrentShiftAsync())!;
        await api.CreateSaleAsync(new CreateSaleRequest("Cafeteria 1", [new SaleLineRequest(105, 10)]));
        await api.LoginAsync("admin", SampleGymApi.SamplePassword); // the manager empties the boxes: a cashier sees only his own
        var boxes = await api.GetCashBoxesAsync();
        var (main, till) = (boxes.Single(b => b.Code == "main"), boxes.Single(b => b.Code == "cafeteria"));
        var counted = till.Balance.Minus(new CurrencyAmounts(1m));

        var result = await api.CreateCashCollectionAsync(new CreateCashCollectionRequest([new CashCollectionLineRequest(till.Id, counted)]));

        var line = Assert.Single(result.Item.Lines);
        Assert.True(line.WasCounted);
        Assert.Equal((till.Balance, new CurrencyAmounts(-1m), CurrencyAmounts.Zero, shift.Id), (line.Balance, line.Difference, line.Remaining, line.ShiftId!.Value));
        var after = await api.GetCashBoxesAsync();
        Assert.Equal(CurrencyAmounts.Zero, after.Single(b => b.Id == till.Id).Balance);
        Assert.Equal(main.Balance.Plus(counted), after.Single(b => b.Id == main.Id).Balance);
        var summary = await api.GetShiftSummaryAsync(shift.Id);
        Assert.Equal(CurrencyAmounts.Zero, summary.Cash!.Expected);
        Assert.Contains(summary.CashLines!, l => l.Type == CashMovementType.TransferOut && l.Amount == -counted.Usd);

        var untyped = await api.CreateCashCollectionAsync(new CreateCashCollectionRequest([new CashCollectionLineRequest(boxes.Single(b => b.Code == "bar").Id)]));
        Assert.Equal((false, CurrencyAmounts.Zero), (Assert.Single(untyped.Item.Lines).WasCounted, untyped.Item.Difference));

        await api.CancelCashCollectionAsync(result.Item.Id, new CancelRequest("typed twice"));
        Assert.Equal(till.Balance, (await api.GetCashBoxesAsync()).Single(b => b.Id == till.Id).Balance);
        Assert.Equal(till.Balance, (await api.GetShiftSummaryAsync(shift.Id)).Cash!.Expected);
    }

    [Fact]
    public async Task The_log_of_all_boxes_says_what_each_amount_was_for_and_keeps_the_transfers_apart()
    {
        var log = await api.GetCashLogAsync(Today.AddDays(-14), Today);

        Assert.Equal(log.TransfersIn, log.TransfersOut);
        Assert.False(log.TransfersIn.IsZero);
        Assert.Equal(log.Closing, log.Opening!.Plus(log.In).Minus(log.Out).Plus(log.TransfersIn).Minus(log.TransfersOut));
        Assert.Equal((await api.GetCashBoxesAsync()).Aggregate(CurrencyAmounts.Zero, (sum, b) => sum.Plus(b.Balance)), log.Closing);
        Assert.All(log.Movements.Where(m => m.Type is CashMovementType.Sale or CashMovementType.Subscription), m =>
        {
            Assert.False(string.IsNullOrWhiteSpace(m.Detail!.SubjectEn));
            Assert.False(string.IsNullOrWhiteSpace(m.Detail.SubjectAr));
        });

        var coffee = await api.GetCashLogAsync(Today.AddDays(-14), Today, type: CashMovementType.Sale, text: "PROTEIN");
        Assert.NotEmpty(coffee.Movements);
        Assert.Null(coffee.Opening);
        Assert.All(coffee.Movements, m => Assert.Contains("protein", m.Detail!.SubjectEn, StringComparison.OrdinalIgnoreCase));
        var moved = await api.GetCashLogAsync(Today.AddDays(-14), Today, type: CashMovementType.TransferOut);
        Assert.Contains(moved.Movements, m => m.Type == CashMovementType.TransferIn);
    }

    [Fact]
    public async Task Goods_sent_to_another_warehouse_take_their_cost_to_its_section()
    {
        var supplier = await api.CreateSupplierAsync(new SaveSupplierRequest("Test supplier"));
        var before = await api.GetSectionProfitAsync(Today.AddYears(-1), Today.AddYears(5));
        await api.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(supplier.Id, Currency.Usd, 1, [new PurchaseLineRequest(104, 10m, 5m)]));

        var transfer = (await api.CreateStockTransferAsync(new CreateStockTransferRequest(1, 2, [new StockLineRequest(104, 4m)]))).Item;

        Assert.Equal((20m, (int?)null, (int?)2), (transfer.Lines[0].Cost!.Value, transfer.Lines[0].FromSectionId, transfer.Lines[0].ToSectionId));
        var after = await api.GetSectionProfitAsync(Today.AddYears(-1), Today.AddYears(5));
        Assert.Equal(before.Profit - 50m, after.Profit);
        Assert.Equal(before.Sections.Single(s => s.SectionId == 2).Profit - 20m, after.Sections.Single(s => s.SectionId == 2).Profit);
        Assert.Equal(before.Sections[^1].Profit - 30m, after.Sections[^1].Profit);
        Assert.Equal(0m, after.Sections.Sum(s => s.GoodsMoved));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task The_goods_movement_of_a_warehouse_closes_with_its_stock(int warehouse)
    {
        var report = await api.GetGoodsMovementAsync(warehouse, Today.AddDays(-5), Today);
        var stock = await api.GetWarehouseStockAsync();

        Assert.NotEmpty(report.Rows);
        Assert.All(report.Rows, r => Assert.Equal(stock.Rows.Single(s => s.ProductId == r.ProductId).QuantityIn(warehouse), r.Quantity.Closing));
        Assert.All(report.Rows, r => Assert.Equal(r.Quantity.Received, r.ReceivedFrom.Sum(q => q.Quantity)));
        Assert.All((await api.GetGoodsMovementAsync(warehouse, Today.AddDays(-5), Today, forSale: false)).Rows, r => Assert.False(r.IsForSale));
    }

    [Fact]
    public async Task A_refund_at_the_till_leaves_the_box_of_the_own_open_shift_only()
    {
        await api.LoginAsync("ahmad", SampleGymApi.SamplePassword);
        var sale = await api.CreateSaleAsync(new CreateSaleRequest("Cafeteria 1", [new SaleLineRequest(1, 2)]));

        var other = await Assert.ThrowsAsync<GymApiException>(() => api.RefundSaleAsync(sale.Id, new RefundSaleRequest("changed", CashBoxId: 1, AtTill: true)));
        Assert.Equal("not_own_box", other.Code);
        Assert.Equal(4, (await api.RefundSaleAsync(sale.Id, new RefundSaleRequest("changed", AtTill: true))).Item.CashBoxId);
    }

    [Fact]
    public async Task A_cashier_pays_from_the_own_box_and_sees_the_own_vouchers()
    {
        var before = await api.GetVouchersAsync(Today.AddMonths(-2), Today.AddYears(5));
        await api.LoginAsync("ahmad", SampleGymApi.SamplePassword);

        var refused = await Assert.ThrowsAsync<GymApiException>(() => api.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.ManagementWithdrawal, 1, Currency.Usd, 1m)));
        Assert.Equal("not_own_box", refused.Code);
        var own = Assert.Single(await api.GetCashBoxesAsync(), b => !b.BalanceHidden);
        var made = (await api.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.ManagementWithdrawal, own.Id, Currency.Usd, 1m))).Item;
        var seen = await api.GetVouchersAsync(Today.AddMonths(-2), Today.AddYears(5));

        Assert.Contains(seen, v => v.Id == made.Id);
        Assert.All(seen, v => Assert.Equal(made.CreatedBy, v.CreatedBy));
        Assert.True(seen.Count < before.Count);
    }
}
