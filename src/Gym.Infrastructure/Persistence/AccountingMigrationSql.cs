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

    public static void PermissionsDown(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("DELETE FROM position_permissions WHERE name IN ('reception.shift', 'cafeteria.on-account') OR name LIKE 'accounting.%';");
        migrationBuilder.Sql("DELETE FROM staff_permissions WHERE name IN ('reception.shift', 'cafeteria.on-account') OR name LIKE 'accounting.%';");
    }
}
