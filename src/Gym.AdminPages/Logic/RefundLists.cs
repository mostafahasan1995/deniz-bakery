using System.Globalization;
using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Station;

namespace Gym.Admin.Logic;

/// <summary>A sale to refund, or a refund that was made.</summary>
public sealed record RefundListRow(string Title, string When, string Detail, string Detail2, string Amount, long? SaleId = null);

/// <summary>The two lists of the Refunds page (A1).</summary>
public static class RefundLists
{
    /// <summary>The sales, newest first; the search takes a receipt number or a cashier. One not on the server yet cannot be refunded.</summary>
    public static IReadOnlyList<RefundListRow> Sales(IReadOnlyList<SaleSummaryDto> sales, string? search, AppLanguage language)
    {
        var words = search?.Trim() ?? "";
        return sales
            .Where(s => !s.IsProvisional)
            .OrderByDescending(s => s.At)
            .Where(s => words.Length == 0
                        || s.Number.ToString(System.Globalization.CultureInfo.InvariantCulture).Contains(words, StringComparison.Ordinal)
                        || (s.LocalNumber?.Contains(words, StringComparison.OrdinalIgnoreCase) ?? false)
                        || s.CashierName.Contains(words, StringComparison.CurrentCultureIgnoreCase)
                        || (s.DebtorName?.Contains(words, StringComparison.CurrentCultureIgnoreCase) ?? false))
            .Select(s => new RefundListRow(
                RefundsText.OfReceipt.Format(language, SyncText.ReceiptNumber(s.Number, s.LocalNumber, language)),
                DateText.DateAndTime(s.At, language),
                s.CashierName,
                s.DebtorName is { } name ? RefundsText.OnAccount.Format(language, name) : BidiText.HasRtl(s.Station) ? s.Station : BidiText.Ltr(s.Station), // "Cafeteria 1", not "1 Cafeteria"
                Money.Format(s.Currency, s.PaidAmount, language),
                s.Id))
            .ToList();
    }

    public static IReadOnlyList<RefundListRow> Refunds(IReadOnlyList<RefundDto> refunds, IReadOnlyList<CashBoxDto> boxes, AppLanguage language) =>
        refunds.OrderByDescending(r => r.At).Select(r => new RefundListRow(
            r.Kind == RefundKind.Sale
                ? RefundsText.OfReceipt.Format(language, r.SaleNumber is { } number ? number.ToString(CultureInfo.InvariantCulture) : AdminText.Dash.For(language))
                : RefundsText.OfMember.Format(language, r.MemberName ?? AdminText.Dash.For(language)),
            AccountingUiText.Joined.Format(language, RefundsText.Number.Format(language, r.Number), DateText.DateAndTime(r.At, language)),
            r.Reason,
            AccountingUiText.Joined.Format(
                language,
                boxes.FirstOrDefault(b => b.Id == r.CashBoxId) is { } box ? HrFormat.Name(box.NameEn, box.NameAr, language)
                    : r.OnAccount ? RefundsText.OffTheDebt.For(language) : AdminText.Dash.For(language),
                r.CreatedBy),
            Money.Format(r.Currency, r.Amount, language))).ToList();

    public static CurrencyAmounts Total(IEnumerable<RefundDto> refunds) =>
        refunds.Where(r => !r.OnAccount).Aggregate(CurrencyAmounts.Zero, (sum, r) => sum.Plus(CurrencyAmounts.Of(r.Currency, r.Amount)));
}
