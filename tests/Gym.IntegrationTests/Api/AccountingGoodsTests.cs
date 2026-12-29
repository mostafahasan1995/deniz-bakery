using Gym.Client;

namespace Gym.IntegrationTests.Api;

/// <summary>A1, the goods: warehouses, units, stock documents, suppliers and bills, what others owe us, refunds, section profit.</summary>
public sealed class AccountingGoodsTests(ApiFactory fx) : IClassFixture<ApiFactory>
{
    private const int Main = 1;
    private const int Bar = 2;
    private const int Cafeteria = 3;

    private static async Task<string?> CodeAsync(Func<Task> call) => (await Assert.ThrowsAsync<GymApiException>(call)).Code;

    private static async Task<ProductDto> ItemAsync(GymApiClient client, decimal price = 2m, ProductUnit unit = ProductUnit.Piece, bool forSale = true, bool tracks = true) =>
        await client.CreateProductAsync(new SaveProductRequest(
            "Item " + Guid.NewGuid().ToString("N")[..6], "صنف", (await client.GetCategoriesAsync())[0].Id, price, Unit: unit, IsForSale: forSale, TracksStock: tracks));

    private static async Task<decimal> StockAsync(GymApiClient admin, int product, int warehouse) =>
        (await admin.GetWarehouseStockAsync()).Rows.Single(r => r.ProductId == product).QuantityIn(warehouse);

    private static async Task<int> BoxAsync(GymApiClient admin) =>
        (await admin.CreateCashBoxAsync(new SaveCashBoxRequest("Box " + Guid.NewGuid().ToString("N")[..6], "صندوق", SectionId: AccountingIds.CafeteriaSection))).Id;

    private static async Task<decimal> UsdAsync(GymApiClient admin, int box) => (await admin.GetCashBoxesAsync()).Single(b => b.Id == box).Balance.Usd;

    [Fact]
    public async Task Goods_move_between_warehouses_in_decimal_quantities_and_a_section_sells_its_own()
    {
        var admin = await fx.AdminAsync();
        var milk = await ItemAsync(admin, unit: ProductUnit.Litre, forSale: false);
        Assert.Equal((ProductUnit.Litre, false, true), (milk.Unit, milk.IsForSale, milk.TracksStock));
        await admin.StockInAsync(new StockInRequest(milk.Id, 10.5m, WarehouseId: Main));

        var transfer = await admin.CreateStockTransferAsync(new CreateStockTransferRequest(Main, Bar, [new(milk.Id, 4.25m)], Note: "Morning"));
        Assert.Equal((AccountingWarningKind.CostUnknown, 4.25m), (Assert.Single(transfer.Warnings).Kind, transfer.Warnings[0].Value)); // A2: nobody said what it costs
        Assert.Equal((6.25m, 4.25m), (await StockAsync(admin, milk.Id, Main), await StockAsync(admin, milk.Id, Bar)));

        var waste = await admin.CreateStockIssueAsync(new CreateStockIssueRequest(StockDocumentKind.Waste, Bar, [new(milk.Id, 5m)], "Expired"));
        Assert.Equal((AccountingWarningKind.StockBelowZero, -0.75m), (Assert.Single(waste.Warnings).Kind, waste.Warnings[0].Value)); // a warning, saved
        await admin.CancelStockDocumentAsync(waste.Item.Id, new CancelRequest("Not expired"));
        Assert.Equal(4.25m, await StockAsync(admin, milk.Id, Bar));

        Assert.Equal("same_warehouse", await CodeAsync(() => admin.CreateStockTransferAsync(new CreateStockTransferRequest(Main, Main, [new(milk.Id, 1m)]))));
        Assert.Equal("reason_required", await CodeAsync(() => admin.CreateStockIssueAsync(new CreateStockIssueRequest(StockDocumentKind.Issue, Main, [new(milk.Id, 1m)], ""))));
        Assert.Equal(3, (await admin.GetStockMovementsAsync(milk.Id)).Count(m => m.WarehouseId == Bar));

        // The bar's stock is not the cafeteria's.
        var juice = await ItemAsync(admin);
        await admin.StockInAsync(new StockInRequest(juice.Id, 5, WarehouseId: Bar));
        var cashier = await fx.CashierAsync();
        var receipt = await cashier.CreateSaleAsync(new CreateSaleRequest("Bar", [new(juice.Id, 1)], SectionId: 2));
        Assert.Equal((2, 3, Bar), (receipt.SectionId, receipt.CashBoxId, receipt.WarehouseId));
        Assert.Equal(4m, await StockAsync(admin, juice.Id, Bar));
        await cashier.CreateSaleAsync(new CreateSaleRequest("Till", [new(juice.Id, 1)])); // Deniz: the stock never stops a sale
        Assert.Equal(-1m, await StockAsync(admin, juice.Id, Cafeteria));
    }

    [Fact]
    public async Task An_item_made_to_order_sells_without_stock_and_a_count_is_of_one_warehouse()
    {
        var admin = await fx.AdminAsync();
        var cashier = await fx.CashierAsync();
        var coffee = await ItemAsync(admin, tracks: false);
        await cashier.CreateSaleAsync(new CreateSaleRequest("Till", [new(coffee.Id, 3)]));
        Assert.Empty(await admin.GetStockMovementsAsync(coffee.Id));
        Assert.DoesNotContain((await admin.GetWarehouseStockAsync()).Rows, r => r.ProductId == coffee.Id);

        var sugar = await ItemAsync(admin, unit: ProductUnit.Kilogram);
        await admin.StockInAsync(new StockInRequest(sugar.Id, 3m, WarehouseId: Main));
        await admin.StockInAsync(new StockInRequest(sugar.Id, 2m, WarehouseId: Cafeteria));
        var count = await admin.StartStockCountAsync(new StartStockCountRequest(WarehouseId: Main));
        Assert.Equal(3m, count.Lines.Single(l => l.ProductId == sugar.Id).SystemQuantity);
        await admin.SetCountedQuantityAsync(count.Id, sugar.Id, new SetCountedQuantityRequest(2.5m));
        await admin.ApplyStockCountAsync(count.Id, new ApplyStockCountRequest());
        Assert.Equal((2.5m, 2m), (await StockAsync(admin, sugar.Id, Main), await StockAsync(admin, sugar.Id, Cafeteria)));
    }

    [Fact]
    public async Task A_bill_is_owed_paid_in_parts_returned_in_part_and_never_exceeds_a_warning()
    {
        var admin = await fx.AdminAsync();
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(10_000m));
        var box = await BoxAsync(admin);
        var item = await ItemAsync(admin);
        var supplier = await admin.CreateSupplierAsync(new SaveSupplierRequest("Supplier " + Guid.NewGuid().ToString("N")[..6], OpeningBalance: new CurrencyAmounts(20m)));

        var bill = (await admin.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(
            supplier.Id, Currency.Usd, Main, [new(item.Id, 10m, 5.5m)], SectionId: 2, Discount: 5m, Payment: new PurchasePaymentRequest(box, Currency.Usd, 10m)))).Item;
        Assert.Equal((55m, 50m, 10m, 40m), (bill.Subtotal, bill.Total, bill.Paid, bill.Remaining));
        Assert.Equal((10m, -10m), (await StockAsync(admin, item.Id, Main), await UsdAsync(admin, box)));

        // Pounds against a dollar bill at the day's rate.
        var paid = (await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.SupplierPayment, box, Currency.Syp, 100_000m, BillId: bill.Id))).Item;
        Assert.Equal((Currency.Usd, 10m), (paid.SettledCurrency, paid.SettledAmount));
        var back = (await admin.CreatePurchaseReturnAsync(new CreatePurchaseReturnRequest(supplier.Id, Currency.Usd, Main, [new(item.Id, 2m, 5m)], bill.Id))).Item;
        bill = await admin.GetPurchaseAsync(bill.Id);
        Assert.Equal((20m, 20m, 2), (bill.Remaining, bill.Paid, bill.Payments.Count));
        Assert.Equal(40m, (await admin.GetSuppliersAsync()).Single(s => s.Id == supplier.Id).Balance.Usd);

        var over = await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.SupplierPayment, box, Currency.Usd, 25m, BillId: bill.Id));
        Assert.Contains(over.Warnings, w => w is { Kind: AccountingWarningKind.Overpaid, Value: 5m });

        var statement = await admin.GetSupplierStatementAsync(supplier.Id, fx.Today, fx.Today);
        Assert.Equal(15m, statement.Closing.Usd); // 20 + 50 − 10 − 10 − 10 − 25

        await admin.CancelPurchaseAsync(back.Id, new CancelRequest("Kept"));
        await admin.CancelPurchaseAsync(bill.Id, new CancelRequest("Wrong supplier"));
        Assert.Equal(0m, await StockAsync(admin, item.Id, Main));
        Assert.Contains(await admin.GetPurchasesAsync(supplierId: supplier.Id), p => p.Id == bill.Id && p.Cancelled is not null);
        Assert.Equal(-25m, (await admin.GetSuppliersAsync()).Single(s => s.Id == supplier.Id).Balance.Usd); // 20 − 45 paid: our credit
    }

    /// <summary>The owner's other example: a coach takes something now and pays later, in parts.</summary>
    [Fact]
    public async Task A_coach_buys_on_account_and_pays_in_parts()
    {
        var admin = await fx.AdminAsync();
        var cashier = await fx.CashierAsync();
        var box = await BoxAsync(admin);
        var item = await cashier.NewProductAsync(price: 6m, stock: 5);
        var coach = await admin.CreateStaffAsync(new CreateStaffRequest("Coach " + Guid.NewGuid().ToString("N")[..6], StaffType.ClubTrainer));
        var sale = await cashier.CreateSaleAsync(new CreateSaleRequest("Till", [new(item.Id, 2)], OnAccount: new OnAccountRequest(StaffId: coach.Id)));
        Assert.Equal((coach.Id, coach.FullName, (int?)null), (sale.DebtorStaffId, sale.DebtorName, sale.CashBoxId));

        await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.DebtPayment, box, Currency.Usd, 5m, SaleId: sale.Id));
        Assert.Equal(7m, Assert.Single(await admin.GetDebtorsAsync(), d => d.StaffId == coach.Id).Balance.Usd);
        await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.DebtPayment, box, Currency.Usd, 7m, StaffId: coach.Id));
        Assert.DoesNotContain(await admin.GetDebtorsAsync(), d => d.StaffId == coach.Id);
        Assert.Equal(12m, await UsdAsync(admin, box));
    }

    /// <summary>The owner's example: a bill of 3,000,000, 2,000,000 paid, 1,000,000 left, then paid off.</summary>
    [Fact]
    public async Task A_bill_of_three_million_is_paid_two_and_then_one()
    {
        var admin = await fx.AdminAsync();
        var box = await BoxAsync(admin);
        var item = await ItemAsync(admin);
        var supplier = await admin.CreateSupplierAsync(new SaveSupplierRequest("Supplier " + Guid.NewGuid().ToString("N")[..6]));
        var bill = (await admin.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(supplier.Id, Currency.Syp, Main, [new(item.Id, 30m, 100_000m)]))).Item;
        Assert.Equal((3_000_000m, 0m, 3_000_000m), (bill.Total, bill.Paid, bill.Remaining));

        await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.SupplierPayment, box, Currency.Syp, 2_000_000m, BillId: bill.Id));
        bill = await admin.GetPurchaseAsync(bill.Id);
        Assert.Equal((2_000_000m, 1_000_000m, false), (bill.Paid, bill.Remaining, bill.Summary.IsPaid));
        Assert.Equal(1_000_000m, (await admin.GetSuppliersAsync()).Single(s => s.Id == supplier.Id).Balance.Syp);

        await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.SupplierPayment, box, Currency.Syp, 1_000_000m, BillId: bill.Id));
        bill = await admin.GetPurchaseAsync(bill.Id);
        Assert.Equal((0m, true, 2), (bill.Remaining, bill.Summary.IsPaid, bill.Payments.Count));
        Assert.DoesNotContain(await admin.GetPurchasesAsync(unpaidOnly: true), p => p.Id == bill.Id);
        Assert.Equal(-3_000_000m, (await admin.GetCashBoxesAsync()).Single(b => b.Id == box).Balance.Syp);
        Assert.True((await admin.GetSuppliersAsync()).Single(s => s.Id == supplier.Id).Balance.IsZero);
    }

    [Fact]
    public async Task Purchases_are_a_cost_on_the_bill_day_paid_or_not_and_the_sections_add_up()
    {
        fx.Time.SetToday(new DateOnly(2026, 10, 7));
        try
        {
            var admin = await fx.AdminAsync();
            var cashier = await fx.CashierAsync();
            var day = fx.Today;
            var item = await ItemAsync(admin, price: 3m);
            var supplier = await admin.CreateSupplierAsync(new SaveSupplierRequest("Supplier " + Guid.NewGuid().ToString("N")[..6]));
            await admin.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(supplier.Id, Currency.Usd, Cafeteria, [new(item.Id, 10m, 1m)], day, SectionId: 3));
            await admin.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(supplier.Id, Currency.Usd, Main, [new(item.Id, 4m, 1m)], day));
            var sale = await cashier.CreateSaleAsync(new CreateSaleRequest("Till", [new(item.Id, 5)]));
            await admin.RefundSaleAsync(sale.Id, new RefundSaleRequest("Bad", [new(item.Id, 1, Waste: true)]));

            var profit = await admin.GetProfitReportAsync(day, day);
            Assert.Equal((12m, 14m, 3m, -2m), (profit.Cafeteria, profit.Purchases, profit.Refunds, profit.Profit));
            var month = Assert.Single(profit.ByMonth);
            Assert.Equal((14m, 3m, -2m), (month.Purchases, month.Refunds, month.Profit));

            var sections = await admin.GetSectionProfitAsync(day, day);
            var cafeteria = sections.Sections.Single(s => s.SectionId == 3);
            Assert.Equal((12m, 10m, 2m), (cafeteria.Sales, cafeteria.Purchases, cafeteria.Profit));
            Assert.Equal((4m, -2m), (sections.UnassignedPurchases, sections.Profit));
            Assert.Equal(3m, (await admin.GetSalesReportAsync(day, day)).Refunds);
            Assert.Equal(14m, (await admin.GetPurchasesReportAsync(day, day)).Total);
            Assert.Equal((9m, 1m), (await StockAsync(admin, item.Id, Main) + await StockAsync(admin, item.Id, Cafeteria), (await admin.GetWarehouseStockAsync()).Rows.Single(r => r.ProductId == item.Id).UnitCost));
        }
        finally
        {
            fx.Time.Set(TestTimeProvider.DefaultStart);
        }
    }

    [Fact]
    public async Task A_sale_on_account_is_a_debt_not_cash_and_is_paid_by_a_receipt()
    {
        var admin = await fx.AdminAsync();
        var cashier = await fx.CashierAsync();
        var box = await BoxAsync(admin);
        var item = await cashier.NewProductAsync(price: 6m, stock: 10);
        var shift = await cashier.OpenShiftAsync(new OpenShiftRequest("Till", Opening: CurrencyAmounts.Zero, CashBoxId: box));
        var name = "Visitor " + Guid.NewGuid().ToString("N")[..6];

        var first = await cashier.CreateSaleAsync(new CreateSaleRequest("Till", [new(item.Id, 1)], OnAccount: new OnAccountRequest(PersonName: name)));
        await cashier.CreateSaleAsync(new CreateSaleRequest("Till", [new(item.Id, 1)], OnAccount: new OnAccountRequest(PersonName: name)));
        Assert.Equal((true, (int?)null, name), (first.IsOnAccount, first.CashBoxId, first.DebtorName));
        var summary = await cashier.CloseShiftAsync(shift.Id, new CloseShiftRequest(Counted: CurrencyAmounts.Zero));
        Assert.Equal((12m, 12m, 0m, 0m), (summary.SalesTotal, summary.OnAccountTotal, summary.ExpectedCash, summary.CashDifference));

        var debtor = Assert.Single(await admin.GetDebtorsAsync(), d => d.Name == name); // the same name is the same person
        Assert.Equal(12m, debtor.Balance.Usd);
        await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.DebtPayment, box, Currency.Usd, 5m, PersonId: debtor.PersonId));
        await admin.RefundSaleAsync(first.Id, new RefundSaleRequest("Returned")); // lowers the debt, no cash

        var statement = await admin.GetDebtorStatementAsync(null, debtor.PersonId, fx.Today, fx.Today);
        Assert.Equal(new[] { 6m, 12m, 7m, 1m }, statement.Entries.Select(e => e.Balance));
        Assert.Equal((5m, 9m), (await UsdAsync(admin, box), (await cashier.GetProductAsync(item.Id)).Stock));
    }

    [Fact]
    public async Task Refunds_give_back_what_was_paid_at_most_and_can_end_a_subscription()
    {
        var admin = await fx.AdminAsync();
        var cashier = await fx.CashierAsync();
        var item = await cashier.NewProductAsync(price: 4m, stock: 10);
        var sale = await cashier.CreateSaleAsync(new CreateSaleRequest("Till", [new(item.Id, 3)]));

        var part = (await admin.RefundSaleAsync(sale.Id, new RefundSaleRequest("Changed mind", [new(item.Id, 1)]))).Item;
        Assert.Equal((4m, sale.CashBoxId), (part.Amount, part.CashBoxId));
        Assert.Equal("invalid_refund", await CodeAsync(() => admin.RefundSaleAsync(sale.Id, new RefundSaleRequest("Too many", [new(item.Id, 3)]))));
        Assert.Equal(8m, (await admin.RefundSaleAsync(sale.Id, new RefundSaleRequest("The rest"))).Item.Amount);
        Assert.Equal("invalid_refund", await CodeAsync(() => admin.RefundSaleAsync(sale.Id, new RefundSaleRequest("Again"))));
        Assert.Equal((10m, 2), ((await cashier.GetProductAsync(item.Id)).Stock, (await admin.GetSaleRefundsAsync(sale.Id)).Count));

        var box = await BoxAsync(admin);
        var member = await admin.NewMemberAsync();
        var payment = Assert.Single(await admin.GetMemberSubscriptionsAsync(member.Id));
        var refund = await admin.RefundSubscriptionAsync(payment.Id, new RefundSubscriptionRequest("Travelling", 7m, Currency.Usd, box, EndNow: true));
        Assert.Equal((-7m, fx.Today, member.FullName), (await UsdAsync(admin, box), refund.Item.EndedOn, refund.Item.MemberName));
        Assert.Single(refund.Warnings);
        Assert.Equal(fx.Today, Assert.Single(await admin.GetMemberSubscriptionsAsync(member.Id)).EndDate);
    }

    [Fact]
    public async Task The_payroll_takes_the_debt_from_the_cash_paid_not_from_the_salary_cost()
    {
        fx.Time.SetToday(new DateOnly(2026, 9, 1));
        try
        {
            var admin = await fx.AdminAsync();
            var (_, staff) = await fx.StaffAsync(StaffRole.Reception);
            var box = await BoxAsync(admin);
            var position = (await admin.GetPositionsAsync()).First(p => p.Id == staff.PositionId);
            await admin.SetPositionTermsAsync(position.Id, new SetPositionTermsRequest(new DateOnly(2026, 9, 1), 300m, 208));
            await admin.SetStaffSectionAsync(staff.Id, new SetStaffSectionRequest(1));
            fx.Time.SetToday(new DateOnly(2026, 9, 20));
            await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.StaffAdvance, box, Currency.Usd, 60m, StaffId: staff.Id));

            PayrollLineDto Of(PayrollDto p) => p.Lines.Single(l => l.StaffId == staff.Id);
            var draft = Of(await admin.GetPayrollAsync(2026, 9));
            Assert.Equal(60m, draft.Debt!.Usd);
            Assert.Equal(Math.Min(60m, Math.Max(0, draft.Net)), draft.DebtDeduction);
            draft = Of(await admin.SetPayrollDebtAsync(2026, 9, staff.Id, new SetPayrollDebtRequest(25m)));
            Assert.Equal((25m, draft.Net - 25m), (draft.DebtDeduction, draft.ToPay));

            var paid = await admin.PayPayrollAsync(2026, 9, new PayPayrollRequest(CashBoxId: box));
            Assert.Equal((25m, 1), (Of(paid).DebtDeduction, Of(paid).SectionId));
            Assert.Equal(-60m - Math.Max(0, paid.TotalToPay), await UsdAsync(admin, box));
            Assert.Equal(35m, (await admin.GetDebtorsAsync()).Single(d => d.StaffId == staff.Id).Balance.Usd);
            var expense = Assert.Single(await admin.GetExpensesAsync(fx.Today, fx.Today), x => x.Id == paid.ExpenseId);
            Assert.Equal(paid.TotalNet, expense.Amount);
            Assert.Equal("payroll_paid", await CodeAsync(() => admin.SetPayrollDebtAsync(2026, 9, staff.Id, new SetPayrollDebtRequest(0m))));

            // The next month proposes only what is left: nothing is taken twice.
            fx.Time.SetToday(new DateOnly(2026, 10, 20));
            var next = Of(await admin.GetPayrollAsync(2026, 10));
            Assert.Equal((35m, Math.Min(35m, Math.Max(0, next.Net))), (next.Debt!.Usd, next.DebtDeduction));
        }
        finally
        {
            fx.Time.Set(TestTimeProvider.DefaultStart);
        }
    }

    [Fact]
    public async Task Item_costs_show_the_margin_only()
    {
        var admin = await fx.AdminAsync();
        var item = await ItemAsync(admin, price: 5m);

        var cost = await admin.SetProductCostAsync(item.Id, new SetProductCostRequest(2m));
        Assert.Equal((3m, 60m), (cost.Margin, cost.MarginPercent));
        Assert.Null((await admin.SetProductCostAsync(item.Id, new SetProductCostRequest(null))).Cost);
    }
}
