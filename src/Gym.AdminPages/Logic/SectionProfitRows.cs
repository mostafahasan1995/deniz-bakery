using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>A section's line on the Section profit page (the last one is the whole gym).</summary>
public sealed record SectionProfitRow(
    string Name, string Revenue, string RevenueParts, string Purchases, string GoodsMoved, string Salaries, string Expenses, string CashDifferences, string Profit, bool IsLoss);

/// <summary>The Section profit page: rows whose revenue − purchases − goods moved − salaries − expenses + cash differences is the net shown.</summary>
public static class SectionProfitRows
{
    public static IReadOnlyList<SectionProfitRow> Of(SectionProfitReportDto report, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(report);
        string Amount(decimal value) => Money.Format(report.Currency, value, language);
        SectionProfitRow Row(string name, SectionProfitDto s) => new(
            name,
            Amount(s.Revenue),
            ShopParts.ShowsGym
                ? SectionProfitText.RevenueParts.Format(language, Amount(s.Subscriptions), Amount(s.PrivateTraining), Amount(s.Sales))
                : SectionProfitText.SalesPart.Format(language, Amount(s.Sales)),
            Amount(s.Purchases),
            Amount(s.GoodsMoved),
            Amount(s.Salaries),
            Amount(s.Expenses),
            Amount(s.CashDifferences),
            Amount(s.Profit),
            s.Profit < 0);

        var all = report.Sections;
        var gym = new SectionProfitDto(
            null, "", "", all.Sum(s => s.Subscriptions), all.Sum(s => s.PrivateTraining), all.Sum(s => s.Sales), report.Purchases, report.Salaries, report.Expenses, all.Sum(s => s.Refunds), all.Sum(s => s.GoodsMoved), report.CashDifferences);
        return [.. all.Where(ShopParts.ShowsProfitOf).Select(s => Row(HrFormat.Name(s.NameEn, s.NameAr, language), s)), Row(AccountingText.WholeGym.For(language), gym)];
    }

    /// <summary>What stands next to the profit, not inside it.</summary>
    public static IReadOnlyList<SlipRow> Notes(SectionProfitReportDto report, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(report);
        string Amount(decimal value) => Money.Format(report.Currency, value, language);
        var notes = new List<SlipRow> { new(AccountingText.StockValueNote.For(language), Amount(report.StockValue)) };
        if (report.Withdrawals != 0)
        {
            notes.Insert(0, new SlipRow(AccountingText.WithdrawalsNote.For(language), Amount(report.Withdrawals)));
        }

        if (report.UnassignedPurchases != 0)
        {
            notes.Insert(0, new SlipRow(AccountingText.UnassignedPurchases.For(language), Amount(report.UnassignedPurchases)));
        }

        if (report.Sections.Sum(s => s.Refunds) is not 0m and var refunds)
        {
            notes.Insert(0, new(SectionProfitText.Refunds.For(language), Amount(refunds)));
        }

        return notes;
    }
}
