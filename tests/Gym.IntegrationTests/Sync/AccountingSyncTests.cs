using Gym.Client;
using Gym.IntegrationTests.Api;
using Gym.Infrastructure.Sync;
using Xunit.Abstractions;

namespace Gym.IntegrationTests.Sync;

/// <summary>
/// A1 on real stations: a reception shift with its subscriptions, a till of the bar with its own warehouse and box, a sale on
/// account to a new person, all made offline, and work of an older app without the new fields. Each station ends up with
/// the server's rows.
/// </summary>
public sealed class AccountingSyncTests(ApiFactory fx, ITestOutputHelper output) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task A_reception_pc_opens_sells_and_closes_its_shift_offline()
    {
        fx.Time.Set(TestTimeProvider.DefaultStart.AddDays(1));
        var admin = await fx.AdminAsync();
        var (_, staff) = await fx.StaffAsync(StaffRole.Reception);
        var plan = await admin.PlanIdAsync(1);
        var station = await StationHarness.OpenAsync(fx, ModelScope.Reception, "Reception A");
        try
        {
            await station.LoginAsync(staff.Username!, ApiFactory.StaffPassword);
            station.Offline = true;
            var place = await station.Api.GetWorkplaceAsync();
            Assert.Equal((AccountingIds.ReceptionSection, AccountingIds.ReceptionBox), (place.Section.Id, place.CashBox.Id));

            var shift = await station.Api.OpenShiftAsync(new OpenShiftRequest("Reception A", Opening: new CurrencyAmounts(10m)));
            var member = await station.Api.CreateMemberAsync(new CreateMemberRequest("Offline", "Payer", NationalNo: TestData.NationalNo(), PlanId: plan));
            await station.Api.RenewMemberAsync(member.Id, plan);
            var price = (await station.Api.GetPlansAsync()).Single(p => p.Id == plan).Price;
            var local = await station.Api.CloseShiftAsync(shift.Id, new CloseShiftRequest(Counted: new CurrencyAmounts(10m + (2 * price))));
            Assert.Equal((10m + (2 * price), 0m), (local.ExpectedCash, local.CashDifference));

            station.Offline = false;
            Assert.True(await station.Api.Sync.SyncNowAsync());
            Assert.Empty(station.Api.Sync.Attention);
            var shiftOnServer = Assert.Single(await admin.GetShiftsAsync(fx.Today, fx.Today, staff.Id));
            var server = await admin.GetShiftSummaryAsync(shiftOnServer.Id);
            Assert.Equal((local.ExpectedCash, 0m), (server.ExpectedCash, server.CashDifference));
            Assert.Equal(10m + (2 * price), (await admin.GetCashBoxesAsync()).Single(b => b.Id == AccountingIds.ReceptionBox).Balance.Usd);
            output.WriteLine($"{await Compare.AssertSameAsync(fx, station)} reception rows identical.");
        }
        finally
        {
            await station.DisposeAsync();
            station.DeleteFiles();
        }
    }

    [Fact]
    public async Task A_bar_till_sells_offline_from_its_own_warehouse_into_its_own_box_and_on_account()
    {
        fx.Time.Set(TestTimeProvider.DefaultStart.AddDays(2));
        var admin = await fx.AdminAsync();
        var (till, cashier) = await fx.StaffAsync(StaffRole.Cashier);
        Assert.Equal((await admin.GetColleaguesAsync()).Select(s => s.Id), (await till.GetColleaguesAsync()).Select(s => s.Id));
        var item = await admin.NewProductAsync(price: 3m, stock: 10); // in the cafeteria warehouse
        await admin.StockInAsync(new StockInRequest(item.Id, 4, WarehouseId: AccountingIds.BarWarehouse));
        var station = await StationHarness.OpenAsync(fx, ModelScope.Cafeteria, "Bar");
        try
        {
            station.Api.SectionId = AccountingIds.BarSection;
            await station.LoginAsync(cashier.Username!, ApiFactory.StaffPassword);
            Assert.Equal(4m, (await station.Api.GetProductAsync(item.Id)).Stock);
            Assert.Equal(14m, (await admin.GetProductAsync(item.Id)).Stock);

            station.Offline = true;
            // Whom the box can be handed to: the active staff by name, without the right to read the staff page.
            Assert.Contains(await station.Api.GetColleaguesAsync(), s => s.Id == cashier.Id && s.FullName == cashier.FullName);
            var shift = await station.Api.OpenShiftAsync(new OpenShiftRequest("Bar", Opening: CurrencyAmounts.Zero));
            Assert.Equal(AccountingIds.BarBox, shift.CashBoxId);
            await station.Api.CreateSaleAsync(new CreateSaleRequest("Bar", [new(item.Id, 1)]));
            await station.Api.CreateSaleAsync(new CreateSaleRequest("Bar", [new(item.Id, 1)], OnAccount: new OnAccountRequest(PersonName: "Bar visitor")));
            var person = Assert.Single(await station.Api.GetPeopleAsync(), p => p.Name == "Bar visitor");
            await station.Api.CreateSaleAsync(new CreateSaleRequest("Bar", [new(item.Id, 1)], OnAccount: new OnAccountRequest(PersonId: person.Id)));
            Assert.Equal(1m, (await station.Api.GetProductAsync(item.Id)).Stock);
            var summary = await station.Api.CloseShiftAsync(shift.Id, new CloseShiftRequest(Counted: new CurrencyAmounts(3m)));
            Assert.Equal((9m, 6m, 3m, 0m), (summary.SalesTotal, summary.OnAccountTotal, summary.ExpectedCash, summary.CashDifference));

            station.Offline = false;
            Assert.True(await station.Api.Sync.SyncNowAsync());
            Assert.Empty(station.Api.Sync.Attention);
            Assert.Equal(6m, Assert.Single(await admin.GetDebtorsAsync(), d => d.Name == "Bar visitor").Balance.Usd);
            Assert.Equal(3m, (await admin.GetCashBoxesAsync()).Single(b => b.Id == AccountingIds.BarBox).Balance.Usd);
            Assert.Equal(1m, (await admin.GetWarehouseStockAsync()).Rows.Single(r => r.ProductId == item.Id).QuantityIn(AccountingIds.BarWarehouse));
            output.WriteLine($"{await Compare.AssertSameAsync(fx, station)} cafeteria rows identical.");
        }
        finally
        {
            await station.DisposeAsync();
            station.DeleteFiles();
        }
    }

    /// <summary>
    /// A2: what management takes from a till's box, or pays from it, while no shift is open reaches the till, so the next
    /// shift opens with the right balance and without a false shortage.
    /// </summary>
    [Fact]
    public async Task A_till_knows_what_left_its_box_between_two_shifts()
    {
        fx.Time.Set(TestTimeProvider.DefaultStart.AddDays(6));
        var admin = await fx.AdminAsync();
        var (_, cashier) = await fx.StaffAsync(StaffRole.Cashier);
        var section = await admin.CreateSectionAsync(new SaveSectionRequest("Kiosk", "كشك", AccountingIds.CafeteriaWarehouse));
        var box = (await admin.CreateCashBoxAsync(new SaveCashBoxRequest("Kiosk box", "صندوق الكشك", SectionId: section.Id))).Id;
        var station = await StationHarness.OpenAsync(fx, ModelScope.Cafeteria, "Cafeteria 7");
        void Later() => fx.Time.Advance(TimeSpan.FromMinutes(5));
        async Task<decimal> HeldAsync() => (await station.Api.GetWorkplaceAsync()).CashBox.Balance.Usd;
        async Task SyncAsync()
        {
            Assert.True(await station.Api.Sync.SyncNowAsync());
            Assert.Empty(station.Api.Sync.Attention);
        }

        async Task<ShiftSummaryDto> ShiftAsync(decimal opening, decimal closing)
        {
            var shift = await station.Api.OpenShiftAsync(new OpenShiftRequest("Cafeteria 7", Opening: new CurrencyAmounts(opening)));
            Later();
            await station.Api.CloseShiftAsync(shift.Id, new CloseShiftRequest(Counted: new CurrencyAmounts(closing)));
            await SyncAsync();
            Later();
            return await admin.GetShiftSummaryAsync((await admin.GetShiftsAsync(fx.Today, fx.Today, cashier.Id)).MaxBy(s => s.OpenedAt)!.Id);
        }

        try
        {
            station.Api.SectionId = section.Id;
            await station.LoginAsync(cashier.Username!, ApiFactory.StaffPassword);
            await ShiftAsync(0m, 0m);
            await ShiftAsync(0m, 50m);
            Assert.Equal(50m, await HeldAsync());

            // Everything taken: the box is empty here too, and opening with 0 is no difference.
            await admin.CreateCashCollectionAsync(new CreateCashCollectionRequest([new(box)]));
            await SyncAsync();
            Assert.Equal(0m, await HeldAsync());
            Later();
            Assert.Null((await ShiftAsync(0m, 40m)).Cash!.OpeningDifference);

            // A part taken after a count that found 1 less, then a voucher paid from the box: also known offline.
            await admin.CreateCashCollectionAsync(new CreateCashCollectionRequest([new(box, new CurrencyAmounts(39m), new CurrencyAmounts(20m))]));
            await SyncAsync();
            Assert.Equal(19m, await HeldAsync());
            Later();
            var voucher = (await admin.CreateVoucherAsync(new CreateVoucherRequest(
                VoucherPurpose.OtherPayment, box, Currency.Usd, 4m, PartyName: "Somebody", Reason: "Private"))).Item;
            await SyncAsync();
            station.Offline = true;
            Assert.False(await station.Api.Sync.SyncNowAsync()); // the PC notices
            Assert.Equal(15m, await HeldAsync());
            Assert.True((await station.Api.GetWorkplaceAsync()).IsProvisional);
            await using (var local = station.Api.Store.CreateContext())
            {
                var row = await local.CashMovements.SingleAsync(m => m.Number == voucher.Number && m.Amount == -4m);
                Assert.Equal(((string?)null, (int?)null, (int?)null), (row.Note, row.VoucherId, row.ShiftId)); // the bare amount
                Assert.DoesNotContain(await local.CashMovements.ToListAsync(), m => m.CashBoxId == AccountingIds.MainBox);
            }

            // Opened offline with 1 less: the PC says so at once, the server the same later.
            Later();
            var offline = await station.Api.OpenShiftAsync(new OpenShiftRequest("Cafeteria 7", Opening: new CurrencyAmounts(14m)));
            var shown = (await station.Api.GetShiftSummaryAsync(offline.Id)).Cash!;
            Assert.Equal((-1m, true), (shown.OpeningDifference?.Usd, shown.IsProvisional));
            station.Offline = false;
            await SyncAsync();
            var shiftId = (await admin.GetShiftsAsync(fx.Today, fx.Today, cashier.Id)).MaxBy(s => s.OpenedAt)!.Id;
            Assert.Equal((-1m, 14m), ((await admin.GetShiftSummaryAsync(shiftId)).Cash!.OpeningDifference?.Usd, (await admin.GetCashBoxesAsync()).Single(b => b.Id == box).Balance.Usd));
            Assert.Equal((14m, false), (await HeldAsync(), (await station.Api.GetWorkplaceAsync()).IsProvisional));

            // A movement whose shift is set later is still one row.
            Later();
            await using (var db = fx.CreateDbContext())
            {
                await db.CashMovements.Where(m => m.VoucherId == voucher.Id).ExecuteUpdateAsync(s => s.SetProperty(m => m.ShiftId, shiftId));
            }

            await SyncAsync();
            Assert.Equal(14m, await HeldAsync());
            output.WriteLine($"{await Compare.AssertSameAsync(fx, station)} cafeteria rows identical.");
        }
        finally
        {
            await station.DisposeAsync();
            station.DeleteFiles();
        }
    }

    /// <summary>
    /// A2: the till is offline with a sale of 50 the server does not know when management empties its box of 100. Not counted:
    /// the 50 are still there. Counted 150 and all taken: nothing is, and the collection shows + 50.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_box_emptied_while_its_till_is_offline_holds_what_was_not_counted(bool counted)
    {
        fx.Time.Set(TestTimeProvider.DefaultStart.AddDays(counted ? 9 : 8));
        var admin = await fx.AdminAsync();
        var (_, cashier) = await fx.StaffAsync(StaffRole.Cashier);
        var item = await admin.NewProductAsync(price: 50m, stock: 10);
        var section = await admin.CreateSectionAsync(new SaveSectionRequest("Kiosk " + counted, "كشك " + counted, AccountingIds.CafeteriaWarehouse));
        var box = (await admin.CreateCashBoxAsync(new SaveCashBoxRequest("Kiosk box " + counted, "صندوق الكشك " + counted, SectionId: section.Id))).Id;
        var station = await StationHarness.OpenAsync(fx, ModelScope.Cafeteria, "Cafeteria 8");
        void Later() => fx.Time.Advance(TimeSpan.FromMinutes(5));
        try
        {
            station.Api.SectionId = section.Id;
            await station.LoginAsync(cashier.Username!, ApiFactory.StaffPassword);
            await station.Api.OpenShiftAsync(new OpenShiftRequest("Cafeteria 8", Opening: new CurrencyAmounts(100m)));
            Assert.True(await station.Api.Sync.SyncNowAsync());
            Later();
            station.Offline = true;
            await station.Api.CreateSaleAsync(new CreateSaleRequest("Cafeteria 8", [new(item.Id, 1)]));
            Later();
            var line = counted ? new CashCollectionLineRequest(box, new CurrencyAmounts(150m), new CurrencyAmounts(150m)) : new CashCollectionLineRequest(box, Taken: new CurrencyAmounts(100m));
            var collection = (await admin.CreateCashCollectionAsync(new CreateCashCollectionRequest([line]))).Item;
            Assert.Equal(counted ? 50m : 0m, collection.Difference.Usd);
            Later();

            station.Offline = false;
            Assert.True(await station.Api.Sync.SyncNowAsync());
            Assert.Empty(station.Api.Sync.Attention);
            var left = counted ? 0m : 50m;
            Assert.Equal(left, (await admin.GetCashBoxesAsync()).Single(b => b.Id == box).Balance.Usd);
            Assert.Equal(left, (await station.Api.GetWorkplaceAsync()).CashBox.Balance.Usd);
            var shift = (await station.Api.GetCurrentShiftAsync())!;
            Assert.Equal(left, (await station.Api.GetShiftSummaryAsync(shift.Id)).Cash!.Expected.Usd);
            Assert.Equal(left, (await admin.GetShiftSummaryAsync(shift.Id)).Cash!.Expected.Usd);
            output.WriteLine($"{await Compare.AssertSameAsync(fx, station)} cafeteria rows identical.");
        }
        finally
        {
            await station.DisposeAsync();
            station.DeleteFiles();
        }
    }

    /// <summary>Cash belongs to the drawer of the PC it was paid at, not to the box of the shift its cashier has on another PC.</summary>
    [Fact]
    public async Task A_tills_cash_goes_to_its_own_box_although_its_cashier_has_a_shift_on_another_one()
    {
        fx.Time.Set(TestTimeProvider.DefaultStart.AddDays(4));
        var admin = await fx.AdminAsync();
        var (online, cashier) = await fx.StaffAsync(StaffRole.Cashier);
        var item = await admin.NewProductAsync(price: 3m, stock: 10);
        await admin.StockInAsync(new StockInRequest(item.Id, 4, WarehouseId: AccountingIds.BarWarehouse));
        var other = (await admin.CreateCashBoxAsync(new SaveCashBoxRequest("Second till", "صندوق", SectionId: AccountingIds.CafeteriaSection))).Id;
        var elsewhere = await online.OpenShiftAsync(new OpenShiftRequest("Second till", Opening: CurrencyAmounts.Zero, CashBoxId: other));
        fx.Time.Advance(TimeSpan.FromMinutes(5));
        var station = await StationHarness.OpenAsync(fx, ModelScope.Cafeteria, "Bar 2");
        try
        {
            station.Api.SectionId = AccountingIds.BarSection;
            await station.LoginAsync(cashier.Username!, ApiFactory.StaffPassword);
            Assert.Null(await station.Api.GetCurrentShiftAsync()); // no shift on this PC's box yet
            station.Offline = true;
            var local = await station.Api.CreateSaleAsync(new CreateSaleRequest("Bar 2", [new(item.Id, 1)]));
            Assert.Equal(AccountingIds.BarBox, local.CashBoxId);

            station.Offline = false;
            Assert.True(await station.Api.Sync.SyncNowAsync());
            Assert.Empty(station.Api.Sync.Attention);
            var sale = await admin.GetSaleAsync(Assert.Single(await admin.GetSalesAsync(fx.Today, fx.Today, cashier.Id)).Id);
            Assert.Equal(AccountingIds.BarBox, sale.CashBoxId);
            Assert.NotEqual(elsewhere.Id, sale.ShiftId);
            Assert.Equal(0m, (await admin.GetCashBoxesAsync()).Single(b => b.Id == other).Balance.Usd);
            output.WriteLine($"{await Compare.AssertSameAsync(fx, station)} cafeteria rows identical.");
        }
        finally
        {
            await station.DisposeAsync();
            station.DeleteFiles();
        }
    }

    /// <summary>What a v0.8 till had queued: a shift, a sale and a close without any A1 field.</summary>
    [Fact]
    public async Task Work_queued_by_an_older_app_is_applied_with_the_cafeterias_box_and_warehouse_also_in_a_closed_month()
    {
        fx.Time.Set(new DateTimeOffset(2027, 1, 1, 1, 0, 0, TimeSpan.Zero)); // work of the evening before, in a month that is over
        var day = new DateOnly(2026, 12, 31);
        var admin = await fx.AdminAsync();
        var (client, cashier) = await fx.StaffAsync(StaffRole.Cashier);
        var item = await admin.NewProductAsync(price: 3m, stock: 10);
        await admin.CloseMonthAsync(day.Year, day.Month, new MonthCloseRequest());
        try
        {
            var at = fx.Time.GetUtcNow().UtcDateTime.AddHours(-2);
            SyncOperationDto Op(string kind, int minutes, string json) =>
                new(Guid.NewGuid(), kind, at.AddMinutes(minutes), cashier.Id, true, System.Text.Json.JsonDocument.Parse(json).RootElement.Clone());
            var response = await client.PushSyncAsync(new SyncPushRequest("old-till", "Old till", SyncScopeNames.Cafeteria,
            [
                Op(SyncOpKinds.ShiftOpen, 0, """{"station":"Old till","openingCash":5}"""),
                Op(SyncOpKinds.SaleCreate, 5, $$"""{"sale":{"station":"Old till","lines":[{"productId":{{item.Id}},"quantity":2}]},"localNumber":"O-1"}"""),
                Op(SyncOpKinds.ShiftClose, 30, """{"close":{"closingCash":11}}"""),
            ]));
            Assert.All(response.Results, r => Assert.Equal(SyncOpStatus.Applied, r.Status));

            var sale = await admin.GetSaleAsync(Assert.Single(await admin.GetSalesAsync(day, day, cashier.Id)).Id);
            Assert.Equal((3, 4, 3), (sale.SectionId, sale.CashBoxId, sale.WarehouseId));
            var shift = await admin.GetShiftSummaryAsync(sale.ShiftId!.Value);
            Assert.Equal((4, 11m, 0m), (shift.Shift.CashBoxId, shift.ExpectedCash, shift.CashDifference));
            Assert.Contains(await admin.GetAlertsAsync(), a => a.Kind == AlertKinds.LateInClosedMonth);
        }
        finally
        {
            await admin.ReopenMonthAsync(day.Year, day.Month, new MonthCloseRequest());
        }
    }
}
