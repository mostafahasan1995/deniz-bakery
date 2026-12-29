using Gym.Admin.Logic;
using Gym.Admin.Pages;
using Gym.Client.Sample;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Tests.Admin;

/// <summary>The accounting reports as tables and CSV files, in both languages.</summary>
public sealed class AccountingTablesTests
{
    private static readonly DateOnly From = new(2026, 12, 1);
    private static readonly DateOnly To = new(2026, 12, 27);
    private static readonly DateTime At = new(2026, 12, 5, 9, 0, 0, DateTimeKind.Utc);

    private static readonly CashBoxDto Box = new(4, "cafeteria", "Cafeteria box", "صندوق الكافتيريا", CashBoxKind.Cash, 3, null, null, true, new(30m, 50_000m));

    [Fact]
    public void A_box_statement_keeps_dollars_and_pounds_in_their_own_columns()
    {
        var statement = new CashBoxStatementDto(Box, From, To, new(10m, 0m), new(25m, 50_000m), new(5m, 0m), new(30m, 50_000m),
        [
            new(1, 4, From, At, CashMovementType.Sale, Currency.Usd, 25m, null, "Rana", null, 1042),
            new(2, 4, From, At, CashMovementType.Sale, Currency.Syp, 50_000m, 11_500m, "Rana", null, 1043),
            new(3, 4, To, At, CashMovementType.PaymentVoucher, Currency.Usd, -5m, null, "Rana", "Taxi, urgent", 7),
            new(4, 4, To, At, CashMovementType.PaymentVoucher, Currency.Usd, 5m, null, "Rana", null, 7, ReversesId: 3),
        ]);
        var document = AccountingTables.BoxStatement(statement, AppLanguage.Arabic);
        var lines = CsvExport.Build(document, AppLanguage.Arabic).Split("\r\n");
        Assert.Equal("كشف الصندوق: صندوق الكافتيريا,من,2026-12-01,إلى,2026-12-27", lines[0]);
        Assert.Contains("الرصيد الختامي (دولار),30.00", lines);
        Assert.Contains("الرصيد الختامي (ليرة),50000", lines);
        Assert.Contains("2026-12-01,بيع,1042,,Rana,25.00,,,", lines);
        Assert.Contains("2026-12-01,بيع,1043,,Rana,,,50000,", lines);
        Assert.Contains("2026-12-27,سند دفع,7,\"Taxi, urgent\",Rana,,5.00,,", lines);
        Assert.Contains("2026-12-27,إلغاء: سند دفع,7,,Rana,5.00,,,", lines);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, CsvExport.ToBytes(string.Join("\r\n", lines)).Take(3).ToArray());
    }

    [Fact]
    public void A_supplier_statement_shows_the_bill_paid_in_two_parts()
    {
        var supplier = new SupplierDto(1, "Coffee House", null, null, true, CurrencyAmounts.Zero, CurrencyAmounts.Zero);
        var (opening, closing, entries) = AccountStatementRules.Build(
            [
                new(From, At, AccountEntryKind.PurchaseBill, Currency.Syp, 3_000_000m, 0, 1, 1),
                new(From.AddDays(1), At, AccountEntryKind.Payment, Currency.Syp, -2_000_000m, 0, 1, 1),
                new(From.AddDays(9), At, AccountEntryKind.Payment, Currency.Syp, -1_000_000m, 0, 2, 2),
            ], From, To);
        var rows = AccountingTables.SupplierStatement(new(supplier, From, To, opening, closing, entries), AppLanguage.English).Tables[0].Rows;
        Assert.Equal(new[] { "3000000", "1000000", "0" }, rows.Select(r => r[6].Raw));
        Assert.Equal(new[] { "Purchase bill", "Payment", "Payment" }, rows.Select(r => r[1].Raw));
    }

    [Fact]
    public void Stock_has_a_column_per_warehouse_with_decimals_and_no_value_without_a_cost()
    {
        var report = new WarehouseStockReportDto(
            Currency.Usd,
            [new(1, "main", "Main", "الرئيسي", true, 1, true), new(3, "cafeteria", "Cafeteria", "الكافتيريا", false, 3, true)],
            [
                new(1, "Milk", "حليب", 1, ProductUnit.Litre, false, 5m, [new(1, 1_200.5m), new(3, 0.25m)], 1m),
                new(2, "Ghee", "سمن", 1, ProductUnit.Kilogram, false, 0m, [new(1, 2m)], null),
            ]);
        var document = AccountingTables.WarehouseStock(report, To, AppLanguage.English);
        var csv = CsvExport.Build(document, AppLanguage.English).Split("\r\n");
        Assert.Contains("Item,Unit,Main,Cafeteria,Total,Unit cost,Value", csv);
        Assert.Contains("Milk,Litre,1200.5,0.25,1200.75,1.00,1200.75", csv);
        Assert.Contains("Ghee,kg,2,0,2,,", csv);
        Assert.Equal("1,200.5", document.Tables[0].Rows[0][2].Display);
    }

    [Fact]
    public void Section_profit_ends_with_the_whole_gym_as_the_sum_and_shows_unassigned_purchases()
    {
        var report = new SectionProfitReportDto(From, To, Currency.Usd,
        [
            new(3, "Cafeteria", "الكافتيريا", 0, 0, 500m, 200m, 100m, 20m, GoodsMoved: 40m),
            new(null, "General", "عام", 900m, 100m, 0, 50m, 300m, 80m, GoodsMoved: -40m),
        ], 75m, RawMaterialsExpenses: 30m);
        var document = AccountingTables.SectionProfit(report, AppLanguage.English);
        Assert.Equal(new[] { "140.00", "610.00", "750.00" }, document.Tables[0].Rows.Select(r => r[7].Raw));
        Assert.Equal("50.00", document.Totals.Single(t => t.Label == AccountingText.UnassignedPurchases.En).Raw);
        Assert.Equal("30.00", document.Totals.Single(t => t.Label == AccountingText.RawMaterialsNote.En).Raw);
    }

    /// <summary>By hand: cafeteria 500 − 200 − 100 − 20 − 7 = 173, General 1,000 − 50 − 300 − 80 + 2 = 572, the gym 745; the 60 taken change nothing.</summary>
    [Fact]
    public void The_section_export_has_the_cash_differences_and_the_withdrawals_beside_them()
    {
        var report = new SectionProfitReportDto(From, To, Currency.Usd,
        [
            new(3, "Cafeteria", "الكافتيريا", 0, 0, 500m, 200m, 100m, 20m, CashDifferences: -7m),
            new(null, "General", "عام", 900m, 100m, 0, 50m, 300m, 80m, CashDifferences: 2m),
        ], 0m, Withdrawals: 60m);
        var document = AccountingTables.SectionProfit(report, AppLanguage.English);

        Assert.Equal("Cash differences", document.Tables[0].Columns[6].Header);
        Assert.Equal(["-7.00", "2.00", "-5.00"], document.Tables[0].Rows.Select(r => r[6].Raw));
        Assert.Equal(["173.00", "572.00", "745.00"], document.Tables[0].Rows.Select(r => r[7].Raw));
        Assert.Equal("-5.00", document.Totals.Single(t => t.Label == ProfitText.CashDifferences.En).Raw);
        Assert.Equal("60.00", document.Totals.Single(t => t.Label == AccountingText.WithdrawalsNote.En).Raw);

        var rows = SectionProfitRows.Of(report, AppLanguage.English);
        Assert.Equal(["-$7.00", "$2.00", "-$5.00"], rows.Select(r => r.CashDifferences));
        Assert.Equal("$745.00", rows[^1].Profit);
        Assert.Contains(SectionProfitRows.Notes(report, AppLanguage.English), n => n.Label == AccountingText.WithdrawalsNote.En && n.Value == "$60.00");
    }

    /// <summary>By hand: 1,000 − 250 − 100 − 7 = 643. The 60 the management took stand under it.</summary>
    [Fact]
    public void The_profit_report_has_the_cash_differences_and_under_it_the_withdrawals()
    {
        var report = new ProfitReportDto(
            From, To, Currency.Usd, 900m, 0m, 100m, [new(5, "Rent", "إيجار", 1, 100m)], [new(2026, 12, 900m, 0m, 100m, 100m, 250m, CashDifferences: -7m)], 250m,
            CashDifferences: -7m, Withdrawals: 60m);
        Assert.Equal(643m, report.Profit);
        var document = ProfitTables.Build(report, AppLanguage.English);

        Assert.Equal("643.00", document.Totals[2].Raw);
        Assert.Equal("-7.00", document.Totals.Single(t => t.Label == "Cash differences").Raw);
        Assert.Equal("60.00", document.Totals.Single(t => t.Label == ProfitText.Withdrawals.En).Raw);
        var months = document.Tables[2];
        Assert.Equal(["Purchases", "Expenses", "Cash differences", "Profit"], months.Columns.Skip(3).Select(c => c.Header));
        Assert.Equal(["250.00", "100.00", "-7.00", "643.00"], months.Rows[0].Skip(3).Select(c => c.Raw));
        Assert.Contains(ProfitTables.Notes(report, AppLanguage.English), n => n == "Management's own withdrawals: $60.00 (not part of the profit).");
        Assert.Equal("− $7.00", ProfitTables.Signed(-7m, Currency.Usd, AppLanguage.English));
        Assert.Equal("+ $7.00", ProfitTables.Signed(7m, Currency.Usd, AppLanguage.English));
        Assert.Equal("فروقات الصندوق", ProfitText.CashDifferences.Ar);
    }

    [Fact]
    public void The_profit_report_shows_the_purchases_only_when_there_are_some()
    {
        var report = new ProfitReportDto(From, To, Currency.Usd, 900m, 0m, 100m, [], [new(2026, 12, 900m, 0m, 100m, 0m, 250m)], 250m);
        var document = ProfitTables.Build(report, AppLanguage.English);
        Assert.Equal("250.00", document.Totals[^1].Raw);
        Assert.Equal(("Purchases", "750.00"), (document.Tables[2].Columns[3].Header, document.Tables[2].Rows[0][5].Raw));
        Assert.Equal(document.Tables[2].Columns.Count, document.Tables[2].Rows[0].Count);
    }

    [Theory]
    [InlineData(AppLanguage.English)]
    [InlineData(AppLanguage.Arabic)]
    public async Task Every_accounting_report_of_the_sample_data_exports(AppLanguage language)
    {
        var today = new DateOnly(2026, 11, 27);
        var from = today.AddDays(-30);
        var api = new SampleGymApi(today);
        var debtors = await api.GetDebtorsAsync();
        var suppliers = await api.GetSuppliersAsync();
        ReportDocument[] documents =
        [
            AccountingTables.BoxStatement(await api.GetCashBoxStatementAsync(AccountingIds.CafeteriaBox, from, today), language),
            AccountingTables.SupplierStatement(await api.GetSupplierStatementAsync(suppliers.First(s => s.OpenBills > 0).Id, from, today), language),
            AccountingTables.DebtorStatement(await api.GetDebtorStatementAsync(debtors[0].StaffId, debtors[0].PersonId, from, today), language),
            AccountingTables.Payables(suppliers, today, language),
            AccountingTables.Receivables(debtors, today, language),
            AccountingTables.Purchases(await api.GetPurchasesReportAsync(from, today), language),
            AccountingTables.WarehouseStock(await api.GetWarehouseStockAsync(), today, language),
            AccountingTables.CashLog(await api.GetCashLogAsync(from, today), "", language),
            AccountingTables.GoodsMovement(await api.GetGoodsMovementAsync(AccountingIds.MainWarehouse, from, today), await api.GetWarehousesAsync(), "", language),
            AccountingTables.SectionProfit(await api.GetSectionProfitAsync(from, today), language),
        ];
        Assert.Equal(documents.Length, documents.Select(CsvExport.FileName).Distinct().Count());
        Assert.All(documents.SelectMany(d => d.Tables), t =>
        {
            Assert.NotEmpty(t.Rows);
            Assert.All(t.Rows, r => Assert.Equal(t.Columns.Count, r.Count));
        });
    }

    /// <summary>A2: "profit" is said only of the gym as a whole; a box holds money and a section has income, costs and a net.</summary>
    [Fact]
    public void Boxes_and_sections_never_speak_of_profit()
    {
        string[] classes = ["AccountingText.", "AccountingUiText.", "CashBoxesText.", "SectionProfitText.", "AccountingSetupText.", "CollectionsText."];
        var texts = LocalTextAudit.FindTexts(typeof(AccountingText).Assembly)
            .Where(t => classes.Any(c => t.Name.StartsWith(c, StringComparison.Ordinal)))
            .ToList();

        Assert.All(classes, c => Assert.Contains(texts, t => t.Name.StartsWith(c, StringComparison.Ordinal)));
        Assert.DoesNotContain(texts, t => t.Text.En.Contains("profit", StringComparison.OrdinalIgnoreCase)
                                          || t.Text.Ar.Contains("ربح", StringComparison.Ordinal) || t.Text.Ar.Contains("أرباح", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_accounting_text_has_both_languages() =>
        Assert.Empty(LocalTextAudit.FindTexts(typeof(AccountingText).Assembly)
            .Where(t => t.Name.StartsWith("AccountingText.", StringComparison.Ordinal))
            .SelectMany(t => LocalTextAudit.Check(t.Name, t.Text)));
}
