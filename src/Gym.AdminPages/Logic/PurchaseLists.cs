using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Controls;

namespace Gym.Admin.Logic;

/// <summary>The totals and states of the Purchase bills page.</summary>
public static class PurchaseLists
{
    /// <summary>Bills minus returns, and what is left to pay (a credit on one bill does not hide another's debt). Cancelled ones do not count.</summary>
    public static (CurrencyAmounts Total, CurrencyAmounts Left) Totals(IEnumerable<PurchaseSummaryDto> bills)
    {
        ArgumentNullException.ThrowIfNull(bills);
        var valid = bills.Where(b => b.Cancelled is null).ToList();
        return (
            CurrencyAmounts.Sum(valid.Select(b => (b.Currency, b.Kind == PurchaseKind.Return ? -b.Total : b.Total))),
            CurrencyAmounts.Sum(valid.Select(b => (b.Currency, Math.Max(0, b.Remaining)))));
    }

    public static (PillTone Tone, LocalText Text) State(PurchaseSummaryDto bill)
    {
        ArgumentNullException.ThrowIfNull(bill);
        return bill switch
        {
            { Cancelled: not null } => (PillTone.Neutral, AccountingUiText.CancelledPill),
            { Kind: PurchaseKind.Return } => (PillTone.Info, PurchasesText.Returned),
            { Remaining: <= 0 } => (PillTone.Good, PurchasesText.Paid),
            { Paid: > 0 } => (PillTone.Warning, PurchasesText.PartPaid),
            _ => (PillTone.Bad, PurchasesText.Unpaid),
        };
    }
}
