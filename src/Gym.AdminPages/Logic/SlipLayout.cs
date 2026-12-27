using System.Globalization;
using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>A line of a slip: what, and its value.</summary>
public sealed record SlipRow(string Label, string Value);

/// <summary>The goods of a bill or a stock document: the headers and the rows (the first column is the item).</summary>
public sealed record SlipTable(IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows);

/// <summary>
/// A document on paper (A1): a voucher, a transfer between boxes, a stock document, a purchase bill. The same record is
/// drawn on screen and printed, in one language. <see cref="IsWide"/>: a table of many columns, on A4 instead of A5.
/// </summary>
public sealed record PaperSlip(
    AppLanguage Language,
    string Title,
    string Date,
    string? Cancelled,
    IReadOnlyList<SlipRow> Rows,
    SlipRow? Total,
    SlipTable? Lines,
    IReadOnlyList<SlipRow> Sums,
    IReadOnlyList<string> Signatures,
    string JobName,
    bool IsWide = false);

/// <summary>Builds the slips of the accounting documents.</summary>
public static partial class SlipLayout
{
    /// <summary>سند قبض / سند دفع: the box, the name, what for, the amount in the currency really taken or paid.</summary>
    public static PaperSlip Voucher(VoucherDto voucher, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(voucher);
        var receipt = voucher.Kind == VoucherKind.Receipt;
        var rows = new List<SlipRow>
        {
            new((receipt ? VouchersText.SlipFrom : VouchersText.SlipTo).For(language), Or(voucher.PartyName, VouchersText.NoName, language)),
            new(VouchersText.SlipFor.For(language), VouchersText.Purpose(voucher.Purpose).For(language)),
        };
        if (voucher.BillNumber is { } bill)
        {
            rows.Add(new(VouchersText.SlipBill.For(language), AccountingUiText.NumberSign.Format(language, bill)));
        }

        if (!string.IsNullOrWhiteSpace(voucher.Reason))
        {
            rows.Add(new(AccountingUiText.Reason.For(language), BidiText.FixNumbers(voucher.Reason, language)));
        }

        rows.Add(new(AccountingUiText.Box.For(language), HrFormat.Name(voucher.CashBoxNameEn, voucher.CashBoxNameAr, language)));
        if (voucher.SettledCurrency is { } settled && settled != voucher.Currency && voucher.SettledAmount is { } amount)
        {
            rows.Add(new(VouchersText.SlipSettles.For(language), Money.Format(settled, amount, language)));
            if (voucher.ExchangeRate is { } rate)
            {
                rows.Add(new(VouchersText.SlipRate.For(language), CommonText.RateChip.Format(language, Money.FormatSyp(rate, language))));
            }
        }

        rows.Add(new(VouchersText.SlipBy.For(language), voucher.CreatedBy));
        return new PaperSlip(
            language,
            (receipt ? VouchersText.ReceiptNumber : VouchersText.PaymentNumber).Format(language, voucher.Number),
            DateText.ShortDate(voucher.Date, language),
            voucher.Cancelled is { } cancelled ? AccountingFormat.Cancelled(cancelled, language) : null,
            rows,
            new SlipRow(AccountingUiText.Amount.For(language), Money.Format(voucher.Currency, voucher.Amount, language)),
            null,
            [],
            [VouchersText.SignPayer.For(language), VouchersText.SignReceiver.For(language)],
            Job(receipt ? "receipt" : "payment", voucher.Number));
    }

    /// <summary>Money moved between two boxes.</summary>
    public static PaperSlip CashTransfer(CashTransferDto transfer, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(transfer);
        var rows = new List<SlipRow>
        {
            new(CashBoxesText.FromBox.For(language), HrFormat.Name(transfer.FromBoxNameEn, transfer.FromBoxNameAr, language)),
            new(CashBoxesText.ToBox.For(language), HrFormat.Name(transfer.ToBoxNameEn, transfer.ToBoxNameAr, language)),
        };
        if (!string.IsNullOrWhiteSpace(transfer.Note))
        {
            rows.Add(new(AdminText.Note.For(language), BidiText.FixNumbers(transfer.Note, language)));
        }

        rows.Add(new(VouchersText.SlipBy.For(language), transfer.CreatedBy));
        return new PaperSlip(
            language,
            CashBoxesText.TransferNumber.Format(language, transfer.Number),
            DateText.ShortDate(transfer.Date, language),
            transfer.Cancelled is { } cancelled ? AccountingFormat.Cancelled(cancelled, language) : null,
            rows,
            new SlipRow(AccountingUiText.Amount.For(language), Money.Format(transfer.Currency, transfer.Amount, language)),
            null,
            [],
            [VouchersText.SignPayer.For(language), VouchersText.SignReceiver.For(language)],
            Job("transfer", transfer.Number));
    }

    private static string Or(string? value, LocalText empty, AppLanguage language) => string.IsNullOrWhiteSpace(value) ? empty.For(language) : value;

    private static string Job(string kind, long number) => string.Create(CultureInfo.InvariantCulture, $"TITANFIT {kind} {number}");
}
