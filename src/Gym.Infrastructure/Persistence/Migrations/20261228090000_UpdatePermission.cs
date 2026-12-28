using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gym.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UpdatePermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Hand-written SQL: everybody gets the update button until the manager takes it away (no table changed).
            migrationBuilder.Sql("""
                INSERT INTO position_permissions (position_id, name, granted_at)
                SELECT p.id, 'system.update', now() FROM positions p
                WHERE p.code IS DISTINCT FROM 'administrator'
                  AND NOT EXISTS (SELECT 1 FROM position_permissions x WHERE x.position_id = p.id AND x.name = 'system.update');
                INSERT INTO staff_permissions (staff_id, name, granted, set_at)
                SELECT s.id, 'system.update', true, now() FROM staff s
                WHERE s.position_id IS NULL AND s.username IS NOT NULL AND s.role IS DISTINCT FROM 'Admin'
                  AND NOT EXISTS (SELECT 1 FROM staff_permissions x WHERE x.staff_id = s.id AND x.name = 'system.update');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM position_permissions WHERE name = 'system.update'; DELETE FROM staff_permissions WHERE name = 'system.update';");
        }
    }
}
