using System.Globalization;
using Gym.Contracts;
using Gym.Domain;

namespace Gym.UI.Station;

/// <summary>An item of a sale and how many of it can still be given back.</summary>
public sealed record RefundableLine(int ProductId, string NameEn, string NameAr, int Sold, int Left);

/// <summary>What the person typed for one item.</summary>
public sealed record RefundLineInput(RefundableLine Line, string? Quantity, bool Waste);

/// <summary>The refund of a sale (A1; A2 also at the till) without WPF: what can come back, what it is worth, what was typed.</summary>
public static class SaleRefunds
{
    public static IReadOnlyList<RefundableLine> Lines(ReceiptDto sale, IReadOnlyList<RefundDto> before)
    {
        ArgumentNullException.ThrowIfNull(sale);
        var given = before.SelectMany(r => r.Lines ?? []).GroupBy(l => l.ProductId).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
        return sale.Lines.GroupBy(l => l.ProductId)
            .Select(g => (Line: g.First(), Sold: g.Sum(l => l.Quantity)))
            .Select(x => new RefundableLine(x.Line.ProductId, x.Line.NameEn, x.Line.NameAr, x.Sold, Math.Max(0, x.Sold - given.GetValueOrDefault(x.Line.ProductId))))
            .ToList();
    }

    /// <summary>
    /// What the customer gets back, in the currency of the sale's payment, as the server works it out: the items' share of what
    /// was paid; the last items take all that is left of it.
    /// </summary>
    public static decimal Amount(ReceiptDto sale, IReadOnlyList<RefundDto> before, IReadOnlyList<RefundSaleLineRequest> wanted)
    {
        ArgumentNullException.ThrowIfNull(sale);
        var left = sale.PaidAmount - before.Sum(r => r.Amount);
        if (Lines(sale, before).All(l => l.Left == wanted.Where(w => w.ProductId == l.ProductId).Sum(w => w.Quantity)))
        {
            return left;
        }

        var share = sale.Total == 0 ? 0 : sale.PaidAmount / sale.Total;
        return Math.Min(left, wanted.Sum(w => CurrencyRules.Round(sale.Lines.First(l => l.ProductId == w.ProductId).UnitPrice * w.Quantity * share, sale.Currency)));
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
                lines.Add(new RefundSaleLineRequest(input.Line.ProductId, value, input.Waste));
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
