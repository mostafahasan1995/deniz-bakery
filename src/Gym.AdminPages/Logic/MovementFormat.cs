using System.Globalization;
using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>What a cash movement was, in words (A2): its kind, and what the amount was for in the language on screen.</summary>
public static class MovementFormat
{
    /// <summary>"Sale", "Emptying the boxes", "Cancelled: Transfer out".</summary>
    public static string Kind(CashMovementDto movement, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(movement);
        var kind = (movement.CollectionId is not null && CashLogRules.IsTransfer(movement.Type) ? CollectionsText.Movement : AccountingText.Movement(movement.Type)).For(language);
        return movement.ReversesId is null ? kind : AccountingText.Cancelled.Format(language, kind);
    }

    /// <summary>"Water x2, Coffee x1", "Sami Haddad · 1 month", "To Main box · evening": who, what, and the note, each once.</summary>
    public static string Detail(CashMovementDto movement, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(movement);
        var parts = new List<string>();
        void Add(string? text)
        {
            var clean = text?.Trim();
            if (!string.IsNullOrEmpty(clean) && !parts.Contains(clean, StringComparer.CurrentCultureIgnoreCase))
            {
                parts.Add(clean);
            }
        }

        if (movement.Detail is { } detail)
        {
            Add(detail.Party);
            var subject = Either(detail.SubjectEn, detail.SubjectAr, language);
            Add(subject is not null && CashLogRules.IsTransfer(movement.Type)
                ? (movement.Amount < 0 ? CollectionsText.ToBox : CollectionsText.FromBox).Format(language, subject)
                : subject);
            if (detail.Purpose is { } purpose)
            {
                Add(VouchersText.Purpose(purpose).For(language));
            }

            if (detail.SaleNumber is > 0)
            {
                Add(RefundsText.OfReceipt.Format(language, detail.SaleNumber.Value.ToString(CultureInfo.InvariantCulture)));
            }
        }

        Add(movement.Note);
        return string.Join(" · ", parts);
    }

    /// <summary>The kinds the log can be filtered by: the two sides of a transfer are one.</summary>
    public static IReadOnlyList<(CashMovementType Type, LocalText Text)> Filters { get; } =
        Enum.GetValues<CashMovementType>()
            .Where(t => t != CashMovementType.TransferIn)
            .Select(t => (t, t == CashMovementType.TransferOut ? CollectionsText.Transfers : AccountingText.Movement(t)))
            .ToList();

    private static string? Either(string? en, string? ar, AppLanguage language) =>
        language == AppLanguage.Arabic
            ? (string.IsNullOrWhiteSpace(ar) ? en : ar)
            : (string.IsNullOrWhiteSpace(en) ? ar : en);
}

/// <summary>What came in and went out for one kind of operation, as text.</summary>
public sealed record KindTotalRow(string Kind, string InSyp, string OutSyp, string InUsd, string OutUsd, bool IsTotal = false);

/// <summary>The totals per kind of a statement or of the log: the transfers between boxes stand under the total, not in it.</summary>
public static class KindTotals
{
    public static IReadOnlyList<KindTotalRow> Rows(IReadOnlyList<CashKindTotalDto>? kinds, AppLanguage language)
    {
        if (kinds is not { Count: > 0 })
        {
            return [];
        }

        var others = kinds.Where(k => !CashLogRules.IsTransfer(k.Type)).ToList();
        return
        [
            .. others.Select(k => Row(AccountingText.Movement(k.Type).For(language), k.In, k.Out, language)),
            Row(CollectionsText.TotalKinds.For(language), Sum(others.Select(k => k.In)), Sum(others.Select(k => k.Out)), language) with { IsTotal = true },
            .. kinds.Where(k => CashLogRules.IsTransfer(k.Type)).Select(k => Row(AccountingText.Movement(k.Type).For(language), k.In, k.Out, language)),
        ];
    }

    public static CurrencyAmounts Sum(IEnumerable<CurrencyAmounts> amounts)
    {
        ArgumentNullException.ThrowIfNull(amounts);
        return amounts.Aggregate(CurrencyAmounts.Zero, (sum, a) => sum.Plus(a));
    }

    private static KindTotalRow Row(string kind, CurrencyAmounts into, CurrencyAmounts outOf, AppLanguage language)
    {
        string Text(CurrencyAmounts amounts, Currency currency) =>
            amounts.In(currency) == 0 ? AdminText.Dash.For(language) : Money.Format(currency, amounts.In(currency), language);
        return new KindTotalRow(kind, Text(into, Currency.Syp), Text(outOf, Currency.Syp), Text(into, Currency.Usd), Text(outOf, Currency.Usd));
    }
}
