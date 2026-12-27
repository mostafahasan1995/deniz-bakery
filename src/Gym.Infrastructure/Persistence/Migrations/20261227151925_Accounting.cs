using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Gym.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Accounting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_shifts_open_per_cashier",
                table: "shifts");

            migrationBuilder.AlterColumn<decimal>(
                name: "quantity",
                table: "stock_movements",
                type: "numeric(14,3)",
                precision: 14,
                scale: 3,
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<int>(
                name: "warehouse_id",
                table: "stock_movements",
                type: "integer",
                nullable: false,
                defaultValue: 3);

            migrationBuilder.AddColumn<int>(
                name: "warehouse_id",
                table: "stock_counts",
                type: "integer",
                nullable: false,
                defaultValue: 3);

            migrationBuilder.AlterColumn<decimal>(
                name: "system_quantity",
                table: "stock_count_lines",
                type: "numeric(14,3)",
                precision: 14,
                scale: 3,
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AlterColumn<decimal>(
                name: "counted_quantity",
                table: "stock_count_lines",
                type: "numeric(14,3)",
                precision: 14,
                scale: 3,
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AddColumn<long>(
                name: "last_movement_id",
                table: "stock_count_lines",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "section_id",
                table: "staff",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "cash_box_id",
                table: "shifts",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "closing_syp",
                table: "shifts",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "closing_usd",
                table: "shifts",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "expected_syp",
                table: "shifts",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "expected_usd",
                table: "shifts",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "handed_to_id",
                table: "shifts",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "opening_counted",
                table: "shifts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "opening_syp",
                table: "shifts",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "opening_usd",
                table: "shifts",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "stock_count_id",
                table: "shifts",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "cash_box_id",
                table: "sales",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "debtor_name",
                table: "sales",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "debtor_person_id",
                table: "sales",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "debtor_staff_id",
                table: "sales",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "section_id",
                table: "sales",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "warehouse_id",
                table: "sales",
                type: "integer",
                nullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "min_stock",
                table: "products",
                type: "numeric(14,3)",
                precision: 14,
                scale: 3,
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<bool>(
                name: "is_for_sale",
                table: "products",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "tracks_stock",
                table: "products",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "unit",
                table: "products",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Piece");

            migrationBuilder.AddColumn<decimal>(
                name: "debt_deduction",
                table: "payroll_lines",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "section_id",
                table: "payroll_lines",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "cash_box_id",
                table: "payment_methods",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "cash_box_id",
                table: "expenses",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "exchange_rate",
                table: "expenses",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "section_id",
                table: "expenses",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "voucher_id",
                table: "expenses",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "month_closes",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    year = table.Column<int>(type: "integer", nullable: false),
                    month = table.Column<int>(type: "integer", nullable: false),
                    is_closed = table.Column<bool>(type: "boolean", nullable: false),
                    closed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    closed_by_id = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    reopened_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    reopened_by_id = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_month_closes", x => x.id);
                    table.CheckConstraint("ck_month_closes_month", "month BETWEEN 1 AND 12");
                    table.ForeignKey(
                        name: "fk_month_closes_staff_closed_by_id",
                        column: x => x.closed_by_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_month_closes_staff_reopened_by_id",
                        column: x => x.reopened_by_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payroll_debts",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    year = table.Column<int>(type: "integer", nullable: false),
                    month = table.Column<int>(type: "integer", nullable: false),
                    staff_id = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    currency = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payroll_debts", x => x.id);
                    table.CheckConstraint("ck_payroll_debts_amount", "amount >= 0");
                    table.ForeignKey(
                        name: "fk_payroll_debts_staff_staff_id",
                        column: x => x.staff_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "people",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    phone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    row_version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_people", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "product_costs",
                columns: table => new
                {
                    product_id = table.Column<int>(type: "integer", nullable: false),
                    cost = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    currency = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_product_costs", x => x.product_id);
                    table.CheckConstraint("ck_product_costs_cost", "cost >= 0");
                    table.ForeignKey(
                        name: "fk_product_costs_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "suppliers",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    phone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    opening_usd = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    opening_syp = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_suppliers", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "warehouses",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    name_en = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name_ar = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    is_main = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    row_version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_warehouses", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "debt_movements",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    staff_id = table.Column<int>(type: "integer", nullable: true),
                    person_id = table.Column<int>(type: "integer", nullable: true),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    currency = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    sale_id = table.Column<long>(type: "bigint", nullable: true),
                    voucher_id = table.Column<int>(type: "integer", nullable: true),
                    refund_id = table.Column<int>(type: "integer", nullable: true),
                    payroll_run_id = table.Column<int>(type: "integer", nullable: true),
                    number = table.Column<long>(type: "bigint", nullable: true),
                    note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    reverses_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_debt_movements", x => x.id);
                    table.CheckConstraint("ck_debt_movements_amount", "amount <> 0");
                    table.CheckConstraint("ck_debt_movements_debtor", "(staff_id IS NULL) <> (person_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_debt_movements_people_person_id",
                        column: x => x.person_id,
                        principalTable: "people",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_debt_movements_staff_staff_id",
                        column: x => x.staff_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sections",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    name_en = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name_ar = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    warehouse_id = table.Column<int>(type: "integer", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    row_version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sections", x => x.id);
                    table.ForeignKey(
                        name: "fk_sections_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_documents",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    from_warehouse_id = table.Column<int>(type: "integer", nullable: false),
                    to_warehouse_id = table.Column<int>(type: "integer", nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    given_by_id = table.Column<int>(type: "integer", nullable: true),
                    received_by_id = table.Column<int>(type: "integer", nullable: true),
                    created_by_id = table.Column<int>(type: "integer", nullable: false),
                    cancelled_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    cancelled_by_id = table.Column<int>(type: "integer", nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_documents", x => x.id);
                    table.ForeignKey(
                        name: "fk_stock_documents_staff_cancelled_by_id",
                        column: x => x.cancelled_by_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_documents_staff_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_documents_staff_given_by_id",
                        column: x => x.given_by_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_documents_staff_received_by_id",
                        column: x => x.received_by_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_documents_warehouses_from_warehouse_id",
                        column: x => x.from_warehouse_id,
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_documents_warehouses_to_warehouse_id",
                        column: x => x.to_warehouse_id,
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cash_boxes",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    name_en = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name_ar = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    section_id = table.Column<int>(type: "integer", nullable: true),
                    holder_id = table.Column<int>(type: "integer", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    row_version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cash_boxes", x => x.id);
                    table.ForeignKey(
                        name: "fk_cash_boxes_sections_section_id",
                        column: x => x.section_id,
                        principalTable: "sections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cash_boxes_staff_holder_id",
                        column: x => x.holder_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchases",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false),
                    supplier_id = table.Column<int>(type: "integer", nullable: false),
                    supplier_bill_no = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    currency = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    exchange_rate = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    warehouse_id = table.Column<int>(type: "integer", nullable: false),
                    section_id = table.Column<int>(type: "integer", nullable: true),
                    discount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    return_of_id = table.Column<int>(type: "integer", nullable: true),
                    created_by_id = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    cancelled_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    cancelled_by_id = table.Column<int>(type: "integer", nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchases", x => x.id);
                    table.CheckConstraint("ck_purchases_total", "total >= 0 AND discount >= 0");
                    table.ForeignKey(
                        name: "fk_purchases_purchases_return_of_id",
                        column: x => x.return_of_id,
                        principalTable: "purchases",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_purchases_sections_section_id",
                        column: x => x.section_id,
                        principalTable: "sections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchases_staff_cancelled_by_id",
                        column: x => x.cancelled_by_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchases_staff_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchases_suppliers_supplier_id",
                        column: x => x.supplier_id,
                        principalTable: "suppliers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchases_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_document_lines",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    document_id = table.Column<int>(type: "integer", nullable: false),
                    product_id = table.Column<int>(type: "integer", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_document_lines", x => x.id);
                    table.CheckConstraint("ck_stock_document_lines_quantity", "quantity > 0");
                    table.ForeignKey(
                        name: "fk_stock_document_lines_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_document_lines_stock_documents_document_id",
                        column: x => x.document_id,
                        principalTable: "stock_documents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "cash_movements",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    cash_box_id = table.Column<int>(type: "integer", nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    type = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    currency = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    exchange_rate = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    staff_id = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    number = table.Column<long>(type: "bigint", nullable: true),
                    shift_id = table.Column<int>(type: "integer", nullable: true),
                    sale_id = table.Column<long>(type: "bigint", nullable: true),
                    subscription_id = table.Column<int>(type: "integer", nullable: true),
                    voucher_id = table.Column<int>(type: "integer", nullable: true),
                    transfer_id = table.Column<int>(type: "integer", nullable: true),
                    expense_id = table.Column<long>(type: "bigint", nullable: true),
                    payroll_run_id = table.Column<int>(type: "integer", nullable: true),
                    refund_id = table.Column<int>(type: "integer", nullable: true),
                    reverses_id = table.Column<long>(type: "bigint", nullable: true),
                    adjusts_id = table.Column<long>(type: "bigint", nullable: true),
                    row_version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cash_movements", x => x.id);
                    table.CheckConstraint("ck_cash_movements_amount", "amount <> 0");
                    table.ForeignKey(
                        name: "fk_cash_movements_cash_boxes_cash_box_id",
                        column: x => x.cash_box_id,
                        principalTable: "cash_boxes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cash_movements_cash_movements_adjusts_id",
                        column: x => x.adjusts_id,
                        principalTable: "cash_movements",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_cash_movements_shifts_shift_id",
                        column: x => x.shift_id,
                        principalTable: "shifts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cash_movements_staff_staff_id",
                        column: x => x.staff_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cash_transfers",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    number = table.Column<long>(type: "bigint", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    from_box_id = table.Column<int>(type: "integer", nullable: false),
                    to_box_id = table.Column<int>(type: "integer", nullable: false),
                    currency = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    created_by_id = table.Column<int>(type: "integer", nullable: false),
                    cancelled_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    cancelled_by_id = table.Column<int>(type: "integer", nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cash_transfers", x => x.id);
                    table.CheckConstraint("ck_cash_transfers_amount", "amount > 0 AND from_box_id <> to_box_id");
                    table.ForeignKey(
                        name: "fk_cash_transfers_cash_boxes_from_box_id",
                        column: x => x.from_box_id,
                        principalTable: "cash_boxes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cash_transfers_cash_boxes_to_box_id",
                        column: x => x.to_box_id,
                        principalTable: "cash_boxes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cash_transfers_staff_cancelled_by_id",
                        column: x => x.cancelled_by_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cash_transfers_staff_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "refunds",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    currency = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    exchange_rate = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    cash_box_id = table.Column<int>(type: "integer", nullable: true),
                    sale_id = table.Column<long>(type: "bigint", nullable: true),
                    subscription_id = table.Column<int>(type: "integer", nullable: true),
                    ended_on = table.Column<DateOnly>(type: "date", nullable: true),
                    created_by_id = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_refunds", x => x.id);
                    table.CheckConstraint("ck_refunds_source", "(sale_id IS NULL) <> (subscription_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_refunds_cash_boxes_cash_box_id",
                        column: x => x.cash_box_id,
                        principalTable: "cash_boxes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_refunds_sales_sale_id",
                        column: x => x.sale_id,
                        principalTable: "sales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_refunds_staff_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_refunds_subscriptions_subscription_id",
                        column: x => x.subscription_id,
                        principalTable: "subscriptions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_lines",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    purchase_id = table.Column<int>(type: "integer", nullable: false),
                    product_id = table.Column<int>(type: "integer", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(16,4)", precision: 16, scale: 4, nullable: false),
                    line_total = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_lines", x => x.id);
                    table.CheckConstraint("ck_purchase_lines_quantity", "quantity > 0 AND unit_cost >= 0");
                    table.ForeignKey(
                        name: "fk_purchase_lines_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_lines_purchases_purchase_id",
                        column: x => x.purchase_id,
                        principalTable: "purchases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "vouchers",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false),
                    purpose = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    cash_box_id = table.Column<int>(type: "integer", nullable: false),
                    currency = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    exchange_rate = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    party_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    supplier_id = table.Column<int>(type: "integer", nullable: true),
                    bill_id = table.Column<int>(type: "integer", nullable: true),
                    staff_id = table.Column<int>(type: "integer", nullable: true),
                    person_id = table.Column<int>(type: "integer", nullable: true),
                    sale_id = table.Column<long>(type: "bigint", nullable: true),
                    expense_id = table.Column<long>(type: "bigint", nullable: true),
                    settled_currency = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    settled_amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    created_by_id = table.Column<int>(type: "integer", nullable: false),
                    cancelled_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    cancelled_by_id = table.Column<int>(type: "integer", nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vouchers", x => x.id);
                    table.CheckConstraint("ck_vouchers_amount", "amount > 0");
                    table.ForeignKey(
                        name: "fk_vouchers_cash_boxes_cash_box_id",
                        column: x => x.cash_box_id,
                        principalTable: "cash_boxes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_vouchers_people_person_id",
                        column: x => x.person_id,
                        principalTable: "people",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_vouchers_purchases_bill_id",
                        column: x => x.bill_id,
                        principalTable: "purchases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_vouchers_staff_cancelled_by_id",
                        column: x => x.cancelled_by_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_vouchers_staff_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_vouchers_staff_staff_id",
                        column: x => x.staff_id,
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_vouchers_suppliers_supplier_id",
                        column: x => x.supplier_id,
                        principalTable: "suppliers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "refund_lines",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    refund_id = table.Column<int>(type: "integer", nullable: false),
                    product_id = table.Column<int>(type: "integer", nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    waste = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_refund_lines", x => x.id);
                    table.CheckConstraint("ck_refund_lines_quantity", "quantity > 0");
                    table.ForeignKey(
                        name: "fk_refund_lines_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_refund_lines_refunds_refund_id",
                        column: x => x.refund_id,
                        principalTable: "refunds",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Hand-written: the built-in rows, before the foreign keys of the older tables need them.
            AccountingMigrationSql.SeedUp(migrationBuilder);

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_warehouse_id",
                table: "stock_movements",
                column: "warehouse_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_counts_warehouse_id",
                table: "stock_counts",
                column: "warehouse_id");

            migrationBuilder.CreateIndex(
                name: "ix_staff_section_id",
                table: "staff",
                column: "section_id");

            migrationBuilder.CreateIndex(
                name: "ix_shifts_cash_box_id",
                table: "shifts",
                column: "cash_box_id");

            migrationBuilder.CreateIndex(
                name: "ix_shifts_handed_to_id",
                table: "shifts",
                column: "handed_to_id");

            migrationBuilder.CreateIndex(
                name: "ux_shifts_open_per_cashier_box",
                table: "shifts",
                columns: new[] { "cashier_id", "cash_box_id" },
                unique: true,
                filter: "closed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_sales_cash_box_id",
                table: "sales",
                column: "cash_box_id");

            migrationBuilder.CreateIndex(
                name: "ix_sales_debtor_person_id",
                table: "sales",
                column: "debtor_person_id");

            migrationBuilder.CreateIndex(
                name: "ix_sales_debtor_staff_id",
                table: "sales",
                column: "debtor_staff_id");

            migrationBuilder.CreateIndex(
                name: "ix_sales_section_id",
                table: "sales",
                column: "section_id");

            migrationBuilder.CreateIndex(
                name: "ix_sales_warehouse_id",
                table: "sales",
                column: "warehouse_id");

            migrationBuilder.CreateIndex(
                name: "ix_payroll_lines_section_id",
                table: "payroll_lines",
                column: "section_id");

            migrationBuilder.CreateIndex(
                name: "ix_payment_methods_cash_box_id",
                table: "payment_methods",
                column: "cash_box_id");

            migrationBuilder.CreateIndex(
                name: "ix_expenses_cash_box_id",
                table: "expenses",
                column: "cash_box_id");

            migrationBuilder.CreateIndex(
                name: "ix_expenses_section_id",
                table: "expenses",
                column: "section_id");

            migrationBuilder.CreateIndex(
                name: "ix_expenses_voucher_id",
                table: "expenses",
                column: "voucher_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_boxes_holder_id",
                table: "cash_boxes",
                column: "holder_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_boxes_row_version",
                table: "cash_boxes",
                column: "row_version");

            migrationBuilder.CreateIndex(
                name: "ix_cash_boxes_section_id",
                table: "cash_boxes",
                column: "section_id");

            migrationBuilder.CreateIndex(
                name: "ux_cash_boxes_code",
                table: "cash_boxes",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cash_movements_adjusts_id",
                table: "cash_movements",
                column: "adjusts_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_movements_cash_box_id_day",
                table: "cash_movements",
                columns: new[] { "cash_box_id", "day" });

            migrationBuilder.CreateIndex(
                name: "ix_cash_movements_expense_id",
                table: "cash_movements",
                column: "expense_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_movements_row_version",
                table: "cash_movements",
                column: "row_version");

            migrationBuilder.CreateIndex(
                name: "ix_cash_movements_sale_id",
                table: "cash_movements",
                column: "sale_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_movements_shift_id",
                table: "cash_movements",
                column: "shift_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_movements_staff_id",
                table: "cash_movements",
                column: "staff_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_movements_transfer_id",
                table: "cash_movements",
                column: "transfer_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_movements_voucher_id",
                table: "cash_movements",
                column: "voucher_id");

            migrationBuilder.CreateIndex(
                name: "ux_cash_movements_reverses",
                table: "cash_movements",
                column: "reverses_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cash_transfers_cancelled_by_id",
                table: "cash_transfers",
                column: "cancelled_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_transfers_created_by_id",
                table: "cash_transfers",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_transfers_date",
                table: "cash_transfers",
                column: "date");

            migrationBuilder.CreateIndex(
                name: "ix_cash_transfers_from_box_id",
                table: "cash_transfers",
                column: "from_box_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_transfers_to_box_id",
                table: "cash_transfers",
                column: "to_box_id");

            migrationBuilder.CreateIndex(
                name: "ux_cash_transfers_number",
                table: "cash_transfers",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_cash_transfers_request",
                table: "cash_transfers",
                column: "request_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_debt_movements_person_id",
                table: "debt_movements",
                column: "person_id");

            migrationBuilder.CreateIndex(
                name: "ix_debt_movements_staff_id",
                table: "debt_movements",
                column: "staff_id");

            migrationBuilder.CreateIndex(
                name: "ix_debt_movements_voucher_id",
                table: "debt_movements",
                column: "voucher_id");

            migrationBuilder.CreateIndex(
                name: "ux_debt_movements_payroll",
                table: "debt_movements",
                columns: new[] { "payroll_run_id", "staff_id", "currency" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_month_closes_closed_by_id",
                table: "month_closes",
                column: "closed_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_month_closes_reopened_by_id",
                table: "month_closes",
                column: "reopened_by_id");

            migrationBuilder.CreateIndex(
                name: "ux_month_closes_month",
                table: "month_closes",
                columns: new[] { "year", "month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_payroll_debts_staff_id",
                table: "payroll_debts",
                column: "staff_id");

            migrationBuilder.CreateIndex(
                name: "ux_payroll_debts_staff",
                table: "payroll_debts",
                columns: new[] { "year", "month", "staff_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_people_row_version",
                table: "people",
                column: "row_version");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_lines_product_id",
                table: "purchase_lines",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_lines_purchase_id",
                table: "purchase_lines",
                column: "purchase_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchases_cancelled_by_id",
                table: "purchases",
                column: "cancelled_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchases_created_by_id",
                table: "purchases",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchases_date",
                table: "purchases",
                column: "date");

            migrationBuilder.CreateIndex(
                name: "ix_purchases_return_of_id",
                table: "purchases",
                column: "return_of_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchases_section_id",
                table: "purchases",
                column: "section_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchases_supplier_id",
                table: "purchases",
                column: "supplier_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchases_warehouse_id",
                table: "purchases",
                column: "warehouse_id");

            migrationBuilder.CreateIndex(
                name: "ux_purchases_number",
                table: "purchases",
                columns: new[] { "kind", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_purchases_request",
                table: "purchases",
                column: "request_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_refund_lines_product_id",
                table: "refund_lines",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_refund_lines_refund_id",
                table: "refund_lines",
                column: "refund_id");

            migrationBuilder.CreateIndex(
                name: "ix_refunds_cash_box_id",
                table: "refunds",
                column: "cash_box_id");

            migrationBuilder.CreateIndex(
                name: "ix_refunds_created_by_id",
                table: "refunds",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_refunds_date",
                table: "refunds",
                column: "date");

            migrationBuilder.CreateIndex(
                name: "ix_refunds_sale_id",
                table: "refunds",
                column: "sale_id");

            migrationBuilder.CreateIndex(
                name: "ix_refunds_subscription_id",
                table: "refunds",
                column: "subscription_id");

            migrationBuilder.CreateIndex(
                name: "ux_refunds_number",
                table: "refunds",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_refunds_request",
                table: "refunds",
                column: "request_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sections_row_version",
                table: "sections",
                column: "row_version");

            migrationBuilder.CreateIndex(
                name: "ix_sections_warehouse_id",
                table: "sections",
                column: "warehouse_id");

            migrationBuilder.CreateIndex(
                name: "ux_sections_code",
                table: "sections",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stock_document_lines_document_id",
                table: "stock_document_lines",
                column: "document_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_document_lines_product_id",
                table: "stock_document_lines",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_documents_cancelled_by_id",
                table: "stock_documents",
                column: "cancelled_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_documents_created_by_id",
                table: "stock_documents",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_documents_date",
                table: "stock_documents",
                column: "date");

            migrationBuilder.CreateIndex(
                name: "ix_stock_documents_from_warehouse_id",
                table: "stock_documents",
                column: "from_warehouse_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_documents_given_by_id",
                table: "stock_documents",
                column: "given_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_documents_received_by_id",
                table: "stock_documents",
                column: "received_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_documents_to_warehouse_id",
                table: "stock_documents",
                column: "to_warehouse_id");

            migrationBuilder.CreateIndex(
                name: "ux_stock_documents_number",
                table: "stock_documents",
                columns: new[] { "kind", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_stock_documents_request",
                table: "stock_documents",
                column: "request_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_vouchers_bill_id",
                table: "vouchers",
                column: "bill_id");

            migrationBuilder.CreateIndex(
                name: "ix_vouchers_cancelled_by_id",
                table: "vouchers",
                column: "cancelled_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_vouchers_cash_box_id",
                table: "vouchers",
                column: "cash_box_id");

            migrationBuilder.CreateIndex(
                name: "ix_vouchers_created_by_id",
                table: "vouchers",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_vouchers_date",
                table: "vouchers",
                column: "date");

            migrationBuilder.CreateIndex(
                name: "ix_vouchers_person_id",
                table: "vouchers",
                column: "person_id");

            migrationBuilder.CreateIndex(
                name: "ix_vouchers_sale_id",
                table: "vouchers",
                column: "sale_id");

            migrationBuilder.CreateIndex(
                name: "ix_vouchers_staff_id",
                table: "vouchers",
                column: "staff_id");

            migrationBuilder.CreateIndex(
                name: "ix_vouchers_supplier_id",
                table: "vouchers",
                column: "supplier_id");

            migrationBuilder.CreateIndex(
                name: "ux_vouchers_number",
                table: "vouchers",
                columns: new[] { "kind", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_vouchers_request",
                table: "vouchers",
                column: "request_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_warehouses_row_version",
                table: "warehouses",
                column: "row_version");

            migrationBuilder.CreateIndex(
                name: "ux_warehouses_code",
                table: "warehouses",
                column: "code",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_expenses_cash_boxes_cash_box_id",
                table: "expenses",
                column: "cash_box_id",
                principalTable: "cash_boxes",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_expenses_sections_section_id",
                table: "expenses",
                column: "section_id",
                principalTable: "sections",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_expenses_vouchers_voucher_id",
                table: "expenses",
                column: "voucher_id",
                principalTable: "vouchers",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_payment_methods_cash_boxes_cash_box_id",
                table: "payment_methods",
                column: "cash_box_id",
                principalTable: "cash_boxes",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_payroll_lines_sections_section_id",
                table: "payroll_lines",
                column: "section_id",
                principalTable: "sections",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_sales_cash_boxes_cash_box_id",
                table: "sales",
                column: "cash_box_id",
                principalTable: "cash_boxes",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_sales_people_debtor_person_id",
                table: "sales",
                column: "debtor_person_id",
                principalTable: "people",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_sales_sections_section_id",
                table: "sales",
                column: "section_id",
                principalTable: "sections",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_sales_staff_debtor_staff_id",
                table: "sales",
                column: "debtor_staff_id",
                principalTable: "staff",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_sales_warehouses_warehouse_id",
                table: "sales",
                column: "warehouse_id",
                principalTable: "warehouses",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_shifts_cash_boxes_cash_box_id",
                table: "shifts",
                column: "cash_box_id",
                principalTable: "cash_boxes",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_shifts_staff_handed_to_id",
                table: "shifts",
                column: "handed_to_id",
                principalTable: "staff",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_staff_sections_section_id",
                table: "staff",
                column: "section_id",
                principalTable: "sections",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_stock_counts_warehouses_warehouse_id",
                table: "stock_counts",
                column: "warehouse_id",
                principalTable: "warehouses",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_stock_movements_warehouses_warehouse_id",
                table: "stock_movements",
                column: "warehouse_id",
                principalTable: "warehouses",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // Hand-written: the open shifts, the rate of each expense's day and the sync triggers.
            AccountingMigrationSql.FinishUp(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            AccountingMigrationSql.Down(migrationBuilder);

            migrationBuilder.DropForeignKey(
                name: "fk_expenses_cash_boxes_cash_box_id",
                table: "expenses");

            migrationBuilder.DropForeignKey(
                name: "fk_expenses_sections_section_id",
                table: "expenses");

            migrationBuilder.DropForeignKey(
                name: "fk_expenses_vouchers_voucher_id",
                table: "expenses");

            migrationBuilder.DropForeignKey(
                name: "fk_payment_methods_cash_boxes_cash_box_id",
                table: "payment_methods");

            migrationBuilder.DropForeignKey(
                name: "fk_payroll_lines_sections_section_id",
                table: "payroll_lines");

            migrationBuilder.DropForeignKey(
                name: "fk_sales_cash_boxes_cash_box_id",
                table: "sales");

            migrationBuilder.DropForeignKey(
                name: "fk_sales_people_debtor_person_id",
                table: "sales");

            migrationBuilder.DropForeignKey(
                name: "fk_sales_sections_section_id",
                table: "sales");

            migrationBuilder.DropForeignKey(
                name: "fk_sales_staff_debtor_staff_id",
                table: "sales");

            migrationBuilder.DropForeignKey(
                name: "fk_sales_warehouses_warehouse_id",
                table: "sales");

            migrationBuilder.DropForeignKey(
                name: "fk_shifts_cash_boxes_cash_box_id",
                table: "shifts");

            migrationBuilder.DropForeignKey(
                name: "fk_shifts_staff_handed_to_id",
                table: "shifts");

            migrationBuilder.DropForeignKey(
                name: "fk_staff_sections_section_id",
                table: "staff");

            migrationBuilder.DropForeignKey(
                name: "fk_stock_counts_warehouses_warehouse_id",
                table: "stock_counts");

            migrationBuilder.DropForeignKey(
                name: "fk_stock_movements_warehouses_warehouse_id",
                table: "stock_movements");

            migrationBuilder.DropTable(
                name: "cash_movements");

            migrationBuilder.DropTable(
                name: "cash_transfers");

            migrationBuilder.DropTable(
                name: "debt_movements");

            migrationBuilder.DropTable(
                name: "month_closes");

            migrationBuilder.DropTable(
                name: "payroll_debts");

            migrationBuilder.DropTable(
                name: "product_costs");

            migrationBuilder.DropTable(
                name: "purchase_lines");

            migrationBuilder.DropTable(
                name: "refund_lines");

            migrationBuilder.DropTable(
                name: "stock_document_lines");

            migrationBuilder.DropTable(
                name: "vouchers");

            migrationBuilder.DropTable(
                name: "refunds");

            migrationBuilder.DropTable(
                name: "stock_documents");

            migrationBuilder.DropTable(
                name: "people");

            migrationBuilder.DropTable(
                name: "purchases");

            migrationBuilder.DropTable(
                name: "cash_boxes");

            migrationBuilder.DropTable(
                name: "suppliers");

            migrationBuilder.DropTable(
                name: "sections");

            migrationBuilder.DropTable(
                name: "warehouses");

            migrationBuilder.DropIndex(
                name: "ix_stock_movements_warehouse_id",
                table: "stock_movements");

            migrationBuilder.DropIndex(
                name: "ix_stock_counts_warehouse_id",
                table: "stock_counts");

            migrationBuilder.DropIndex(
                name: "ix_staff_section_id",
                table: "staff");

            migrationBuilder.DropIndex(
                name: "ix_shifts_cash_box_id",
                table: "shifts");

            migrationBuilder.DropIndex(
                name: "ix_shifts_handed_to_id",
                table: "shifts");

            migrationBuilder.DropIndex(
                name: "ux_shifts_open_per_cashier_box",
                table: "shifts");

            migrationBuilder.DropIndex(
                name: "ix_sales_cash_box_id",
                table: "sales");

            migrationBuilder.DropIndex(
                name: "ix_sales_debtor_person_id",
                table: "sales");

            migrationBuilder.DropIndex(
                name: "ix_sales_debtor_staff_id",
                table: "sales");

            migrationBuilder.DropIndex(
                name: "ix_sales_section_id",
                table: "sales");

            migrationBuilder.DropIndex(
                name: "ix_sales_warehouse_id",
                table: "sales");

            migrationBuilder.DropIndex(
                name: "ix_payroll_lines_section_id",
                table: "payroll_lines");

            migrationBuilder.DropIndex(
                name: "ix_payment_methods_cash_box_id",
                table: "payment_methods");

            migrationBuilder.DropIndex(
                name: "ix_expenses_cash_box_id",
                table: "expenses");

            migrationBuilder.DropIndex(
                name: "ix_expenses_section_id",
                table: "expenses");

            migrationBuilder.DropIndex(
                name: "ix_expenses_voucher_id",
                table: "expenses");

            migrationBuilder.DropColumn(
                name: "warehouse_id",
                table: "stock_movements");

            migrationBuilder.DropColumn(
                name: "warehouse_id",
                table: "stock_counts");

            migrationBuilder.DropColumn(
                name: "last_movement_id",
                table: "stock_count_lines");

            migrationBuilder.DropColumn(
                name: "section_id",
                table: "staff");

            migrationBuilder.DropColumn(
                name: "cash_box_id",
                table: "shifts");

            migrationBuilder.DropColumn(
                name: "closing_syp",
                table: "shifts");

            migrationBuilder.DropColumn(
                name: "closing_usd",
                table: "shifts");

            migrationBuilder.DropColumn(
                name: "expected_syp",
                table: "shifts");

            migrationBuilder.DropColumn(
                name: "expected_usd",
                table: "shifts");

            migrationBuilder.DropColumn(
                name: "handed_to_id",
                table: "shifts");

            migrationBuilder.DropColumn(
                name: "opening_counted",
                table: "shifts");

            migrationBuilder.DropColumn(
                name: "opening_syp",
                table: "shifts");

            migrationBuilder.DropColumn(
                name: "opening_usd",
                table: "shifts");

            migrationBuilder.DropColumn(
                name: "stock_count_id",
                table: "shifts");

            migrationBuilder.DropColumn(
                name: "cash_box_id",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "debtor_name",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "debtor_person_id",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "debtor_staff_id",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "section_id",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "warehouse_id",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "is_for_sale",
                table: "products");

            migrationBuilder.DropColumn(
                name: "tracks_stock",
                table: "products");

            migrationBuilder.DropColumn(
                name: "unit",
                table: "products");

            migrationBuilder.DropColumn(
                name: "debt_deduction",
                table: "payroll_lines");

            migrationBuilder.DropColumn(
                name: "section_id",
                table: "payroll_lines");

            migrationBuilder.DropColumn(
                name: "cash_box_id",
                table: "payment_methods");

            migrationBuilder.DropColumn(
                name: "cash_box_id",
                table: "expenses");

            migrationBuilder.DropColumn(
                name: "exchange_rate",
                table: "expenses");

            migrationBuilder.DropColumn(
                name: "section_id",
                table: "expenses");

            migrationBuilder.DropColumn(
                name: "voucher_id",
                table: "expenses");

            migrationBuilder.AlterColumn<int>(
                name: "quantity",
                table: "stock_movements",
                type: "integer",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,3)",
                oldPrecision: 14,
                oldScale: 3);

            migrationBuilder.AlterColumn<int>(
                name: "system_quantity",
                table: "stock_count_lines",
                type: "integer",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,3)",
                oldPrecision: 14,
                oldScale: 3);

            migrationBuilder.AlterColumn<int>(
                name: "counted_quantity",
                table: "stock_count_lines",
                type: "integer",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,3)",
                oldPrecision: 14,
                oldScale: 3,
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "min_stock",
                table: "products",
                type: "integer",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,3)",
                oldPrecision: 14,
                oldScale: 3);

            migrationBuilder.CreateIndex(
                name: "ux_shifts_open_per_cashier",
                table: "shifts",
                column: "cashier_id",
                unique: true,
                filter: "closed_at IS NULL");
        }
    }
}
