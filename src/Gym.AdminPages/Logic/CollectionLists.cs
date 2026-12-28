using System.Globalization;
using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>One time the boxes were emptied, in the list. <see cref="IsMatched"/>: every box was counted and nothing was missing.</summary>
public sealed record CollectionRow(
    CashCollectionDto Collection, string When, string Number, string Boxes, string By, string Taken, string Difference, bool IsShort, bool HasDifference,
    bool IsMatched, bool IsCancelled);

/// <summary>The list of the past ones (A2) and its totals; cancelled ones stay in the list and out of the totals.</summary>
public static class CollectionLists
{
    public static IReadOnlyList<CollectionRow> Rows(IEnumerable<CashCollectionDto> collections, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(collections);
        return collections.OrderByDescending(c => c.At).ThenByDescending(c => c.Number).Select(c => new CollectionRow(
            c,
            c.At.ToLocalTime().ToString("yyyy/MM/dd · HH:mm", CultureInfo.InvariantCulture),
            CollectionsText.Number.Format(language, c.Number),
            string.Join(language == AppLanguage.Arabic ? "، " : ", ", c.Lines.Select(l => HrFormat.Name(l.NameEn, l.NameAr, language))),
            CollectionsText.ByInto.Format(language, c.TakenBy, HrFormat.Name(c.ToBoxNameEn, c.ToBoxNameAr, language)),
            AccountingFormat.Pair(c.Taken, language).Replace(" · ", "\n", StringComparison.Ordinal),
            CollectionForm.DifferenceText(c, language).Replace(" · ", "\n", StringComparison.Ordinal),
            c.Lines.Any(l => AccountingFormat.IsBelowZero(l.Difference)),
            c.Lines.Any(l => !l.Difference.IsZero),
            c.Lines.All(l => l.WasCounted && l.Difference.IsZero),
            c.Cancelled is not null)).ToList();
    }

    public static (CurrencyAmounts Taken, CurrencyAmounts Difference) Totals(IEnumerable<CashCollectionDto> collections)
    {
        ArgumentNullException.ThrowIfNull(collections);
        var valid = collections.Where(c => c.Cancelled is null).ToList();
        return (KindTotals.Sum(valid.Select(c => c.Taken)), KindTotals.Sum(valid.Select(c => c.Difference)));
    }
}
