using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>An item of a sale and how many of it can still be given back.</summary>
public sealed record RefundableLine(int ProductId, string NameEn, string NameAr, int Sold, int Left);

/// <summary>What the person typed for one item.</summary>
public sealed record RefundLineInput(RefundableLine Line, string? Quantity, bool Waste);

/// <summary>The refund forms (A1): a sale, whole or some items, and a subscription.</summary>
public static class RefundForms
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

    /// <summary>The items with a quantity; an error for each line that is not a whole number up to what is left.</summary>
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

            var (value, _) = FormChecks.WholeNumber(input.Quantity, 0, input.Line.Left);
            errors.Add(value is null ? RefundsText.UpToLeft : null);
            if (value is > 0)
            {
                lines.Add(new RefundSaleLineRequest(input.Line.ProductId, value.Value, input.Waste));
            }
        }

        return (lines, errors);
    }

    public sealed record SaleResult(RefundSaleRequest? Request, LocalText? LinesError, IReadOnlyList<LocalText?> LineErrors, LocalText? ReasonError, LocalText? BoxError);

    public static SaleResult Sale(IReadOnlyList<RefundLineInput> typed, string? reason, int? boxId, bool onAccount)
    {
        var (lines, errors) = Wanted(typed);
        var (text, reasonError) = FormChecks.Required(reason);
        LocalText? linesError = lines.Count == 0 && errors.All(e => e is null) ? AccountingErrors.InvalidRefund : null;
        LocalText? boxError = boxId is null && !onAccount ? AdminText.Required : null;
        var valid = linesError is null && reasonError is null && boxError is null && errors.All(e => e is null);
        return new SaleResult(valid ? new RefundSaleRequest(text!, lines, onAccount ? null : boxId) : null, linesError, errors, reasonError, boxError);
    }

    public sealed record SubscriptionResult(RefundSubscriptionRequest? Request, LocalText? AmountError, LocalText? ReasonError, LocalText? BoxError);

    public static SubscriptionResult Subscription(string? amount, Currency currency, string? reason, int? boxId, bool endNow)
    {
        var (value, amountError) = FinanceForms.PositiveAmount(amount, currency);
        var (text, reasonError) = FormChecks.Required(reason);
        return value is { } positive && text is not null && boxId is { } box
            ? new SubscriptionResult(new RefundSubscriptionRequest(text, positive, currency, box, endNow), null, null, null)
            : new SubscriptionResult(null, amountError, reasonError, boxId is null ? AdminText.Required : null);
    }
}
