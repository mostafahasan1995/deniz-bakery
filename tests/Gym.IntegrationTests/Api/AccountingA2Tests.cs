using Gym.Client;
using Microsoft.EntityFrameworkCore;

namespace Gym.IntegrationTests.Api;

/// <summary>
/// A2 (docs/PLAN.md "Accounting (A2)"): the cost that moves with the goods, the boxes emptied by management, the full log of
/// the boxes, the refund at the till and the goods movement report.
/// </summary>
public sealed class AccountingA2Tests(ApiFactory fx) : IClassFixture<ApiFactory>
{
    private const int Main = 1;
    private const int Bar = 2;
    private const int Cafeteria = 3;

    private static CurrencyAmounts Usd(decimal amount) => new(amount);

    private static string Unique(string name) => name + " " + Guid.NewGuid().ToString("N")[..6];

    private static async Task<string?> CodeAsync(Func<Task> call) => (await Assert.ThrowsAsync<GymApiException>(call)).Code;

    private void Later(int minutes = 5) => fx.Time.Advance(TimeSpan.FromMinutes(minutes));

    private static async Task<int> NewBoxAsync(GymApiClient admin) =>
        (await admin.CreateCashBoxAsync(new SaveCashBoxRequest(Unique("Box"), "صندوق", SectionId: AccountingIds.CafeteriaSection))).Id;

    private static async Task<CashBoxDto> BoxAsync(GymApiClient admin, int id) => (await admin.GetCashBoxesAsync()).Single(b => b.Id == id);

    private static async Task<decimal> BalanceAsync(GymApiClient admin, int id) => (await BoxAsync(admin, id)).Balance.Usd;

    private static Task<ReceiptDto> SellAsync(GymApiClient cashier, int product, int box, int quantity = 1) =>
        cashier.CreateSaleAsync(new CreateSaleRequest("Till", [new(product, quantity)], Payment: new PaymentRequest(Currency.Usd, CashBoxId: box)));

    private async Task CountOnceAsync(int box, decimal amount)
    {
        var someone = await fx.CashierAsync();
        var shift = await someone.OpenShiftAsync(new OpenShiftRequest("Till", Opening: Usd(amount), CashBoxId: box));
        Later();
        await someone.CloseShiftAsync(shift.Id, new CloseShiftRequest(Counted: Usd(amount)));
        Later();
    }

    private static async Task PushSaleAsync(GymApiClient client, int staffId, DateTime at, int product, int box)
    {
        var payload = new { sale = new CreateSaleRequest("Till", [new(product, 1)], Payment: new PaymentRequest(Currency.Usd, CashBoxId: box)), localNumber = "L-1" };
        var operation = new SyncOperationDto(
            Guid.NewGuid(), SyncOpKinds.SaleCreate, at, staffId, true, System.Text.Json.JsonSerializer.SerializeToElement(payload, GymJson.Options));
        var response = await client.PushSyncAsync(new SyncPushRequest("till-" + Guid.NewGuid().ToString("N")[..8], "Till", SyncScopeNames.Cafeteria, [operation]));
        Assert.All(response.Results, r => Assert.Equal(SyncOpStatus.Applied, r.Status));
    }

    // 1. Goods moved between warehouses carry their cost

    private static async Task<ProductDto> ItemAsync(GymApiClient admin, bool forSale = true) =>
        await admin.CreateProductAsync(new SaveProductRequest(Unique("Item"), "صنف", (await admin.GetCategoriesAsync())[0].Id, 5m, IsForSale: forSale));

    private static async Task<int> SupplierAsync(GymApiClient admin) => (await admin.CreateSupplierAsync(new SaveSupplierRequest(Unique("Supplier")))).Id;

    private static async Task<StockDocumentDto> MoveAsync(GymApiClient admin, int product, int from, int to, decimal quantity, DateOnly? date = null) =>
        (await admin.CreateStockTransferAsync(new CreateStockTransferRequest(from, to, [new(product, quantity)], Date: date))).Item;

    /// <summary>Each section's goods moved; the sum of all is 0 and the total is still the gym's profit.</summary>
    private static async Task<(decimal General, decimal Bar, decimal Cafeteria)> MovedAsync(GymApiClient admin, DateOnly day)
    {
        var report = await admin.GetSectionProfitAsync(day, day);
        Assert.Equal(0m, report.Sections.Sum(s => s.GoodsMoved));
        Assert.Equal((await admin.GetProfitReportAsync(day, day)).Profit, report.Profit);
        decimal Of(int? id) => report.Sections.Single(s => s.SectionId == id).GoodsMoved;
        return (Of(null), Of(AccountingIds.BarSection), Of(AccountingIds.CafeteriaSection));
    }

    [Fact]
    public async Task The_cost_of_goods_follows_them_from_the_main_warehouse_to_the_bar_and_on_to_the_cafeteria()
    {
        var day = new DateOnly(2027, 2, 1);
        fx.Time.SetToday(day);
        var admin = await fx.AdminAsync();
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(10_000m));
        var item = await ItemAsync(admin);
        var cash = CurrencyAmounts.Sum((await admin.GetCashBoxesAsync()).SelectMany(b => new[] { (Currency.Usd, b.Balance.Usd), (Currency.Syp, b.Balance.Syp) }));

        // 10 pieces at 30,000 less a discount of 30,000: 27,000 pounds each, 2.70 dollars at that day's rate.
        await admin.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(await SupplierAsync(admin), Currency.Syp, Main, [new(item.Id, 10m, 30_000m)], day, Discount: 30_000m));
        Later();
        var first = await MoveAsync(admin, item.Id, Main, Bar, 4m);
        var line = Assert.Single(first.Lines);
        Assert.Equal((108_000m, Currency.Syp, (int?)null, (int?)AccountingIds.BarSection), (line.Cost, line.CostCurrency, line.FromSectionId, line.ToSectionId));
        Assert.Equal((-10.80m, 10.80m, 0m), await MovedAsync(admin, day));
        var bar = (await admin.GetSectionProfitAsync(day, day)).Sections.Single(s => s.SectionId == AccountingIds.BarSection);
        Assert.Equal((0m, -10.80m), (bar.Purchases, bar.Profit));

        Later();
        var second = await MoveAsync(admin, item.Id, Bar, Cafeteria, 1m);
        Assert.Equal((-10.80m, 8.10m, 2.70m), await MovedAsync(admin, day));

        // Everything gone from the main warehouse: nothing of the bill is left on General.
        Later();
        await MoveAsync(admin, item.Id, Main, Bar, 6m);
        var all = await admin.GetSectionProfitAsync(day, day);
        Assert.Equal((-27m, 24.30m, 2.70m), await MovedAsync(admin, day));
        Assert.Equal(0m, all.Sections.Single(s => s.SectionId is null).Profit);

        // A later rate or a later, dearer bill moves nothing in the old report.
        fx.Time.SetToday(day.AddDays(3));
        await admin.SetExchangeRateAsync(new SetExchangeRateRequest(20_000m));
        await admin.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(await SupplierAsync(admin), Currency.Usd, Main, [new(item.Id, 1m, 9m)]));
        Assert.Equal((-27m, 24.30m, 2.70m), await MovedAsync(admin, day));

        await admin.CancelStockDocumentAsync(second.Id, new CancelRequest("Not needed"));
        Assert.Equal((-27m, 27m, 0m), await MovedAsync(admin, day));

        // No cash moved in any box.
        Assert.Equal(cash, CurrencyAmounts.Sum((await admin.GetCashBoxesAsync()).SelectMany(b => new[] { (Currency.Usd, b.Balance.Usd), (Currency.Syp, b.Balance.Syp) })));
    }

    [Fact]
    public async Task A_bill_already_on_the_bar_is_not_counted_twice_when_its_goods_come_through_the_main_warehouse()
    {
        var day = new DateOnly(2027, 2, 6);
        fx.Time.SetToday(day);
        var admin = await fx.AdminAsync();
        var item = await ItemAsync(admin);
        await admin.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(
            await SupplierAsync(admin), Currency.Usd, Main, [new(item.Id, 5m, 2m)], day, SectionId: AccountingIds.BarSection));
        Later();

        var line = Assert.Single((await MoveAsync(admin, item.Id, Main, Bar, 5m)).Lines);
        Assert.Equal((10m, (int?)AccountingIds.BarSection, (int?)AccountingIds.BarSection), (line.Cost, line.FromSectionId, line.ToSectionId));
        Assert.Equal((0m, 0m, 0m), await MovedAsync(admin, day));

        // On to the cafeteria: then the bar gives it away. And back to the main warehouse: General bears it.
        Later();
        await MoveAsync(admin, item.Id, Bar, Cafeteria, 2m);
        Assert.Equal((0m, -4m, 4m), await MovedAsync(admin, day));
        Later();
        await MoveAsync(admin, item.Id, Cafeteria, Main, 2m);
        Assert.Equal((4m, -4m, 0m), await MovedAsync(admin, day));
    }

    [Fact]
    public async Task Goods_without_a_bill_take_the_typed_cost_and_without_any_cost_a_warning()
    {
        var day = new DateOnly(2027, 2, 8);
        fx.Time.SetToday(day);
        var admin = await fx.AdminAsync();
        var (typed, unknown) = (await ItemAsync(admin), await ItemAsync(admin));
        await admin.SetProductCostAsync(typed.Id, new SetProductCostRequest(1.5m));
        await admin.StockInAsync(new StockInRequest(typed.Id, 4, WarehouseId: Bar));
        await admin.StockInAsync(new StockInRequest(unknown.Id, 4, WarehouseId: Bar));

        var result = await admin.CreateStockTransferAsync(new CreateStockTransferRequest(Bar, Cafeteria, [new(typed.Id, 2m), new(unknown.Id, 3m)]));
        var warning = Assert.Single(result.Warnings);
        Assert.Equal((AccountingWarningKind.CostUnknown, unknown.NameEn, 3m), (warning.Kind, warning.NameEn, warning.Value));
        Assert.Equal((0m, -3m, 3m), await MovedAsync(admin, day)); // no bill: the bar's own warehouse says who had borne it
    }

    /// <summary>A transfer from before A2 has no cost on it: it moved none, so the cost is still where the bill put it.</summary>
    [Fact]
    public async Task Goods_that_moved_before_this_version_still_have_the_cost_of_their_bill()
    {
        var day = new DateOnly(2027, 2, 10);
        fx.Time.SetToday(day);
        var admin = await fx.AdminAsync();
        var item = await ItemAsync(admin);
        await admin.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(await SupplierAsync(admin), Currency.Usd, Main, [new(item.Id, 6m, 1m)], day));
        Later();
        var old = await MoveAsync(admin, item.Id, Main, Bar, 6m);
        await using (var db = fx.CreateDbContext())
        {
            await db.StockDocumentLines.Where(l => l.DocumentId == old.Id).ExecuteUpdateAsync(s => s
                .SetProperty(l => l.UnitCost, (decimal?)null).SetProperty(l => l.CostAmount, (decimal?)null).SetProperty(l => l.CostCurrency, (Currency?)null)
                .SetProperty(l => l.CostRate, (decimal?)null).SetProperty(l => l.ToSectionId, (int?)null));
        }

        Later();
        await MoveAsync(admin, item.Id, Bar, Cafeteria, 6m);
        Assert.Equal((-6m, 0m, 6m), await MovedAsync(admin, day));
    }

    // 2. Emptying the boxes

    [Fact]
    public async Task Emptying_a_box_during_a_shift_shows_the_difference_and_the_close_still_expects_the_right_cash()
    {
        fx.Time.SetToday(new DateOnly(2027, 3, 1));
        var admin = await fx.AdminAsync();
        var (cashier, staff) = await fx.StaffAsync(StaffRole.Cashier);
        var item = await admin.NewProductAsync(price: 10m, stock: 50);
        var (box, target, idle) = (await NewBoxAsync(admin), await NewBoxAsync(admin), await NewBoxAsync(admin));
        await CountOnceAsync(box, 100m);
        var shift = await cashier.OpenShiftAsync(new OpenShiftRequest("Till", Opening: Usd(100m), CashBoxId: box));
        Later();
        await SellAsync(cashier, item.Id, box, 5);
        Later();

        var request = new CreateCashCollectionRequest(
            [new(box, Usd(149m), Usd(140m)), new(idle)], target, Note: "Weekly", RequestId: Guid.NewGuid());
        var result = await admin.CreateCashCollectionAsync(request);
        Assert.Empty(result.Warnings);
        var line = result.Item.Lines.Single(l => l.CashBoxId == box);
        Assert.Equal((Usd(150m), Usd(149m), Usd(-1m), Usd(140m), Usd(9m)), (line.Balance, line.Counted, line.Difference, line.Taken, line.Remaining));
        Assert.Equal((staff.FullName, (int?)shift.Id, "Weekly"), (line.StaffName, line.ShiftId, result.Item.Note));
        Assert.Equal((9m, 140m, 0m), (await BalanceAsync(admin, box), await BalanceAsync(admin, target), await BalanceAsync(admin, idle)));
        Assert.Equal(Usd(9m), (await BoxAsync(admin, box)).LastCount?.Counted);

        // Sent again: the same record, nothing twice.
        Assert.Equal(result.Item.Number, (await admin.CreateCashCollectionAsync(request)).Item.Number);
        Assert.Equal(140m, await BalanceAsync(admin, target));

        var open = await cashier.GetShiftSummaryAsync(shift.Id);
        Assert.Equal((Usd(100m), Usd(9m)), (open.Cash!.Opening, open.Cash.Expected));
        Assert.Contains(open.CashLines!, l => l is { Type: CashMovementType.TransferOut, Amount: -140m });
        Assert.Contains(open.CashLines!, l => l is { Type: CashMovementType.CountDifference, Amount: -1m });

        Later();
        await SellAsync(cashier, item.Id, box);
        Later();
        var closed = await cashier.CloseShiftAsync(shift.Id, new CloseShiftRequest(Counted: Usd(19m)));
        Assert.Equal((Usd(19m), CurrencyAmounts.Zero, (CurrencyAmounts?)null), (closed.Cash!.Expected, closed.Cash.Difference, closed.Cash.OpeningDifference));
        Assert.Equal(19m, await BalanceAsync(admin, box));

        Assert.Contains(await admin.GetCashCollectionsAsync(fx.Today, fx.Today, box), c => c.Id == result.Item.Id);
        Assert.DoesNotContain(await admin.GetCashCollectionsAsync(fx.Today, fx.Today, Main), c => c.Id == result.Item.Id);
    }

    [Fact]
    public async Task An_offline_sale_made_before_the_box_was_emptied_does_not_change_what_was_counted()
    {
        fx.Time.SetToday(new DateOnly(2027, 3, 3));
        var admin = await fx.AdminAsync();
        var (cashier, staff) = await fx.StaffAsync(StaffRole.Cashier);
        var item = await admin.NewProductAsync(price: 10m, stock: 50);
        var (box, target) = (await NewBoxAsync(admin), await NewBoxAsync(admin));
        await CountOnceAsync(box, 100m);
        var shift = await cashier.OpenShiftAsync(new OpenShiftRequest("Till", Opening: Usd(100m), CashBoxId: box));
        Later();
        var soldAt = fx.Time.GetUtcNow().UtcDateTime;
        Later();
        var collection = (await admin.CreateCashCollectionAsync(new CreateCashCollectionRequest([new(box, Usd(110m), Usd(110m))], target))).Item;
        Assert.Equal((Usd(10m), 0m), (collection.Difference, await BalanceAsync(admin, box)));
        Later();

        await PushSaleAsync(cashier, staff.Id, soldAt, item.Id, box);
        Assert.Equal((0m, 110m), (await BalanceAsync(admin, box), await BalanceAsync(admin, target)));
        var open = await cashier.GetShiftSummaryAsync(shift.Id);
        Assert.Equal((Usd(100m), CurrencyAmounts.Zero), (open.Cash!.Opening, open.Cash.Expected));
        Assert.Contains(open.CashLines!, l => l is { Type: CashMovementType.Sale, Amount: 10m });

        // Cancelled: the box was not counted then, so it holds the opening and the sale.
        Later();
        var cancelled = await admin.CancelCashCollectionAsync(collection.Id, new CancelRequest("Counted again tomorrow"));
        Assert.Equal("Counted again tomorrow", cancelled.Cancelled?.Reason);
        Assert.Equal((110m, 0m), (await BalanceAsync(admin, box), await BalanceAsync(admin, target)));
        Assert.Equal(Usd(110m), (await cashier.GetShiftSummaryAsync(shift.Id)).Cash!.Expected);
        Assert.Equal("already_cancelled", await CodeAsync(() => admin.CancelCashCollectionAsync(collection.Id, new CancelRequest("Again"))));
        var closed = await cashier.CloseShiftAsync(shift.Id, new CloseShiftRequest(Counted: Usd(110m)));
        Assert.Equal(CurrencyAmounts.Zero, closed.Cash!.Difference);
    }

    /// <summary>Nobody typed a count: the offline sale's cash is still in the drawer, so the box must show it when it arrives.</summary>
    [Fact]
    public async Task Taking_the_shown_balance_without_counting_is_no_count_so_an_offline_sale_still_adds_to_the_box()
    {
        fx.Time.SetToday(new DateOnly(2027, 3, 4));
        var admin = await fx.AdminAsync();
        var (cashier, staff) = await fx.StaffAsync(StaffRole.Cashier);
        var item = await admin.NewProductAsync(price: 50m, stock: 50);
        var (box, target, fresh) = (await NewBoxAsync(admin), await NewBoxAsync(admin), await NewBoxAsync(admin));
        await CountOnceAsync(box, 100m);
        var counted = (await BoxAsync(admin, box)).LastCount;
        var shift = await cashier.OpenShiftAsync(new OpenShiftRequest("Till", Opening: Usd(100m), CashBoxId: box));
        Later();
        var soldAt = fx.Time.GetUtcNow().UtcDateTime;
        Later();
        var collection = (await admin.CreateCashCollectionAsync(new CreateCashCollectionRequest([new(box, Taken: Usd(100m)), new(fresh)], target))).Item;
        Assert.All(collection.Lines, l => Assert.Equal((false, CurrencyAmounts.Zero), (l.WasCounted, l.Difference)));
        Assert.Equal(counted, (await BoxAsync(admin, box)).LastCount);
        Later();

        await PushSaleAsync(cashier, staff.Id, soldAt, item.Id, box);
        Assert.Equal((50m, 100m), (await BalanceAsync(admin, box), await BalanceAsync(admin, target)));
        Assert.DoesNotContain((await admin.GetCashBoxStatementAsync(box, fx.Today, fx.Today)).Movements, m => m.AdjustsId is not null);
        var closed = await cashier.CloseShiftAsync(shift.Id, new CloseShiftRequest(Counted: Usd(50m)));
        Assert.Equal((Usd(100m), Usd(50m), CurrencyAmounts.Zero), (closed.Cash!.Opening, closed.Cash.Expected, closed.Cash.Difference));

        // A box nobody counted is still a box that was never counted.
        var first = await (await fx.CashierAsync()).OpenShiftAsync(new OpenShiftRequest("Till", Opening: Usd(5m), CashBoxId: fresh));
        Assert.Null((await admin.GetShiftSummaryAsync(first.Id)).Cash!.OpeningDifference);

        // A typed count that equals the balance is a count.
        var typed = (await admin.CreateCashCollectionAsync(new CreateCashCollectionRequest([new(box, Usd(50m), CurrencyAmounts.Zero)], target))).Item;
        Assert.Equal((true, CurrencyAmounts.Zero), (typed.Lines[0].WasCounted, typed.Difference));
        Assert.Equal(typed.At, (await BoxAsync(admin, box)).LastCount?.At);
    }

    [Fact]
    public async Task The_first_count_ever_may_be_when_the_boxes_are_emptied_and_a_cancelled_one_is_no_count()
    {
        fx.Time.SetToday(new DateOnly(2027, 3, 5));
        var admin = await fx.AdminAsync();
        var cashier = await fx.CashierAsync();
        var (box, target) = (await NewBoxAsync(admin), await NewBoxAsync(admin));

        var first = (await admin.CreateCashCollectionAsync(new CreateCashCollectionRequest([new(box, Usd(20m))], target))).Item;
        Assert.Equal((0m, 20m), (await BalanceAsync(admin, box), await BalanceAsync(admin, target)));
        Assert.Contains((await admin.GetCashBoxStatementAsync(box, fx.Today, fx.Today)).Movements, m => m is { Type: CashMovementType.OpeningBalance, Amount: 20m });
        Later();
        await admin.CancelCashCollectionAsync(first.Id, new CancelRequest("Wrong box"));
        Assert.Equal((0m, 0m), (await BalanceAsync(admin, box), await BalanceAsync(admin, target)));

        Later();
        var shift = await cashier.OpenShiftAsync(new OpenShiftRequest("Till", Opening: Usd(30m), CashBoxId: box));
        Assert.Null((await cashier.GetShiftSummaryAsync(shift.Id)).Cash!.OpeningDifference);
        Assert.Equal(30m, await BalanceAsync(admin, box));

        Assert.Equal("empty_collection", await CodeAsync(() => admin.CreateCashCollectionAsync(new CreateCashCollectionRequest([]))));
        Assert.Equal("validation", await CodeAsync(() => admin.CreateCashCollectionAsync(new CreateCashCollectionRequest([new(box), new(box)], target))));
        Assert.Equal("same_cash_box", await CodeAsync(() => admin.CreateCashCollectionAsync(new CreateCashCollectionRequest([new(target, Usd(1m), Usd(1m))], target))));
        Assert.Equal("cash_collection_not_found", await CodeAsync(() => admin.GetCashCollectionAsync(int.MaxValue)));
    }

    // 3. The log of the boxes

    [Fact]
    public async Task The_log_says_what_each_amount_was_for_and_keeps_transfers_apart()
    {
        var day = new DateOnly(2027, 3, 8);
        fx.Time.SetToday(day);
        var admin = await fx.AdminAsync();
        var (cashier, staff) = await fx.StaffAsync(StaffRole.Cashier);
        var item = await admin.NewProductAsync(price: 10m, stock: 50);
        var (box, target) = (await NewBoxAsync(admin), await NewBoxAsync(admin));
        await CountOnceAsync(box, 100m);
        var sale = await SellAsync(cashier, item.Id, box, 2);
        await admin.RefundSaleAsync(sale.Id, new RefundSaleRequest("Cold", [new(item.Id, 1)]));
        await admin.CreateVoucherAsync(new CreateVoucherRequest(VoucherPurpose.OtherPayment, box, Currency.Usd, 5m, PartyName: "Ice seller", Reason: "Ice"));
        await admin.CreateCashTransferAsync(new CreateCashTransferRequest(box, target, Currency.Usd, 7m));
        Later();
        await admin.CreateCashCollectionAsync(new CreateCashCollectionRequest([new(box)], target));
        var member = await (await fx.ReceptionAsync()).NewMemberAsync();

        var log = await admin.GetCashLogAsync(day, day);
        CashMovementDto Of(CashMovementType type, int at) => log.Movements.Single(m => m.Type == type && m.CashBoxId == at);
        Assert.Contains("x2", Of(CashMovementType.Sale, box).Detail?.SubjectEn, StringComparison.Ordinal);
        Assert.Contains(item.NameAr, Of(CashMovementType.Sale, box).Detail?.SubjectAr, StringComparison.Ordinal);
        Assert.Equal(sale.Number, Of(CashMovementType.Refund, box).Detail?.SaleNumber);
        Assert.Equal("Ice seller", log.Movements.Single(m => m.VoucherId is not null && m.CashBoxId == box).Detail?.Party);
        var names = await admin.GetCashBoxesAsync();
        Assert.All(
            log.Movements.Where(m => m.CashBoxId == box && m.Type == CashMovementType.TransferOut),
            m => Assert.Equal(names.Single(b => b.Id == target).NameEn, m.Detail?.SubjectEn));
        Assert.Contains(log.Movements, m => m.Type == CashMovementType.Subscription && m.Detail?.Party == member.FullName && !string.IsNullOrEmpty(m.Detail.SubjectAr));

        // Transfers between the boxes are apart and even; the rest adds up to the balances.
        Assert.Equal(log.TransfersIn, log.TransfersOut);
        Assert.DoesNotContain(log.Movements.Where(m => CashLogRules.IsTransfer(m.Type)), m => m.Detail?.SubjectEn is null);
        Assert.Equal(log.Closing, log.Opening!.Plus(log.In).Minus(log.Out));
        var own = await admin.GetCashLogAsync(day, day, box);
        Assert.Equal((Usd(0m), Usd(0m)), (own.Closing, (await BoxAsync(admin, box)).Balance));

        Assert.All((await admin.GetCashLogAsync(day, day, type: CashMovementType.TransferIn)).Movements, m => Assert.True(CashLogRules.IsTransfer(m.Type)));
        var filtered = await admin.GetCashLogAsync(day, day, box, staffId: staff.Id);
        Assert.Equal((CashMovementType.Sale, (CurrencyAmounts?)null), (Assert.Single(filtered.Movements).Type, filtered.Closing));
        Assert.Single((await admin.GetCashLogAsync(day, day, text: "ice seller")).Movements);
        Assert.Contains((await admin.GetCashBoxStatementAsync(box, day, day)).Kinds!, k => k.Type == CashMovementType.Sale && k.In.Usd == 20m);
    }

    [Fact]
    public async Task Who_sees_the_boxes_opens_a_receipt_but_not_the_list_of_sales()
    {
        fx.Time.SetToday(new DateOnly(2027, 3, 10));
        var admin = await fx.AdminAsync();
        var (viewer, person) = await fx.StaffAsync(StaffRole.Reception);
        var item = await admin.NewProductAsync(price: 2m, stock: 5);
        var sale = await (await fx.CashierAsync()).CreateSaleAsync(new CreateSaleRequest("Till", [new(item.Id, 1)]));

        Assert.Equal("not_allowed", await CodeAsync(() => viewer.GetSaleAsync(sale.Id)));
        await admin.SetStaffPermissionsAsync(person.Id, new SetStaffPermissionsRequest([new(PermissionNames.AccountingBoxes, true)]));
        Assert.Equal(sale.Number, (await viewer.GetSaleAsync(sale.Id)).Number);
        Assert.Equal("not_allowed", await CodeAsync(() => viewer.GetSalesAsync(fx.Today, fx.Today)));
        await viewer.GetCashLogAsync(fx.Today, fx.Today);
        await viewer.GetCashCollectionsAsync(fx.Today, fx.Today);
        Assert.Equal("not_allowed", await CodeAsync(() => viewer.CreateCashCollectionAsync(new CreateCashCollectionRequest([new(AccountingIds.BarBox)]))));
        Assert.Equal("not_allowed", await CodeAsync(() => viewer.GetGoodsMovementAsync(Bar, fx.Today, fx.Today)));

        await admin.SetStaffPermissionsAsync(person.Id, new SetStaffPermissionsRequest([new(PermissionNames.AccountingTransfers, true)]));
        var made = (await viewer.CreateCashCollectionAsync(new CreateCashCollectionRequest([new(AccountingIds.BarBox)]))).Item;
        Assert.Equal(person.FullName, made.TakenBy);
        Assert.Equal("not_allowed", await CodeAsync(() => viewer.CancelCashCollectionAsync(made.Id, new CancelRequest("No"))));
        Assert.Equal("not_allowed", await CodeAsync(() => viewer.GetCashLogAsync(fx.Today, fx.Today)));
    }

    // 4. The refund at the till

    [Fact]
    public async Task A_cashier_who_may_refunds_at_the_till_only_from_the_box_of_the_own_open_shift()
    {
        fx.Time.SetToday(new DateOnly(2027, 3, 12));
        var admin = await fx.AdminAsync();
        var (cashier, person) = await fx.StaffAsync(StaffRole.Cashier);
        var item = await admin.NewProductAsync(price: 4m, stock: 20);
        var (box, other) = (await NewBoxAsync(admin), await NewBoxAsync(admin));
        await CountOnceAsync(box, 50m);
        await CountOnceAsync(other, 50m);
        var sale = await SellAsync(await fx.CashierAsync(), item.Id, other, 3); // somebody else's, paid into another box

        Assert.Equal("not_allowed", await CodeAsync(() => cashier.RefundSaleAsync(sale.Id, new RefundSaleRequest("Cold")))); // off for every position
        await admin.SetStaffPermissionsAsync(person.Id, new SetStaffPermissionsRequest([new(PermissionNames.CafeteriaRefund, true)]));
        Assert.Equal("no_open_shift", await CodeAsync(() => cashier.RefundSaleAsync(sale.Id, new RefundSaleRequest("Cold"))));

        var shift = await cashier.OpenShiftAsync(new OpenShiftRequest("Till", Opening: Usd(50m), CashBoxId: box));
        Later();
        Assert.Equal("not_own_box", await CodeAsync(() => cashier.RefundSaleAsync(sale.Id, new RefundSaleRequest("Cold", CashBoxId: other))));
        Assert.Equal("not_own_box", await CodeAsync(() => cashier.RefundSaleAsync(sale.Id, new RefundSaleRequest("Cold", CashBoxId: AccountingIds.MainBox))));

        var part = new RefundSaleRequest("Cold", [new(item.Id, 1, Waste: true)], RequestId: Guid.NewGuid()); // without AtTill: this login has no other way
        var first = await cashier.RefundSaleAsync(sale.Id, part);
        Assert.Equal((4m, (int?)box, person.FullName), (first.Item.Amount, first.Item.CashBoxId, first.Item.CreatedBy));
        Assert.Equal(first.Item.Id, (await cashier.RefundSaleAsync(sale.Id, part)).Item.Id); // sent twice
        Assert.Equal((46m, 62m, 17m), (await BalanceAsync(admin, box), await BalanceAsync(admin, other), (await admin.GetProductAsync(item.Id)).Stock));
        Assert.Equal("invalid_refund", await CodeAsync(() => cashier.RefundSaleAsync(sale.Id, new RefundSaleRequest("Too many", [new(item.Id, 3)]))));
        Assert.Equal(8m, (await cashier.RefundSaleAsync(sale.Id, new RefundSaleRequest("The rest", AtTill: true))).Item.Amount);
        Assert.Equal("invalid_refund", await CodeAsync(() => cashier.RefundSaleAsync(sale.Id, new RefundSaleRequest("Again"))));
        Assert.Equal((2, 19m), ((await cashier.GetSaleRefundsAsync(sale.Id)).Count, (await admin.GetProductAsync(item.Id)).Stock));

        var summary = await cashier.GetShiftSummaryAsync(shift.Id);
        Assert.Equal(Usd(38m), summary.Cash!.Expected);
        Assert.Contains(summary.CashLines!, l => l is { Type: CashMovementType.Refund, Amount: -12m, Count: 2 });

        // Nothing else opens: no balances, no lists, no log.
        // The names of the boxes are there for a payment voucher (Deniz: a cashier writes them).
        Assert.All((await cashier.GetCashBoxesAsync()).Where(b => b.SectionId is null && b.Id != box), b => Assert.Equal((true, CurrencyAmounts.Zero), (b.BalanceHidden, b.Balance)));
        Assert.Equal("not_allowed", await CodeAsync(() => cashier.GetRefundsAsync(fx.Today, fx.Today)));
        Assert.Equal("not_allowed", await CodeAsync(() => cashier.GetCashLogAsync(fx.Today, fx.Today)));
        await cashier.CloseShiftAsync(shift.Id, new CloseShiftRequest(Counted: Usd(38m)));
        Assert.Equal("no_open_shift", await CodeAsync(async () =>
            await cashier.RefundSaleAsync((await SellAsync(await fx.CashierAsync(), item.Id, other)).Id, new RefundSaleRequest("Closed"))));
    }

    [Fact]
    public async Task A_refund_at_the_till_of_a_sale_on_account_lowers_the_debt_and_needs_no_box()
    {
        fx.Time.SetToday(new DateOnly(2027, 3, 14));
        var admin = await fx.AdminAsync();
        var (cashier, person) = await fx.StaffAsync(StaffRole.Cashier);
        await admin.SetStaffPermissionsAsync(person.Id, new SetStaffPermissionsRequest([new(PermissionNames.CafeteriaRefund, true)]));
        var item = await admin.NewProductAsync(price: 6m, stock: 10);
        var name = Unique("Visitor");
        var sale = await (await fx.CashierAsync()).CreateSaleAsync(new CreateSaleRequest("Till", [new(item.Id, 2)], OnAccount: new OnAccountRequest(PersonName: name)));

        var refund = (await cashier.RefundSaleAsync(sale.Id, new RefundSaleRequest("One too many", [new(item.Id, 1)], AtTill: true))).Item;
        Assert.Equal((true, (int?)null), (refund.OnAccount, refund.CashBoxId));
        Assert.Equal(6m, Assert.Single(await admin.GetDebtorsAsync(), d => d.Name == name).Balance.Usd);

        // Management at a till follows the till's rule when the screen says so.
        Assert.Equal("no_open_shift", await CodeAsync(async () =>
            await admin.RefundSaleAsync((await SellAsync(cashier, item.Id, await NewBoxAsync(admin))).Id, new RefundSaleRequest("At till", AtTill: true))));
    }

    // 5. The balance before a shift opens

    [Fact]
    public async Task The_workplace_says_what_the_box_holds_and_whether_it_was_ever_counted()
    {
        fx.Time.SetToday(new DateOnly(2027, 3, 16));
        var admin = await fx.AdminAsync();
        var cashier = await fx.CashierAsync();
        var section = await admin.CreateSectionAsync(new SaveSectionRequest(Unique("Kiosk"), "كشك", Cafeteria, SortOrder: 99));
        var box = (await admin.CreateCashBoxAsync(new SaveCashBoxRequest(Unique("Kiosk box"), "صندوق", SectionId: section.Id))).Id;
        Assert.Equal((box, true, false), await PlaceAsync());
        await CountOnceAsync(box, 12m);
        Assert.Equal((box, false, false), await PlaceAsync());
        Assert.Equal(Usd(12m), (await admin.GetWorkplaceAsync(section.Id)).CashBox.Balance);

        async Task<(int, bool, bool)> PlaceAsync()
        {
            var place = await cashier.GetWorkplaceAsync(section.Id);
            return (place.CashBox.Id, place.IsFirstCount, place.IsProvisional);
        }
    }

    // 7. The goods movement report

    [Fact]
    public async Task The_goods_movement_adds_up_to_the_stock_with_every_kind_of_document()
    {
        var day = new DateOnly(2027, 4, 2);
        fx.Time.SetToday(day.AddDays(-1));
        var admin = await fx.AdminAsync();
        var cashier = await fx.CashierAsync();
        var supplier = await SupplierAsync(admin);
        var (item, raw) = (await ItemAsync(admin), await ItemAsync(admin, forSale: false));
        await admin.StockInAsync(new StockInRequest(item.Id, 10, WarehouseId: Bar));
        await admin.StockInAsync(new StockInRequest(item.Id, 20, WarehouseId: Main));
        await admin.StockInAsync(new StockInRequest(raw.Id, 1, WarehouseId: Bar));

        fx.Time.SetToday(day);
        await admin.CreatePurchaseBillAsync(new CreatePurchaseBillRequest(supplier, Currency.Usd, Bar, [new(item.Id, 5m, 2m)], day));
        await admin.CreatePurchaseReturnAsync(new CreatePurchaseReturnRequest(supplier, Currency.Usd, Bar, [new(item.Id, 1m, 2m)]));
        await MoveAsync(admin, item.Id, Main, Bar, 3m, day.AddDays(-20)); // dated back: the goods still moved today
        var mistake = await MoveAsync(admin, item.Id, Main, Bar, 8m);
        await admin.CancelStockDocumentAsync(mistake.Id, new CancelRequest("Wrong item"));
        await MoveAsync(admin, item.Id, Bar, Cafeteria, 2m);
        var sale = await cashier.CreateSaleAsync(new CreateSaleRequest("Bar", [new(item.Id, 2)], SectionId: AccountingIds.BarSection));
        await admin.RefundSaleAsync(sale.Id, new RefundSaleRequest("Back", [new(item.Id, 1)]));
        await admin.CreateStockIssueAsync(new CreateStockIssueRequest(StockDocumentKind.Issue, Bar, [new(item.Id, 1m)], "Kitchen"));
        var waste = (await admin.CreateStockIssueAsync(new CreateStockIssueRequest(StockDocumentKind.Waste, Bar, [new(item.Id, 1m)], "Broken"))).Item;
        var count = await admin.StartStockCountAsync(new StartStockCountRequest(WarehouseId: Bar));
        await admin.SetCountedQuantityAsync(count.Id, item.Id, new SetCountedQuantityRequest(11m));
        await admin.ApplyStockCountAsync(count.Id, new ApplyStockCountRequest());

        var expected = new GoodsAmountsDto(10m, 5m, 3m, 1m, 2m, 1m, 1m, 1m, 2m, -1m);
        var report = await admin.GetGoodsMovementAsync(Bar, day, day);
        var row = report.Rows.Single(r => r.ProductId == item.Id);
        Assert.Equal((expected, 11m, 4m), (row.Quantity, row.Quantity.Closing, row.Quantity.Consumed));
        Assert.Equal((2m, 22m, 8m), (row.UnitCost, row.Value!.Closing, row.Value.Consumed));
        Assert.Equal((Main, 3m), (Assert.Single(row.ReceivedFrom).WarehouseId, row.ReceivedFrom[0].Quantity));
        Assert.Equal(report.Rows.Sum(r => r.Value?.Closing ?? 0m), report.TotalValue.Closing);

        // Every item of every warehouse, stock from before included.
        foreach (var warehouse in new[] { Main, Bar, Cafeteria })
        {
            var stock = (await admin.GetWarehouseStockAsync()).Rows.ToDictionary(r => r.ProductId, r => r.QuantityIn(warehouse));
            Assert.All((await admin.GetGoodsMovementAsync(warehouse, day, day)).Rows, r => Assert.Equal(stock.GetValueOrDefault(r.ProductId), r.Quantity.Closing));
        }

        var rawOnly = (await admin.GetGoodsMovementAsync(Bar, day, day, forSale: false)).Rows;
        Assert.Contains(rawOnly, r => r.ProductId == raw.Id && r.Value is null);
        Assert.DoesNotContain(rawOnly, r => r.ProductId == item.Id);

        // Cancelled the day after: that day's report takes it back, this day's stays as it was.
        fx.Time.SetToday(day.AddDays(1));
        await admin.CancelStockDocumentAsync(waste.Id, new CancelRequest("Found"));
        Assert.Equal(expected, (await admin.GetGoodsMovementAsync(Bar, day, day)).Rows.Single(r => r.ProductId == item.Id).Quantity);
        var next = (await admin.GetGoodsMovementAsync(Bar, fx.Today, fx.Today)).Rows.Single(r => r.ProductId == item.Id).Quantity;
        Assert.Equal((11m, -1m, 12m), (next.Opening, next.Wasted, next.Closing));
        Assert.Equal("warehouse_not_found", await CodeAsync(() => admin.GetGoodsMovementAsync(int.MaxValue, day, day)));
    }
}
