using System.Globalization;
using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Logic;

public sealed record UnrecordedRow(string When, string Item, string Quantity, string Sale, string Cashier, long SaleId);

/// <summary>One cashier's total: "12 · 3.5 kg" (the pieces and each unit on its own) and in how many sales.</summary>
public sealed record UnrecordedCashier(int Id, string Name, string Quantity, string Sales);

/// <summary>What was sold above the recorded stock (docs/PLAN.md "Selling (Deniz)"): the lines and the total per cashier.</summary>
public static class UnrecordedLists
{
    public static IReadOnlyList<UnrecordedRow> Rows(IEnumerable<UnrecordedSaleDto> lines, AppLanguage language) =>
        lines.OrderByDescending(l => l.At).Select(l => new UnrecordedRow(
            DateText.DateAndTime(l.At, language), HrFormat.Name(l.NameEn, l.NameAr, language), AccountingFormat.QuantityWithUnit(l.Quantity, l.Unit, language),
            l.Number.ToString(CultureInfo.InvariantCulture), l.CashierName, l.SaleId)).ToList();

    /// <summary>The cashiers with the most such sales first.</summary>
    public static IReadOnlyList<UnrecordedCashier> Cashiers(IReadOnlyList<UnrecordedSaleDto> lines, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return lines
            .GroupBy(l => (l.CashierId, l.CashierName))
            .OrderByDescending(g => g.Select(l => l.SaleId).Distinct().Count()).ThenBy(g => g.Key.CashierName, StringComparer.CurrentCulture)
            .Select(g => new UnrecordedCashier(
                g.Key.CashierId, g.Key.CashierName, Total(g, language), UnrecordedText.InSales.Format(language, NumberText.Format(g.Select(l => l.SaleId).Distinct().Count()))))
            .ToList();
    }

    /// <summary>Pieces, kilos, litres never added together.</summary>
    public static string Total(IEnumerable<UnrecordedSaleDto> lines, AppLanguage language) => string.Join(
        " · ", lines.GroupBy(l => l.Unit).OrderBy(g => g.Key).Select(g => AccountingFormat.QuantityWithUnit(QuantityRules.Trim(g.Sum(l => l.Quantity)), g.Key, language)));
}
