using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Gym.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AccountingA2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "cost_amount",
                table: "stock_document_lines",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cost_currency",
                table: "stock_document_lines",
                type: "character varying(8)",
                maxLength: 8,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cost_rate",
                table: "stock_document_lines",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "from_section_id",
                table: "stock_document_lines",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "to_section_id",
                table: "stock_document_lines",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "unit_cost",
                table: "stock_document_lines",
                type: "numeric(22,8)",
                precision: 22,
                scale: 8,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "collection_id",
                table: "cash_movements",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "cash_collections",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    number = table.Column<long>(type: "bigint", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    to_box_id = table.Column<int>(type: "integer", nullable: false),
                    taken_by_id = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    created_by_id = table.Column<int>(type: "integer", nullable: false),
                    cancelled_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    cancelled_by_id = table.Column<int>(type: "integer", nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cash_collections", x => x.id);
                    table.ForeignKey(
                        name: "fk_cash_collections_cash_boxes_to_box_id",
                        column: x => x.to_box_id,
                        principalTable: "cash_boxes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cash_collections_staff_cancelled_by_id",
                        column: x => x.cancelled_by_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cash_collections_staff_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cash_collections_staff_taken_by_id",
                        column: x => x.taken_by_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cash_collection_lines",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    collection_id = table.Column<int>(type: "integer", nullable: false),
                    cash_box_id = table.Column<int>(type: "integer", nullable: false),
                    balance_usd = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    balance_syp = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    was_counted = table.Column<bool>(type: "boolean", nullable: false),
                    counted_usd = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    counted_syp = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    taken_usd = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    taken_syp = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    staff_id = table.Column<int>(type: "integer", nullable: true),
                    shift_id = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cash_collection_lines", x => x.id);
                    table.CheckConstraint("ck_cash_collection_lines_taken", "taken_usd >= 0 AND taken_syp >= 0");
                    table.ForeignKey(
                        name: "fk_cash_collection_lines_cash_boxes_cash_box_id",
                        column: x => x.cash_box_id,
                        principalTable: "cash_boxes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cash_collection_lines_cash_collections_collection_id",
                        column: x => x.collection_id,
                        principalTable: "cash_collections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_cash_collection_lines_shifts_shift_id",
                        column: x => x.shift_id,
                        principalTable: "shifts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cash_collection_lines_staff_staff_id",
                        column: x => x.staff_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_stock_document_lines_from_section_id",
                table: "stock_document_lines",
                column: "from_section_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_document_lines_to_section_id",
                table: "stock_document_lines",
                column: "to_section_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_movements_collection_id",
                table: "cash_movements",
                column: "collection_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_collection_lines_cash_box_id",
                table: "cash_collection_lines",
                column: "cash_box_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_collection_lines_shift_id",
                table: "cash_collection_lines",
                column: "shift_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_collection_lines_staff_id",
                table: "cash_collection_lines",
                column: "staff_id");

            migrationBuilder.CreateIndex(
                name: "ux_cash_collection_lines_box",
                table: "cash_collection_lines",
                columns: new[] { "collection_id", "cash_box_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cash_collections_cancelled_by_id",
                table: "cash_collections",
                column: "cancelled_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_collections_created_by_id",
                table: "cash_collections",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_collections_date",
                table: "cash_collections",
                column: "date");

            migrationBuilder.CreateIndex(
                name: "ix_cash_collections_taken_by_id",
                table: "cash_collections",
                column: "taken_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_collections_to_box_id",
                table: "cash_collections",
                column: "to_box_id");

            migrationBuilder.CreateIndex(
                name: "ux_cash_collections_number",
                table: "cash_collections",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_cash_collections_request",
                table: "cash_collections",
                column: "request_id",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_stock_document_lines_sections_from_section_id",
                table: "stock_document_lines",
                column: "from_section_id",
                principalTable: "sections",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_stock_document_lines_sections_to_section_id",
                table: "stock_document_lines",
                column: "to_section_id",
                principalTable: "sections",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // Hand-written: the stations also need what moved in the drawers between two shifts.
            AccountingMigrationSql.DrawersUp(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            AccountingMigrationSql.DrawersDown(migrationBuilder);

            migrationBuilder.DropForeignKey(
                name: "fk_stock_document_lines_sections_from_section_id",
                table: "stock_document_lines");

            migrationBuilder.DropForeignKey(
                name: "fk_stock_document_lines_sections_to_section_id",
                table: "stock_document_lines");

            migrationBuilder.DropTable(
                name: "cash_collection_lines");

            migrationBuilder.DropTable(
                name: "cash_collections");

            migrationBuilder.DropIndex(
                name: "ix_stock_document_lines_from_section_id",
                table: "stock_document_lines");

            migrationBuilder.DropIndex(
                name: "ix_stock_document_lines_to_section_id",
                table: "stock_document_lines");

            migrationBuilder.DropIndex(
                name: "ix_cash_movements_collection_id",
                table: "cash_movements");

            migrationBuilder.DropColumn(
                name: "cost_amount",
                table: "stock_document_lines");

            migrationBuilder.DropColumn(
                name: "cost_currency",
                table: "stock_document_lines");

            migrationBuilder.DropColumn(
                name: "cost_rate",
                table: "stock_document_lines");

            migrationBuilder.DropColumn(
                name: "from_section_id",
                table: "stock_document_lines");

            migrationBuilder.DropColumn(
                name: "to_section_id",
                table: "stock_document_lines");

            migrationBuilder.DropColumn(
                name: "unit_cost",
                table: "stock_document_lines");

            migrationBuilder.DropColumn(
                name: "collection_id",
                table: "cash_movements");
        }
    }
}
