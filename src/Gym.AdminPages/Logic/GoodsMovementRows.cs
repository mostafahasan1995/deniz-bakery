using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>
/// An item of the goods movement report on screen (A2): opening + in − out = closing, and what was used up. As quantities, or
/// as values (without the currency sign, which stands over the table).
/// </summary>
public sealed record GoodsMovementLine(
    string Name, string Unit, string Opening, string Bought, string Received, string? ReceivedFrom, string Sold, string Used, string ToSupplier, string Sent, string Counted,
    string Closing, string Consumed, bool IsShort);

/// <summary>What the Warehouses page lists for a period.</summary>
public static class GoodsMovementRows
{
    /// <summary>
    /// Sold is what stayed sold (less what customers brought back), and used is issued and thrown away together: the paper and
    /// the file have each of them apart. A value that is not known is a dash.
    /// </summary>
    public static IReadOnlyList<GoodsMovementLine> Lines(GoodsMovementReportDto report, IReadOnlyList<WarehouseDto> warehouses, bool values, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(warehouses);
        return report.Rows
            .OrderBy(r => r.IsForSale).ThenBy(r => HrFormat.Name(r.NameEn, r.NameAr, language), StringComparer.CurrentCulture)
            .Select(r =>
            {
                var amounts = values ? r.Value : r.Quantity;
                string Text(Func<GoodsAmountsDto, decimal> of) => amounts is null ? AdminText.Dash.For(language)
                    : !values ? AccountingFormat.Quantity(of(amounts))
                    : of(amounts) < 0 ? BidiText.Ltr(Money.FormatAmount(report.Currency, of(amounts)))
                    : Money.FormatAmount(report.Currency, of(amounts));
                return new GoodsMovementLine(
                    HrFormat.Name(r.NameEn, r.NameAr, language),
                    AccountingText.Unit(r.Unit).For(language),
                    Text(a => a.Opening), Text(a => a.Bought), Text(a => a.Received), From(r, warehouses, language),
                    Text(a => a.Sold - a.BroughtBack), Text(a => a.Issued + a.Wasted), Text(a => a.ReturnedToSupplier), Text(a => a.Sent), Text(a => a.Counted),
                    Text(a => a.Closing), Text(a => a.Consumed),
                    r.Quantity.Counted < 0);
            })
            .ToList();
    }

    /// <summary>"Main warehouse 6 L": where the goods came from; null: from no other warehouse.</summary>
    public static string? From(GoodsMovementRowDto row, IReadOnlyList<WarehouseDto> warehouses, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(row);
        var text = string.Join(" · ", row.ReceivedFrom.Select(q =>
            (warehouses.FirstOrDefault(w => w.Id == q.WarehouseId) is { } w ? HrFormat.Name(w.NameEn, w.NameAr, language) + " " : "")
            + AccountingFormat.QuantityWithUnit(q.Quantity, row.Unit, language)));
        return text.Length == 0 ? null : text;
    }
}
