using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gym.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AccountingPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A1 hand-written SQL: the two everyday permissions follow the ones each login has (no table changed).
            AccountingMigrationSql.PermissionsUp(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            AccountingMigrationSql.PermissionsDown(migrationBuilder);
        }
    }
}
