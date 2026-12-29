using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Gym.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DenizSelling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "paid_now",
                table: "sales",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "option_id",
                table: "sale_lines",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "option_name",
                table: "sale_lines",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "pack_quantity",
                table: "sale_lines",
                type: "numeric(14,3)",
                precision: 14,
                scale: 3,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<decimal>(
                name: "unrecorded",
                table: "sale_lines",
                type: "numeric(14,3)",
                precision: 14,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<long>(
                name: "sale_line_id",
                table: "refund_lines",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "icon",
                table: "products",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "wholesale_price",
                table: "products",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_trader",
                table: "people",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "product_options",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    product_id = table.Column<int>(type: "integer", nullable: false),
                    name_en = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name_ar = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false),
                    price = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    wholesale_price = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    row_version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_product_options", x => x.id);
                    table.CheckConstraint("ck_product_options_values", "quantity > 0 AND price >= 0 AND wholesale_price >= 0");
                    table.ForeignKey(
                        name: "fk_product_options_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cake_orders",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    number = table.Column<long>(type: "bigint", nullable: false),
                    person_id = table.Column<int>(type: "integer", nullable: false),
                    customer_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    phone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    product_id = table.Column<int>(type: "integer", nullable: false),
                    option_id = table.Column<int>(type: "integer", nullable: true),
                    option_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    pack_quantity = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false),
                    people = table.Column<int>(type: "integer", nullable: true),
                    cake_text = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    due_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    price = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    price_currency = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    deposit = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    deposit_voucher_id = table.Column<int>(type: "integer", nullable: true),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by_id = table.Column<int>(type: "integer", nullable: false),
                    closed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    closed_by_id = table.Column<int>(type: "integer", nullable: true),
                    sale_id = table.Column<long>(type: "bigint", nullable: true),
                    payback_voucher_id = table.Column<int>(type: "integer", nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cake_orders", x => x.id);
                    table.CheckConstraint("ck_cake_orders_amounts", "price >= 0 AND deposit >= 0 AND pack_quantity >= 0");
                    table.ForeignKey(
                        name: "fk_cake_orders_people_person_id",
                        column: x => x.person_id,
                        principalTable: "people",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cake_orders_product_options_option_id",
                        column: x => x.option_id,
                        principalTable: "product_options",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cake_orders_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cake_orders_sales_sale_id",
                        column: x => x.sale_id,
                        principalTable: "sales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cake_orders_staff_closed_by_id",
                        column: x => x.closed_by_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cake_orders_staff_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cake_orders_vouchers_deposit_voucher_id",
                        column: x => x.deposit_voucher_id,
                        principalTable: "vouchers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cake_orders_vouchers_payback_voucher_id",
                        column: x => x.payback_voucher_id,
                        principalTable: "vouchers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_sale_lines_option_id",
                table: "sale_lines",
                column: "option_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_sale_lines_pack_quantity",
                table: "sale_lines",
                sql: "pack_quantity >= 0");

            migrationBuilder.CreateIndex(
                name: "ix_refund_lines_sale_line_id",
                table: "refund_lines",
                column: "sale_line_id");

            migrationBuilder.CreateIndex(
                name: "ix_cake_orders_closed_by_id",
                table: "cake_orders",
                column: "closed_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_cake_orders_created_by_id",
                table: "cake_orders",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_cake_orders_deposit_voucher_id",
                table: "cake_orders",
                column: "deposit_voucher_id");

            migrationBuilder.CreateIndex(
                name: "ix_cake_orders_due_at",
                table: "cake_orders",
                column: "due_at");

            migrationBuilder.CreateIndex(
                name: "ix_cake_orders_option_id",
                table: "cake_orders",
                column: "option_id");

            migrationBuilder.CreateIndex(
                name: "ix_cake_orders_payback_voucher_id",
                table: "cake_orders",
                column: "payback_voucher_id");

            migrationBuilder.CreateIndex(
                name: "ix_cake_orders_person_id",
                table: "cake_orders",
                column: "person_id");

            migrationBuilder.CreateIndex(
                name: "ix_cake_orders_product_id",
                table: "cake_orders",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_cake_orders_sale_id",
                table: "cake_orders",
                column: "sale_id");

            migrationBuilder.CreateIndex(
                name: "ux_cake_orders_number",
                table: "cake_orders",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_cake_orders_request",
                table: "cake_orders",
                column: "request_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_product_options_product_id",
                table: "product_options",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_product_options_row_version",
                table: "product_options",
                column: "row_version");

            migrationBuilder.AddForeignKey(
                name: "fk_refund_lines_sale_lines_sale_line_id",
                table: "refund_lines",
                column: "sale_line_id",
                principalTable: "sale_lines",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_sale_lines_product_options_option_id",
                table: "sale_lines",
                column: "option_id",
                principalTable: "product_options",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            DenizMigrationSql.Up(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            DenizMigrationSql.Down(migrationBuilder);

            migrationBuilder.DropForeignKey(
                name: "fk_refund_lines_sale_lines_sale_line_id",
                table: "refund_lines");

            migrationBuilder.DropForeignKey(
                name: "fk_sale_lines_product_options_option_id",
                table: "sale_lines");

            migrationBuilder.DropTable(
                name: "cake_orders");

            migrationBuilder.DropTable(
                name: "product_options");

            migrationBuilder.DropIndex(
                name: "ix_sale_lines_option_id",
                table: "sale_lines");

            migrationBuilder.DropCheckConstraint(
                name: "ck_sale_lines_pack_quantity",
                table: "sale_lines");

            migrationBuilder.DropIndex(
                name: "ix_refund_lines_sale_line_id",
                table: "refund_lines");

            migrationBuilder.DropColumn(
                name: "paid_now",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "option_id",
                table: "sale_lines");

            migrationBuilder.DropColumn(
                name: "option_name",
                table: "sale_lines");

            migrationBuilder.DropColumn(
                name: "pack_quantity",
                table: "sale_lines");

            migrationBuilder.DropColumn(
                name: "unrecorded",
                table: "sale_lines");

            migrationBuilder.DropColumn(
                name: "sale_line_id",
                table: "refund_lines");

            migrationBuilder.DropColumn(
                name: "icon",
                table: "products");

            migrationBuilder.DropColumn(
                name: "wholesale_price",
                table: "products");

            migrationBuilder.DropColumn(
                name: "is_trader",
                table: "people");
        }
    }
}
