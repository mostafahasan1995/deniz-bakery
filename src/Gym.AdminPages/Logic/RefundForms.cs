using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Station;

namespace Gym.Admin.Logic;

/// <summary>The refund forms (A1): a sale, whole or some items, and a subscription.</summary>
public static class RefundForms
{
    public static IReadOnlyList<RefundableLine> Lines(ReceiptDto sale, IReadOnlyList<RefundDto> before) => SaleRefunds.Lines(sale, before);

    public static decimal Amount(ReceiptDto sale, IReadOnlyList<RefundDto> before, IReadOnlyList<RefundSaleLineRequest> wanted) => SaleRefunds.Amount(sale, before, wanted);

    public static (IReadOnlyList<RefundSaleLineRequest> Lines, IReadOnlyList<LocalText?> Errors) Wanted(IReadOnlyList<RefundLineInput> typed) => SaleRefunds.Wanted(typed);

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
