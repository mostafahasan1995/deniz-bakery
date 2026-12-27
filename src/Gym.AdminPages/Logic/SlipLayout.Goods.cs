using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>The slips with goods: a purchase bill or return, a transfer between warehouses, goods used or thrown away.</summary>
public static partial class SlipLayout
{
    /// <summary>A purchase bill: its items, discount, payments and what is left; total − payments − returns is what is left.</summary>
    public static PaperSlip Purchase(PurchaseBillDto bill, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(bill);
        var summary = bill.Summary;
        var currency = summary.Currency;
        var isReturn = summary.Kind == PurchaseKind.Return;
        string Amount(decimal value) => Money.Format(currency, value, language);
        var rows = new List<SlipRow> { new(PurchasesText.SlipSupplier.For(language), summary.SupplierName) };
        if (!string.IsNullOrWhiteSpace(summary.SupplierBillNo))
        {
            rows.Add(new(PurchasesText.SupplierBillNo.For(language), BidiText.Ltr(summary.SupplierBillNo)));
        }

        if (!string.IsNullOrWhiteSpace(bill.Note))
        {
            rows.Add(new(AdminText.Note.For(language), BidiText.FixNumbers(bill.Note, language)));
        }

        rows.Add(new(VouchersText.SlipBy.For(language), bill.CreatedBy));

        var sums = new List<SlipRow>();
        if (bill.Discount != 0)
        {
            sums.Add(new(PurchasesText.SlipSubtotal.For(language), Amount(bill.Subtotal)));
            sums.Add(new(PurchasesText.SlipDiscount.For(language), Amount(-bill.Discount)));
        }

        sums.Add(new(GoodsText.Total.For(language), Amount(bill.Total)));
        if (!isReturn)
        {
            sums.AddRange(bill.Payments.Where(p => p.Cancelled is null).Select(p => new SlipRow(
                PurchasesText.SlipPayment.Format(language, p.Number, DateText.ShortDate(p.Date, language)),
                Amount(-(p.SettledAmount ?? p.Amount)))));
            if (summary.Returned != 0)
            {
                sums.Add(new(PurchasesText.SlipReturned.For(language), Amount(-summary.Returned)));
            }
        }

        return new PaperSlip(
            language,
            (isReturn ? PurchasesText.ReturnNumber : PurchasesText.BillNumber).Format(language, summary.Number),
            DateText.ShortDate(summary.Date, language),
            summary.Cancelled is { } cancelled ? AccountingFormat.Cancelled(cancelled, language) : null,
            rows,
            isReturn || summary.Cancelled is not null ? null : new SlipRow(PurchasesText.SlipLeft.For(language), Amount(summary.Remaining)),
            new SlipTable(
                [GoodsText.Item.For(language), GoodsText.Quantity.For(language), GoodsText.UnitCost.For(language), GoodsText.Total.For(language)],
                bill.Lines.Select(l => (IReadOnlyList<string>)
                [
                    HrFormat.Name(l.NameEn, l.NameAr, language),
                    AccountingFormat.QuantityWithUnit(l.Quantity, l.Unit, language),
                    CurrencyRules.Round(l.UnitCost, currency) == l.UnitCost ? Amount(l.UnitCost) : BidiText.Ltr(AccountingFormat.Plain(l.UnitCost)),
                    Amount(l.LineTotal),
                ]).ToList()),
            sums,
            [],
            Job(isReturn ? "return" : "bill", summary.Number));
    }

    /// <summary>"Goods transfer no. 3".</summary>
    public static string StockTitle(StockDocumentDto document, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(document);
        return (document.Kind switch
        {
            StockDocumentKind.Transfer => WarehousesText.TransferNumber,
            StockDocumentKind.Waste => WarehousesText.WasteNumber,
            _ => WarehousesText.IssueNumber,
        }).Format(language, document.Number);
    }

    public static PaperSlip StockDocument(StockDocumentDto document, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(document);
        var rows = new List<SlipRow>
        {
            new(PurchasesText.OutOfWarehouse.For(language), HrFormat.Name(document.FromWarehouseNameEn, document.FromWarehouseNameAr, language)),
        };
        if (document.ToWarehouseNameEn is { } toEn)
        {
            rows.Add(new(PurchasesText.IntoWarehouse.For(language), HrFormat.Name(toEn, document.ToWarehouseNameAr ?? toEn, language)));
        }

        if (!string.IsNullOrWhiteSpace(document.Note))
        {
            rows.Add(new((document.Kind == StockDocumentKind.Transfer ? AdminText.Note : AccountingUiText.Reason).For(language), BidiText.FixNumbers(document.Note, language)));
        }

        rows.Add(new(VouchersText.SlipBy.For(language), document.CreatedBy));
        IReadOnlyList<string> signatures = document.Kind == StockDocumentKind.Transfer
            ? [Sign(WarehousesText.GivenBy, document.GivenBy, language), Sign(WarehousesText.ReceivedBy, document.ReceivedBy, language)]
            : [];
        return new PaperSlip(
            language,
            StockTitle(document, language),
            DateText.ShortDate(document.Date, language),
            document.Cancelled is { } cancelled ? AccountingFormat.Cancelled(cancelled, language) : null,
            rows,
            null,
            new SlipTable(
                [GoodsText.Item.For(language), GoodsText.Quantity.For(language)],
                document.Lines.Select(l => (IReadOnlyList<string>)
                    [HrFormat.Name(l.NameEn, l.NameAr, language), AccountingFormat.QuantityWithUnit(l.Quantity, l.Unit, language)]).ToList()),
            [],
            signatures,
            Job("stock", document.Number));
    }

    private static string Sign(LocalText label, string? name, AppLanguage language) =>
        string.IsNullOrWhiteSpace(name) ? label.For(language) : AccountingUiText.Joined.Format(language, label.For(language), name);
}
