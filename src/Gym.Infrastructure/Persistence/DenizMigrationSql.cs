using Microsoft.EntityFrameworkCore.Migrations;

namespace Gym.Infrastructure.Persistence;

/// <summary>The hand-written SQL of the DenizSelling migration: the sync triggers of the new synced table, and the new everyday permission.</summary>
internal static class DenizMigrationSql
{
    /// <summary>Who sells may take cake orders (a new database gets it from the positions' first sets).</summary>
    private static readonly string[] LikeSelling = ["cafeteria.orders"];

    /// <summary>The cashier records the supplier bills and the vouchers.</summary>
    private static readonly string[] ForCashier = ["accounting.purchases", "accounting.vouchers"];

    public static void Up(MigrationBuilder migrationBuilder)
    {
        H2MigrationSql.AddSyncTriggers(migrationBuilder, "product_options");
        foreach (var name in LikeSelling)
        {
            migrationBuilder.Sql($"""
                INSERT INTO position_permissions (position_id, name, granted_at)
                SELECT p.position_id, '{name}', now() FROM position_permissions p
                WHERE p.name = 'cafeteria.sell'
                  AND NOT EXISTS (SELECT 1 FROM position_permissions x WHERE x.position_id = p.position_id AND x.name = '{name}');
                INSERT INTO staff_permissions (staff_id, name, granted, set_at)
                SELECT s.staff_id, '{name}', s.granted, now() FROM staff_permissions s
                WHERE s.name = 'cafeteria.sell'
                  AND NOT EXISTS (SELECT 1 FROM staff_permissions x WHERE x.staff_id = s.staff_id AND x.name = '{name}');
                """);
        }

        foreach (var name in ForCashier)
        {
            migrationBuilder.Sql($"""
                INSERT INTO position_permissions (position_id, name, granted_at)
                SELECT p.id, '{name}', now() FROM positions p
                WHERE p.code = 'cashier'
                  AND NOT EXISTS (SELECT 1 FROM position_permissions x WHERE x.position_id = p.id AND x.name = '{name}');
                INSERT INTO staff_permissions (staff_id, name, granted, set_at)
                SELECT s.staff_id, '{name}', true, now() FROM staff_permissions s
                WHERE s.name = 'cafeteria.sell' AND s.granted
                  AND NOT EXISTS (SELECT 1 FROM staff_permissions x WHERE x.staff_id = s.staff_id AND x.name = '{name}');
                """);
        }
    }

    public static void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var name in LikeSelling)
        {
            migrationBuilder.Sql($"DELETE FROM position_permissions WHERE name = '{name}'; DELETE FROM staff_permissions WHERE name = '{name}';");
        }
    }
}
