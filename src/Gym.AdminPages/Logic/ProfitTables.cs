using System.Globalization;
using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>The period buttons of the profit report (monthly figures, so whole months and longer ranges).</summary>
public enum ProfitPreset
{
    ThisMonth,
    LastMonth,

    /// <summary>The 1st of the month five months ago to today (six months with this one).</summary>
    LastSixMonths,

    /// <summary>1 January to today.</summary>
    ThisYear,
    Custom,
}

/// <summary>
/// The profit report: revenue (sales; the gym's subscriptions and private training are hidden, ShopParts) − expenses by category = profit, with each
/// month; the purchases (A1) and the cash differences only when there are some. The same <see cref="ReportDocument"/> feeds the screen, the CSV file and the print-out.
/// </summary>
public static class ProfitTables
{
    public static (DateOnly From, DateOnly To) Period(ProfitPreset preset, DateOnly today, DateOnly? customFrom = null, DateOnly? customTo = null)
    {
        var first = new DateOnly(today.Year, today.Month, 1);
        return preset switch
        {
            ProfitPreset.ThisMonth => (first, today),
            ProfitPreset.LastMonth => (first.AddMonths(-1), first.AddDays(-1)),
            ProfitPreset.LastSixMonths => (first.AddMonths(-5), today),
            ProfitPreset.ThisYear => (new DateOnly(today.Year, 1, 1), today),
            _ => (customFrom ?? first, customTo ?? today),
        };
    }

    /// <summary>
    /// "11/2026": the chart's month labels (digits only, the same in both languages); "11/26" when the chart has more
    /// than six months, so twelve labels fit side by side.
    /// </summary>
    public static string ChartLabel(int year, int month, bool compact = false) =>
        compact
            ? string.Create(CultureInfo.InvariantCulture, $"{month:00}/{year % 100:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{month:00}/{year}");

    /// <summary>Profit (0 or more) or loss.</summary>
    public static LocalText ProfitLabel(decimal profit) => profit < 0m ? ProfitText.Loss : ProfitText.Profit;

    public static ReportDocument Build(ProfitReportDto report, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(report);
        var currency = report.Currency;
        ReportCell Amount(decimal value) => ReportTables.MoneyCell(value, currency, language);
        var amountHeader = FinanceText.ColumnAmount.For(language);

        var revenue = new ReportTable(
            ProfitText.RevenueTable.For(language),
            [new(ProfitText.ColumnSource.For(language), ReportColumnKind.Text), new(amountHeader, ReportColumnKind.Money)],
            [
                .. ShopParts.ShowsGym
                    ? new[]
                    {
                        Row(ReportTables.TextCell(ProfitText.Subscriptions.For(language)), Amount(report.Subscriptions)),
                        Row(ReportTables.TextCell(ProfitText.PrivateTraining.For(language)), Amount(report.PrivateTraining)),
                    }
                    : [],
                Row(ReportTables.TextCell(ProfitText.Cafeteria.For(language)), Amount(report.Cafeteria)),
                Row(ReportTables.TextCell(ProfitText.TotalRevenue.For(language)), Amount(report.Revenue)),
            ]);
        var expenseRows = report.ExpensesByCategory
            .Select(c => Row(
                ReportTables.TextCell(language == AppLanguage.Arabic ? c.NameAr : c.NameEn),
                ReportTables.NumberCell(c.Count),
                Amount(c.Total)))
            .ToList();
        expenseRows.Add(Row(
            ReportTables.TextCell(ProfitText.TotalExpenses.For(language)),
            ReportTables.NumberCell(report.ExpensesByCategory.Sum(c => (long)c.Count)),
            Amount(report.Expenses)));
        var expenses = new ReportTable(
            ProfitText.ExpensesByCategory.For(language),
            [
                new(ProfitText.ColumnCategory.For(language), ReportColumnKind.Text),
                new(ProfitText.ColumnCount.For(language), ReportColumnKind.Number),
                new(amountHeader, ReportColumnKind.Money),
            ],
            expenseRows);
        var bought = report.Purchases != 0 || report.ByMonth.Any(m => m.Purchases != 0);
        var counted = report.CashDifferences != 0 || report.ByMonth.Any(m => m.CashDifferences != 0);
        var byMonth = new ReportTable(
            ProfitText.ByMonth.For(language),
            [
                new(ProfitText.ColumnMonth.For(language), ReportColumnKind.Text),
                .. ShopParts.ShowsGym
                    ? new ReportColumn[]
                    {
                        new(ProfitText.Subscriptions.For(language), ReportColumnKind.Money),
                        new(ProfitText.PrivateTraining.For(language), ReportColumnKind.Money),
                    }
                    : [],
                new(ProfitText.Cafeteria.For(language), ReportColumnKind.Money),
                new(ProfitText.Revenue.For(language), ReportColumnKind.Money),
                .. bought ? new[] { new ReportColumn(ProfitText.Purchases.For(language), ReportColumnKind.Money) } : [],
                new(ProfitText.Expenses.For(language), ReportColumnKind.Money),
                .. counted ? new[] { new ReportColumn(ProfitText.CashDifferences.For(language), ReportColumnKind.Money) } : [],
                new(ProfitText.Profit.For(language), ReportColumnKind.Money),
            ],
            report.ByMonth.Select(m => (IReadOnlyList<ReportCell>)
            [
                new ReportCell(FinanceMonths.Name(m.Year, m.Month, language), string.Create(CultureInfo.InvariantCulture, $"{m.Year:0000}-{m.Month:00}")),
                .. ShopParts.ShowsGym ? new[] { Amount(m.Subscriptions), Amount(m.PrivateTraining) } : [],
                Amount(m.Cafeteria),
                Amount(m.Revenue),
                .. bought ? new[] { Amount(m.Purchases) } : [],
                Amount(m.Expenses),
                .. counted ? new[] { Amount(m.CashDifferences) } : [],
                Amount(m.Profit),
            ]).ToList());

        return new ReportDocument(
            "profit",
            ProfitText.Title.For(language),
            ReportTables.RangeText(report.From, report.To, language),
            report.From,
            report.To,
            [
                Total(ProfitText.Revenue, report.Revenue, currency, language),
                Total(ProfitText.Expenses, report.Expenses, currency, language),
                Total(ProfitLabel(report.Profit), report.Profit, currency, language),
                .. ShopParts.ShowsGym
                    ? new[]
                    {
                        Total(ProfitText.Subscriptions, report.Subscriptions, currency, language),
                        Total(ProfitText.PrivateTraining, report.PrivateTraining, currency, language),
                    }
                    : [],
                Total(ProfitText.Cafeteria, report.Cafeteria, currency, language),
                .. bought ? new[] { Total(ProfitText.Purchases, report.Purchases, currency, language) } : [],
                .. counted ? new[] { Total(ProfitText.CashDifferences, report.CashDifferences, currency, language) } : [],
                .. report.Withdrawals != 0 ? new[] { Total(ProfitText.Withdrawals, report.Withdrawals, currency, language) } : [],
            ],
            [revenue, expenses, byMonth]);
    }

    /// <summary>What stands under the profit, never inside it (A1): refunds already taken off, the management's own withdrawals, the goods in stock, the old raw materials expenses.</summary>
    public static IReadOnlyList<string> Notes(ProfitReportDto report, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(report);
        string Amount(decimal value) => Money.Format(report.Currency, value, language);
        var notes = new List<string>();
        if (report.Refunds != 0)
        {
            notes.Add(ProfitText.RefundsNote.Format(language, Amount(report.Refunds)));
        }

        if (report.Withdrawals != 0)
        {
            notes.Add(ProfitText.WithdrawalsNote.Format(language, Amount(report.Withdrawals)));
        }

        if (report.StockValue is { } stock)
        {
            notes.Add(ProfitText.StockNote.Format(language, Amount(stock)));
        }

        if (report.RawMaterialsExpenses != 0)
        {
            notes.Add(SectionProfitText.RawMaterials.Format(language, Amount(report.RawMaterialsExpenses)));
        }

        return notes;
    }

    /// <summary>A cash difference with its sign in front: "− $7.00" (short), "+ $3.00" (over), "$0.00".</summary>
    public static string Signed(decimal value, Currency currency, AppLanguage language) =>
        (value < 0 ? "− " : value > 0 ? "+ " : "") + Money.Format(currency, Math.Abs(value), language);

    private static IReadOnlyList<ReportCell> Row(params ReportCell[] cells) => cells;

    private static ReportTotal Total(LocalText label, decimal amount, Currency currency, AppLanguage language)
    {
        var cell = ReportTables.MoneyCell(amount, currency, language);
        return new ReportTotal(label.For(language), cell.Display, cell.Raw, true);
    }
}
