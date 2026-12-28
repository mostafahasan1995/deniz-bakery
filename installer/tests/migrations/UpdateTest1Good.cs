using Gym.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gym.Infrastructure.UpdateTests;

/// <summary>Only in the test builds 0.8.102 and 0.8.103 (build.yml, "update-build"): a migration that works.</summary>
[DbContext(typeof(GymDbContext))]
[Migration("20990101000000_UpdateTestGood")]
public sealed class UpdateTestGood : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("CREATE TABLE update_test (note text NOT NULL); INSERT INTO update_test VALUES ('good');");
}
