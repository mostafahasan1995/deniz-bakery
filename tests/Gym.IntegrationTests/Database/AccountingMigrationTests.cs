using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gym.IntegrationTests.Database;

/// <summary>
/// A1 on a database as v0.8.0 left it (sales, stock movements, an open shift, a closed one, expenses, a paid payroll): every
/// row stays, the stock is in the cafeteria warehouse, the totals and the open shift are the same, and the shift is
/// closed with the new rules.
/// </summary>
public sealed class AccountingMigrationTests : IAsyncLifetime
{
    /// <summary>The last migration of v0.8.0.</summary>
    private const string LastV08Migration = "20261210002832_StaffPhotos";

    private static readonly DateTimeOffset Now = new(2026, 12, 20, 15, 0, 0, TimeSpan.Zero);

    private readonly TestDatabase database = TestDatabase.Create();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await database.DisposeAsync();

    [Fact]
    public async Task A_v08_database_keeps_its_stock_totals_and_open_shift()
    {
        await using (var db = database.CreateContext())
        {
            await db.GetService<IMigrator>().MigrateAsync(LastV08Migration);
            var seed = $"""
                INSERT INTO staff (id, full_name, type, is_active, security_stamp, created_at) VALUES
                  (900, 'Cashier', 'Cashier', true, gen_random_uuid(), now()), (901, 'Manager', 'Admin', true, gen_random_uuid(), now());
                INSERT INTO product_categories (id, name_en, name_ar, sort_order, is_active) VALUES (1, 'Drinks', 'مشروبات', 1, true);
                INSERT INTO products (id, name_en, name_ar, category_id, price, min_stock, is_active, created_at, updated_at) VALUES
                  (1, 'Water', 'ماء', 1, 2, 5, true, now(), now()), (2, 'Juice', 'عصير', 1, 3, 0, true, now(), now());
                SELECT setval(pg_get_serial_sequence('products', 'id'), 20), setval(pg_get_serial_sequence('product_categories', 'id'), 20);
                INSERT INTO shifts (id, cashier_id, station, opened_at, closed_at, opening_cash, closing_cash, closed_offline) VALUES
                  (1, 900, 'Till', '2026-12-19 08:00Z', '2026-12-19 16:00Z', 10, 16, false), (2, 900, 'Till', '2026-12-20 08:00Z', NULL, 20, NULL, false);
                SELECT setval(pg_get_serial_sequence('shifts', 'id'), 20);
                INSERT INTO sales (id, station, cashier_id, shift_id, at, total, paid_amount) VALUES
                  (1, 'Till', 900, 1, '2026-12-19 09:00Z', 6, 6), (2, 'Till', 900, 2, '2026-12-20 09:00Z', 4, 4), (3, 'Till', 900, 2, '2026-12-20 10:00Z', 3, 3);
                SELECT setval(pg_get_serial_sequence('sales', 'id'), 20);
                INSERT INTO sale_lines (sale_id, product_id, quantity, unit_price, line_total) VALUES (1, 1, 3, 2, 6), (2, 1, 2, 2, 4), (3, 2, 1, 3, 3);
                INSERT INTO stock_movements (product_id, quantity, type, sale_id, staff_id, at) VALUES
                  (1, 12, 'StockIn', NULL, 900, '2026-12-18 09:00Z'), (2, 4, 'StockIn', NULL, 900, '2026-12-18 09:00Z'),
                  (1, -3, 'Sale', 1, 900, '2026-12-19 09:00Z'), (1, -2, 'Sale', 2, 900, '2026-12-20 09:00Z'), (2, -1, 'Sale', 3, 900, '2026-12-20 10:00Z');
                INSERT INTO expense_categories (id, code, name_en, name_ar, sort_order, is_active) VALUES
                  (1, '{ExpenseCategoryCodes.Salaries}', 'Salaries', 'رواتب', 1, true), (2, NULL, 'Rent', 'إيجار', 2, true);
                SELECT setval(pg_get_serial_sequence('expense_categories', 'id'), 20);
                INSERT INTO exchange_rates (date, syp_per_usd, entered_by_id, entered_at, kept) VALUES
                  ('2026-12-01', 13000, 901, '2026-12-01 08:00Z', false), ('2026-12-10', 26000, 901, '2026-12-10 08:00Z', false);
                INSERT INTO payroll_runs (id, year, month, currency, paid_on, paid_at, paid_by_id) VALUES (1, 2026, 11, 'Usd', '2026-12-01', '2026-12-01 09:00Z', 901);
                INSERT INTO payroll_lines (run_id, staff_id, staff_name, monthly_salary, monthly_hours, overtime_multiplier, employed_days, days_in_month, base_salary,
                    allowance, overtime_minutes, overtime_pay, bonuses, deductions, penalty_deductions, absence_days, absence_deduction, unpaid_leave_days,
                    unpaid_leave_deduction, rule_allowances, rule_deductions, target_minutes, worked_minutes, notices) VALUES
                  (1, 900, 'Cashier', 200, 208, 1.5, 30, 30, 200, 0, 0, 0, 10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, '');
                INSERT INTO expenses (category_id, date, amount, currency, created_by_id, created_at, payroll_run_id) VALUES
                  (1, '2026-12-01', 210, 'Usd', 901, '2026-12-01 09:00Z', 1), (2, '2026-12-05', 90, 'Usd', 901, '2026-12-05 09:00Z', NULL),
                  (2, '2026-11-20', 26000, 'Syp', 901, '2026-12-01 09:00Z', NULL), (2, '2026-12-06', 1300000, 'Syp', 901, '2026-12-15 09:00Z', NULL);
                UPDATE payroll_runs SET expense_id = (SELECT id FROM expenses WHERE payroll_run_id = 1);
                """;
            await db.Database.ExecuteSqlRawAsync(seed); // test data only
        }

        await using (var db = database.CreateContext())
        {
            await new DatabaseInitializer(db).InitializeAsync();
        }

        await using var check = database.CreateContext();
        Assert.Empty(await check.Database.GetPendingMigrationsAsync());
        Assert.Equal((3, 5, 2, 4, 1, 1), (
            await check.Sales.CountAsync(), await check.StockMovements.CountAsync(), await check.Shifts.CountAsync(), await check.Expenses.CountAsync(),
            await check.PayrollRuns.CountAsync(), await check.PayrollLines.CountAsync()));

        // Stock: the same quantities, all in the cafeteria warehouse; every item is for sale, tracked, by the piece.
        var clock = new GymClock(new TestTimeProvider(Now));
        var stock = new StockService(check, clock) { WarehouseId = AccountingIds.CafeteriaWarehouse };
        Assert.Equal(new[] { (2, 3m), (1, 7m) }, (await stock.GetLevelsAsync(null, false)).Select(l => (l.ProductId, l.Stock)));
        Assert.All(await check.Products.ToListAsync(), p => Assert.Equal((ProductUnit.Piece, true, true), (p.Unit, p.IsForSale, p.TracksStock)));

        // Each old expense has the rate of its day (the first one after, before any rate), so 1,300,000 pounds stay 100 dollars.
        Assert.Equal(
            new[] { (new DateOnly(2026, 11, 20), (decimal?)13_000m), (new DateOnly(2026, 12, 1), 13_000m), (new DateOnly(2026, 12, 5), 13_000m), (new DateOnly(2026, 12, 6), 13_000m) },
            (await check.Expenses.OrderBy(x => x.Date).ToListAsync()).Select(x => (x.Date, x.ExchangeRate)));

        // Totals.
        var settings = new SettingsService(check, clock);
        var currencies = new CurrencyService(check, clock);
        var profit = await new FinanceService(check, clock, settings, currencies).ProfitAsync(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));
        Assert.Equal((13m, 400m, 0m, 0m, -387m), (profit.Cafeteria, profit.Expenses, profit.Purchases, profit.Refunds, profit.Profit));
        var sections = await new SectionReportService(check, clock, settings, currencies).ProfitAsync(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));
        Assert.Equal((13m, 210m, -387m), (sections.Sections.Single(s => s.SectionId == AccountingIds.CafeteriaSection).Sales, sections.Salaries, sections.Profit));

        // The open shift works on the cafeteria's box; its close expects the sales from before and after the upgrade.
        var shifts = new ShiftService(check, clock, settings, currencies);
        var open = await shifts.GetSummaryAsync(2, 900, false);
        Assert.Equal((AccountingIds.CafeteriaBox, 27m), (open.Shift.CashBoxId, open.ExpectedCash));
        await new SalesService(check, clock, new StockService(check, clock), new ExchangeRateService(check, clock, settings))
            .CreateAsync(new CreateSaleRequest("Till", [new(1, 1)]), 900);
        var closed = await shifts.CloseAsync(2, new CloseShiftRequest(28m), 900, false);
        Assert.Equal((29m, -1m), (closed.ExpectedCash, closed.CashDifference));
        Assert.Equal(28m, (await new CashBook(check, clock).BalanceAsync(AccountingIds.CafeteriaBox)).Usd);

        // The shift closed before the upgrade reads as it did.
        var old = await shifts.GetSummaryAsync(1, 900, false);
        Assert.Equal((16m, 0m), (old.ExpectedCash, old.CashDifference));
    }

    /// <summary>A2: a station already in sync gets the older movements of its drawer that no shift had, and still none of the main box.</summary>
    [Fact]
    public async Task What_moved_in_a_drawer_between_two_shifts_is_sent_to_the_stations_after_the_upgrade()
    {
        await using var db = database.CreateContext();
        await db.GetService<IMigrator>().MigrateAsync("20261227151925_Accounting");
        var seed = """
            INSERT INTO staff (id, full_name, type, is_active, security_stamp, created_at) VALUES (900, 'Manager', 'Admin', true, gen_random_uuid(), now());
            INSERT INTO cash_movements (id, cash_box_id, day, at, type, currency, amount, staff_id) VALUES
              (1, 4, '2026-12-19', '2026-12-19 08:00Z', 'TransferOut', 'Usd', -30, 900), (2, 1, '2026-12-19', '2026-12-19 08:00Z', 'TransferIn', 'Usd', 30, 900);
            """;
        await db.Database.ExecuteSqlRawAsync(seed); // test data only
        var (drawer, main) = (await VersionAsync(1), await VersionAsync(2));

        await db.Database.MigrateAsync();

        Assert.True(await VersionAsync(1) > Math.Max(drawer, main));
        Assert.Equal(main, await VersionAsync(2));
        Assert.Equal((-30m, 30m), ((await db.CashMovements.SingleAsync(m => m.Id == 1)).Amount, (await db.CashMovements.SingleAsync(m => m.Id == 2)).Amount));

        Task<long> VersionAsync(long id) => db.Database.SqlQuery<long>($"SELECT row_version AS \"Value\" FROM cash_movements WHERE id = {id}").SingleAsync();
    }

    [Fact]
    public async Task The_migration_goes_down_and_up_again()
    {
        await using var db = database.CreateContext();
        await db.Database.MigrateAsync();
        await db.GetService<IMigrator>().MigrateAsync(LastV08Migration);
        await db.Database.MigrateAsync();
        Assert.Equal(new[] { 1, 2, 3 }, await db.Warehouses.OrderBy(w => w.Id).Select(w => w.Id).ToListAsync());
    }
}
