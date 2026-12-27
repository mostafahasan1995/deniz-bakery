using System.Globalization;
using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>The papers of A2: the official receipt for emptying the boxes, and a sale's receipt opened from a statement.</summary>
public static partial class SlipLayout
{
    /// <summary>
    /// The boxes emptied: per box what the system said, what was counted, the difference, what was taken and what stayed, with
    /// a line to sign for each employee who gave money and for who took it.
    /// </summary>
    public static PaperSlip CashCollection(CashCollectionDto collection, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(collection);
        var rows = new List<SlipRow>
        {
            new(CollectionsText.IntoBox.For(language), HrFormat.Name(collection.ToBoxNameEn, collection.ToBoxNameAr, language)),
            new(CollectionsText.TakenBy.For(language), collection.TakenBy),
        };
        if (!string.IsNullOrWhiteSpace(collection.Note))
        {
            rows.Add(new(AdminText.Note.For(language), BidiText.FixNumbers(collection.Note, language)));
        }

        rows.Add(new(VouchersText.SlipBy.For(language), collection.CreatedBy));
        var signatures = collection.Lines
            .Where(l => l.StaffName is not null && !l.Taken.IsZero).Select(l => l.StaffName!).Distinct(StringComparer.Ordinal)
            .Select(name => CollectionsText.SignGiver.Format(language, name)).ToList();
        if (signatures.Count == 0)
        {
            signatures.Add(CollectionsText.SignGiverBlank.For(language));
        }

        signatures.Add(CollectionsText.SignTaker.Format(language, collection.TakenBy));
        return new PaperSlip(
            language,
            CollectionsText.SlipTitle.Format(language, collection.Number),
            DateText.DateAndTime(collection.At, language),
            collection.Cancelled is { } cancelled ? AccountingFormat.Cancelled(cancelled, language) : null,
            rows,
            new SlipRow(CollectionsText.SlipTotal.For(language), AccountingFormat.Pair(collection.Taken, language)),
            new SlipTable(
                [
                    CollectionsText.ColumnBox.For(language), CollectionsText.ColumnSystem.For(language), CollectionsText.ColumnCounted.For(language),
                    CollectionsText.ColumnDifference.For(language), CollectionsText.ColumnTaken.For(language), CollectionsText.ColumnStays.For(language),
                ],
                collection.Lines.Select(l => (IReadOnlyList<string>)new[]
                {
                    HrFormat.Name(l.NameEn, l.NameAr, language) + (l.StaffName is null ? "" : "\n" + l.StaffName),
                    TwoLines(l.Balance, language), l.WasCounted ? TwoLines(l.Counted, language) : CollectionsText.NotCounted.For(language),
                    (l.WasCounted ? CollectionForm.DifferenceText(l, language) : AdminText.Dash.For(language)).Replace(" · ", "\n", StringComparison.Ordinal),
                    TwoLines(l.Taken, language), TwoLines(l.Remaining, language),
                }).ToList()),
            [new SlipRow(CollectionsText.SlipDifference.For(language), CollectionForm.DifferenceText(collection, language))],
            signatures,
            Job("collection", collection.Number),
            IsWide: true);
    }

    /// <summary>A sale: who sold it, the items, and what was paid.</summary>
    public static PaperSlip Sale(ReceiptDto sale, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(sale);
        var rows = new List<SlipRow>
        {
            new(CollectionsText.Cashier.For(language), sale.CashierName),
            new(CollectionsText.Station.For(language), BidiText.HasRtl(sale.Station) ? sale.Station : BidiText.Ltr(sale.Station)),
        };
        if (sale.DebtorName is { } debtor)
        {
            rows.Add(new(CollectionsText.OnAccountOf.For(language), debtor));
        }

        var sums = new List<SlipRow>();
        if (sale.Currency != sale.PriceCurrency)
        {
            sums.Add(new(CollectionsText.PaidWith.For(language), Money.Format(sale.Currency, sale.PaidAmount, language)));
        }

        return new PaperSlip(
            language,
            CollectionsText.SaleTitle.Format(language, SyncText.ReceiptNumber(sale.Number, sale.LocalNumber, language)),
            DateText.DateAndTime(sale.At, language),
            null,
            rows,
            new SlipRow(ReportsText.ColumnTotal.For(language), Money.Format(sale.PriceCurrency, sale.Total, language)),
            new SlipTable(
                [ReportsText.ColumnItem.For(language), ReportsText.ColumnQuantity.For(language), CollectionsText.Price.For(language), ReportsText.ColumnTotal.For(language)],
                sale.Lines.Select(l => (IReadOnlyList<string>)new[]
                {
                    HrFormat.Name(l.NameEn, l.NameAr, language), l.Quantity.ToString(CultureInfo.InvariantCulture),
                    Money.Format(sale.PriceCurrency, l.UnitPrice, language), Money.Format(sale.PriceCurrency, l.LineTotal, language),
                }).ToList()),
            sums,
            [],
            Job("receipt", sale.Number));
    }

    /// <summary>The pounds, and the dollars on a line of their own when there are any.</summary>
    private static string TwoLines(CurrencyAmounts amounts, AppLanguage language) =>
        amounts.Usd == 0 ? Money.FormatSyp(amounts.Syp, language)
        : amounts.Syp == 0 ? Money.Format(amounts.Usd, language)
        : Money.FormatSyp(amounts.Syp, language) + "\n" + Money.Format(amounts.Usd, language);
}
