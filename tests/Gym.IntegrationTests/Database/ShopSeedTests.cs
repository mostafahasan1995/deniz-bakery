namespace Gym.IntegrationTests.Database;

/// <summary>What a new Deniz database starts with (the product's seeds; the other tests use the gym's).</summary>
public sealed class ShopSeedTests : IAsyncLifetime
{
    private readonly TestDatabase database = TestDatabase.Create();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await database.DisposeAsync();

    [Fact]
    public async Task A_new_database_is_the_shops_and_the_seeding_never_repeats()
    {
        await using (var db = database.CreateContext())
        {
            await new DatabaseInitializer(db) { SeedsGym = false }.InitializeAsync();
        }

        await using (var db = database.CreateContext())
        {
            Assert.Equal(GymSettings.DefaultGymName, (await db.Settings.SingleAsync()).GymName);

            var positions = await db.Positions.OrderBy(p => p.SortOrder).ToListAsync();
            Assert.Equal(["إداري", "بائع", "عامل", "شيف عام", "شيف مساعد 1", "شيف مساعد 2"], positions.Select(p => p.NameAr));
            var terms = await db.PositionTerms.ToDictionaryAsync(t => t.PositionId);
            Assert.Equal([208, 208, 208, 260, 260, 260], positions.Select(p => terms[p.Id].MonthlyHours));

            var shifts = await db.WorkShifts.OrderBy(s => s.SortOrder).ToListAsync();
            Assert.Equal(
                [(new TimeOnly(7, 0), new TimeOnly(17, 0)), (new TimeOnly(7, 0), new TimeOnly(15, 0)), (new TimeOnly(15, 0), new TimeOnly(23, 0))],
                shifts.Select(s => (s.Start, s.End)));

            Assert.Equal(["المعمل", "الصالة"], (await db.Sections.Where(s => s.IsActive).OrderBy(s => s.SortOrder).ToListAsync()).Select(s => s.NameAr));
            Assert.Equal(AccountingIds.MainWarehouse, (await db.Sections.SingleAsync(s => s.Id == AccountingIds.BarSection)).WarehouseId);
            Assert.Equal([AccountingIds.MainWarehouse, AccountingIds.CafeteriaWarehouse], await db.Warehouses.Where(w => w.IsActive).OrderBy(w => w.Id).Select(w => w.Id).ToListAsync());
            var boxes = await db.CashBoxes.Where(b => b.IsActive).OrderBy(b => b.Id).ToListAsync();
            Assert.DoesNotContain(boxes, b => b.Id == AccountingIds.ReceptionBox);
            Assert.Equal("صندوق الصالة", boxes.Single(b => b.Id == AccountingIds.CafeteriaBox).NameAr);

            // The manager renames and changes things: a restart of the service keeps them.
            shifts[0].End = new TimeOnly(18, 0);
            boxes.Single(b => b.Id == AccountingIds.CafeteriaBox).NameAr = "صندوق البيع";
            (await db.Settings.SingleAsync()).GymName = "فرع ثان";
            await db.SaveChangesAsync();
        }

        await using (var db = database.CreateContext())
        {
            await new DatabaseInitializer(db) { SeedsGym = false }.InitializeAsync();
        }

        await using (var db = database.CreateContext())
        {
            Assert.Equal(6, await db.Positions.CountAsync());
            Assert.Equal(new TimeOnly(18, 0), (await db.WorkShifts.OrderBy(s => s.SortOrder).FirstAsync()).End);
            Assert.Equal("صندوق البيع", (await db.CashBoxes.SingleAsync(b => b.Id == AccountingIds.CafeteriaBox)).NameAr);
            Assert.Equal("فرع ثان", (await db.Settings.SingleAsync()).GymName);
        }
    }
}
