using System.Globalization;
using Gym.Contracts;
using Gym.Domain;

namespace Gym.UI.Station;

/// <summary>A line of a sale and how many of it can still be given back; <see cref="LineId"/> null: a sale whose lines have no id.</summary>
public sealed record RefundableLine(int ProductId, string NameEn, string NameAr, int Sold, int Left, long? LineId = null);

/// <summary>What the person typed for one item.</summary>
public sealed record RefundLineInput(RefundableLine Line, string? Quantity, bool Waste);

/// <summary>The refund of a sale (A1; A2 also at the till) without WPF: what can come back, what it is worth, what was typed.</summary>
public static class SaleRefunds
{
    public static IReadOnlyList<RefundableLine> Lines(ReceiptDto sale, IReadOnlyList<RefundDto> before)
    {
        ArgumentNullException.ThrowIfNull(sale);
        var left = Left(sale, before);
        return Keyed(sale)
            .Select(l => new RefundableLine(l.Line.ProductId, l.Line.NameEn, l.Line.NameAr, l.Line.Quantity, left[l.Id], l.Line.LineId == 0 ? null : l.Line.LineId))
            .ToList();
    }

    /// <summary>The lines with an id each, also those that came without one.</summary>
    private static List<(long Id, ReceiptLineDto Line)> Keyed(ReceiptDto sale) => sale.Lines.Select((l, i) => (l.LineId == 0 ? -1L - i : l.LineId, l)).ToList();

    private static List<(long Id, int ProductId, int Quantity)> Numbered(ReceiptDto sale) => Keyed(sale).Select(l => (l.Id, l.Line.ProductId, l.Line.Quantity)).ToList();

    private static IReadOnlyDictionary<long, int> Left(ReceiptDto sale, IReadOnlyList<RefundDto> before) =>
        SaleLineRefunds.Left(Numbered(sale), before.SelectMany(r => r.Lines ?? []).Select(l => (l.LineId, l.ProductId, l.Quantity)));

    /// <summary>
    /// What the customer gets back, in the currency of the sale's payment, as the server works it out: the items' share of what
    /// was paid; the last items take all that is left of it.
    /// </summary>
    public static decimal Amount(ReceiptDto sale, IReadOnlyList<RefundDto> before, IReadOnlyList<RefundSaleLineRequest> wanted)
    {
        ArgumentNullException.ThrowIfNull(sale);
        var left = sale.PaidAmount - before.Sum(r => r.Amount);
        var open = Left(sale, before);
        var lines = SaleLineRefunds.Wanted(Numbered(sale), open, wanted) ?? [];
        if (open.All(l => l.Value == lines.Where(w => w.LineId == l.Key).Sum(w => w.Quantity)))
        {
            return left;
        }

        var share = sale.Total == 0 ? 0 : sale.PaidAmount / sale.Total;
        var prices = Keyed(sale).ToDictionary(l => l.Id, l => l.Line.UnitPrice);
        return Math.Min(left, lines.Sum(w => CurrencyRules.Round(prices[w.LineId] * w.Quantity * share, sale.Currency)));
    }

    /// <summary>The items with a quantity, and an error per typed line that is not a whole number up to what is left.</summary>
    public static (IReadOnlyList<RefundSaleLineRequest> Lines, IReadOnlyList<LocalText?> Errors) Wanted(IReadOnlyList<RefundLineInput> typed)
    {
        ArgumentNullException.ThrowIfNull(typed);
        var lines = new List<RefundSaleLineRequest>();
        var errors = new List<LocalText?>();
        foreach (var input in typed)
        {
            if (string.IsNullOrWhiteSpace(input.Quantity))
            {
                errors.Add(null);
                continue;
            }

            var digits = SearchText.NormalizeDigits(input.Quantity.Trim());
            var valid = int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value <= input.Line.Left;
            errors.Add(valid ? null : RefundText.UpToLeft);
            if (valid && value > 0)
            {
                lines.Add(new RefundSaleLineRequest(input.Line.ProductId, value, input.Waste, input.Line.LineId));
            }
        }

        return (lines, errors);
    }

    public sealed record TillResult(RefundSaleRequest? Request, LocalText? LinesError, bool ReasonMissing);

    /// <summary>A2: the refund at the till. No box is chosen: the money leaves the box of the employee's own open shift.</summary>
    public static TillResult AtTill(IReadOnlyList<RefundLineInput> typed, string? reason, Guid requestId)
    {
        var (lines, errors) = Wanted(typed);
        var error = errors.FirstOrDefault(e => e is not null) ?? (lines.Count == 0 ? RefundText.ChooseItems : (LocalText?)null);
        var missing = string.IsNullOrWhiteSpace(reason);
        return new TillResult(
            error is null && !missing ? new RefundSaleRequest(reason!.Trim(), lines, RequestId: requestId, AtTill: true) : null, error, missing);
    }
}
