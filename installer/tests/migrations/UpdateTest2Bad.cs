using Gym.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gym.Infrastructure.UpdateTests;

/// <summary>Only in the test build 0.8.103: changes the gym's data for good (outside the transaction), then the next one fails.</summary>
[DbContext(typeof(GymDbContext))]
[Migration("20990102000000_UpdateTestDamage")]
public sealed class UpdateTestDamage : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("UPDATE members SET first_name = 'DAMAGED';", suppressTransaction: true);
}

[DbContext(typeof(GymDbContext))]
[Migration("20990103000000_UpdateTestFailure")]
public sealed class UpdateTestFailure : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("SELECT 1 / 0;");
}
