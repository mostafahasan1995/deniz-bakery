using Microsoft.EntityFrameworkCore.Migrations;

namespace Gym.Infrastructure.Persistence;

/// <summary>
/// The hand-written SQL of the accounting migrations (A1, docs/PLAN.md "Accounting (A1)"), kept out of the generated files
/// like <see cref="H2MigrationSql"/>.
/// </summary>
internal static partial class AccountingMigrationSql
{
    /// <summary>
    /// The two everyday permissions of A1 follow the ones a login already has, so nobody loses anything at the upgrade:
    /// who opens the Reception app may open and close the reception's box, who sells in the cafeteria may sell on account.
    /// The positions and the exceptions per staff member (grants and denies) both. A new database has no positions yet: the
    /// initializer seeds them with the same sets.
    /// </summary>
    public static void PermissionsUp(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        foreach (var (name, like) in new[] { ("reception.shift", "app.reception"), ("cafeteria.on-account", "cafeteria.sell") })
        {
            migrationBuilder.Sql($"""
                INSERT INTO position_permissions (position_id, name, granted_at)
                SELECT p.position_id, '{name}', now() FROM position_permissions p
                WHERE p.name = '{like}'
                  AND NOT EXISTS (SELECT 1 FROM position_permissions x WHERE x.position_id = p.position_id AND x.name = '{name}');
                """);
            migrationBuilder.Sql($"""
                INSERT INTO staff_permissions (staff_id, name, granted, set_at)
                SELECT s.staff_id, '{name}', s.granted, now() FROM staff_permissions s
                WHERE s.name = '{like}'
                  AND NOT EXISTS (SELECT 1 FROM staff_permissions x WHERE x.staff_id = s.staff_id AND x.name = '{name}');
                """);
        }
    }

    private static readonly string[] SyncedTables = ["sections", "cash_boxes", "cash_movements", "warehouses", "people"];

    /// <summary>
    /// The built-in warehouses, sections and boxes with their fixed ids (<see cref="AccountingIds"/>). Right after the tables
    /// are made and before the foreign keys: every old stock movement and count is in the cafeteria warehouse (id 3).
    /// </summary>
    public static void SeedUp(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            INSERT INTO warehouses (id, code, name_en, name_ar, is_main, sort_order, is_active) VALUES
              (1, 'main', 'Main warehouse', 'المستودع الرئيسي', true, 1, true),
              (2, 'bar', 'Bar warehouse', 'مستودع البار', false, 2, true),
              (3, 'cafeteria', 'Cafeteria warehouse', 'مستودع الكافتيريا', false, 3, true);
            INSERT INTO sections (id, code, name_en, name_ar, warehouse_id, sort_order, is_active) VALUES
              (1, 'reception', 'Reception', 'الاستقبال', NULL, 1, true),
              (2, 'bar', 'Bar', 'البار', 2, 2, true),
              (3, 'cafeteria', 'Cafeteria', 'الكافتيريا', 3, 3, true);
            INSERT INTO cash_boxes (id, code, name_en, name_ar, kind, section_id, is_active) VALUES
              (1, 'main', 'Main box', 'الصندوق الرئيسي', 'Cash', NULL, true),
              (2, 'reception', 'Reception box', 'صندوق الاستقبال', 'Cash', 1, true),
              (3, 'bar', 'Bar box', 'صندوق البار', 'Cash', 2, true),
              (4, 'cafeteria', 'Cafeteria box', 'صندوق الكافتيريا', 'Cash', 3, true),
              (5, 'bank', 'Bank', 'البنك', 'Bank', NULL, true);
            SELECT setval(pg_get_serial_sequence('warehouses', 'id'), 3), setval(pg_get_serial_sequence('sections', 'id'), 3),
                   setval(pg_get_serial_sequence('cash_boxes', 'id'), 5);
            """);
    }

    /// <summary>
    /// The end of the migration: the shifts that are open now work on the cafeteria box (their opening stays the one typed
    /// amount; the closed ones stay as they were), every expense gets the rate of its day (the newest one entered for it or
    /// before, else the first one after), and the new synced tables get the sync triggers.
    /// </summary>
    public static void FinishUp(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            UPDATE shifts SET cash_box_id = 4 WHERE closed_at IS NULL;
            UPDATE expenses e SET exchange_rate = (
                SELECT r.syp_per_usd FROM exchange_rates r
                ORDER BY (r.date <= e.date) DESC, CASE WHEN r.date <= e.date THEN r.entered_at END DESC NULLS LAST, r.entered_at, r.id DESC
                LIMIT 1);
            """);
        H2MigrationSql.AddSyncTriggers(migrationBuilder, SyncedTables);

        // The seeded rows were made before the triggers: they get their change versions now, so the stations download them.
        migrationBuilder.Sql("UPDATE warehouses SET is_active = is_active; UPDATE sections SET is_active = is_active; UPDATE cash_boxes SET is_active = is_active;");
    }

    public static void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        H2MigrationSql.DropSyncTriggers(migrationBuilder, SyncedTables);
    }

    /// <summary>
    /// A2: the stations also get what moved in a section's own cash box while no shift was open. The rows made before that
    /// are written once more, so they get a new change version and a station already in sync downloads them.
    /// </summary>
    public static void DrawersUp(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            UPDATE cash_movements m SET amount = m.amount
            FROM cash_boxes b
            WHERE b.id = m.cash_box_id AND m.shift_id IS NULL AND b.id <> 1 AND b.kind = 'Cash' AND b.section_id IS NOT NULL;
            """);
    }

    /// <summary>A2: the permission is gone with the version that knew it.</summary>
    public static void DrawersDown(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("DELETE FROM position_permissions WHERE name = 'cafeteria.refund'; DELETE FROM staff_permissions WHERE name = 'cafeteria.refund';");
    }

    public static void PermissionsDown(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("DELETE FROM position_permissions WHERE name IN ('reception.shift', 'cafeteria.on-account') OR name LIKE 'accounting.%';");
        migrationBuilder.Sql("DELETE FROM staff_permissions WHERE name IN ('reception.shift', 'cafeteria.on-account') OR name LIKE 'accounting.%';");
    }
}
