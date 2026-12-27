using Gym.Contracts;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>An item on the Warehouses page: one quantity per warehouse, in the report's order.</summary>
public sealed record WarehouseStockLine(string Name, string Unit, IReadOnlyList<string> Quantities, string Total, bool IsLow, string UnitCost, string Value);

/// <summary>What the Warehouses page lists.</summary>
public static class WarehouseLists
{
    /// <summary>The items matching a name (raw materials first), or only those below their minimum.</summary>
    public static IReadOnlyList<WarehouseStockLine> Lines(WarehouseStockReportDto report, string? query, bool lowOnly, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(report);
        var text = query?.Trim() ?? "";
        string Amount(decimal? value) => value is { } amount ? Money.Format(report.Currency, amount, language) : AdminText.Dash.For(language);
        return report.Rows
            .Where(r => !lowOnly || r.IsLow)
            .Where(r => text.Length == 0
                        || r.NameEn.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                        || r.NameAr.Contains(text, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(r => r.IsForSale).ThenBy(r => HrFormat.Name(r.NameEn, r.NameAr, language), StringComparer.CurrentCulture)
            .Select(r => new WarehouseStockLine(
                HrFormat.Name(r.NameEn, r.NameAr, language),
                Pages.AccountingText.Unit(r.Unit).For(language),
                report.Warehouses.Select(w => AccountingFormat.Quantity(r.QuantityIn(w.Id))).ToList(),
                AccountingFormat.Quantity(r.Total),
                r.IsLow,
                Amount(r.UnitCost),
                Amount(r.Value)))
            .ToList();
    }

    /// <summary>"Milk 6 L · Coffee beans 0.75 kg".</summary>
    public static string Items(StockDocumentDto document, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(document);
        return string.Join(" · ", document.Lines.Select(l => HrFormat.Name(l.NameEn, l.NameAr, language) + " " + AccountingFormat.QuantityWithUnit(l.Quantity, l.Unit, language)));
    }
}
