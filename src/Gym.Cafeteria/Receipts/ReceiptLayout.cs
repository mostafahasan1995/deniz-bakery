using System.Globalization;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Station;

namespace Gym.Cafeteria.Receipts;

/// <summary>
/// What a printed slip says, line by line, in one language: the sale receipt, the shift (Z) report and the printer
/// test page. Pure data: <see cref="ReceiptView"/> draws it (screen preview and Windows printing), and an ESC/POS
/// printer can later print the same rows as text. The brand name stays TITANFIT in both languages.
/// </summary>
public sealed record ReceiptLayout(AppLanguage Language, IReadOnlyList<ReceiptRow> Rows) : IReceiptSlip
{
    public const string BrandName = ReceiptSlip.BrandName;

    /// <summary>
    /// The sale receipt as it prints (and as the Receipts page shows it). v0.8 (owner, 2026-12-09): every amount in Syrian
    /// pounds only, whatever the customer paid in (<see cref="ReceiptMoney"/>): a dollar price × the rate stored with the
    /// sale (the day's rate when it was sold, also on a reprint), rounded to the gym's SYP rounding step; the total of a
    /// sale paid in pounds is the pounds really taken. No dollar amount and no rate line. Only a dollar sale from before any
    /// rate existed (no rate stored) still prints in dollars. The screens keep dollars and pounds.
    /// </summary>
    /// <param name="paymentMethod">H2: the name of the payment method when it is not cash (else the cash line).</param>
    /// <param name="roundingStep">The gym's SYP rounding step (Settings > Gym rules), for the dollar amounts in pounds.</param>
    public static ReceiptLayout ForSale(ReceiptDto receipt, AppLanguage language, string? paymentMethod = null, int roundingStep = CurrencyRules.DefaultSypRoundingStep)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        var rows = new List<ReceiptRow>
        {
            new(ReceiptRowKind.Brand, BrandName),
            new(ReceiptRowKind.Title, CafeteriaText.ReceiptTitle.For(language)),
            new(ReceiptRowKind.Separator),
            new(ReceiptRowKind.Info, CafeteriaText.ReceiptNumber.For(language), SyncText.ReceiptNumber(receipt.Number, receipt.LocalNumber, language)),
            new(ReceiptRowKind.Info, CafeteriaText.ReceiptDate.For(language), DateText.DateAndTime(receipt.At, language)),
            new(ReceiptRowKind.Info, CafeteriaText.ReceiptStation.For(language), receipt.Station),
            new(ReceiptRowKind.Info, CafeteriaText.ReceiptCashier.For(language), receipt.CashierName),
            new(ReceiptRowKind.Separator),
        };

        // The prices as they were at the sale (dollars, or pounds once the gym works in pounds), printed in pounds.
        var prices = receipt.PriceCurrency;
        var rate = receipt.ExchangeRate;
        var totalSyp = TotalSyp(receipt, roundingStep);
        var shown = totalSyp is null ? prices : Currency.Syp;
        decimal Printed(decimal amount) => ReceiptMoney.ToSyp(amount, prices, rate, roundingStep) ?? amount;
        foreach (var line in receipt.Lines)
        {
            rows.Add(new(ReceiptRowKind.Item, ProductName(line.NameEn, line.NameAr, language)));
            rows.Add(new(ReceiptRowKind.ItemDetail, QuantityTimesPrice(line.Quantity, Printed(line.UnitPrice), shown), Money.Format(shown, Printed(line.LineTotal), language)));
        }

        rows.Add(new(ReceiptRowKind.Separator));
        rows.Add(new(ReceiptRowKind.Total, CafeteriaText.Total.For(language), Money.Format(shown, totalSyp ?? receipt.Total, language)));
        var paidInSyp = receipt.Currency == Currency.Syp;
        rows.Add(new(ReceiptRowKind.Amount, CafeteriaText.ReceiptPayment.For(language),
            receipt.IsOnAccount
                ? CafeteriaStationText.OnAccount.For(language)
                : receipt.PaymentMethodId is not null && paymentMethod is { Length: > 0 } method
                ? method
                : (paidInSyp ? CafeteriaText.CashSyp : CafeteriaText.CashUsd).For(language)));
        if (receipt.DebtorName is { } debtor)
        {
            rows.Add(new(ReceiptRowKind.Info, CafeteriaStationText.OnAccountOf.For(language), debtor));
            if (receipt.PaidNow is > 0 and var part)
            {
                rows.Add(new(ReceiptRowKind.Amount, CafeteriaStationText.PaidAtSale.For(language), Money.Format(receipt.Currency, part, language)));
            }
        }

        if (receipt.CashReceived is { } cash)
        {
            if (paidInSyp || totalSyp is not { } due)
            {
                // Taken in pounds (or a dollar sale without a rate): as handed over.
                rows.Add(new(ReceiptRowKind.Amount, CafeteriaText.CashReceived.For(language), Money.Format(receipt.Currency, cash, language)));
                rows.Add(new(ReceiptRowKind.Amount, CafeteriaText.Change.For(language), Money.Format(receipt.Currency, receipt.Change ?? 0, language)));
            }
            else
            {
                // Taken in dollars: the cash in pounds at the sale's rate, the change so the slip adds up.
                var received = Printed(cash);
                rows.Add(new(ReceiptRowKind.Amount, CafeteriaText.CashReceived.For(language), Money.FormatSyp(received, language)));
                rows.Add(new(ReceiptRowKind.Amount, CafeteriaText.Change.For(language), Money.FormatSyp(Math.Max(0, received - due), language)));
            }
        }

        rows.Add(new(ReceiptRowKind.Separator));
        rows.Add(new(ReceiptRowKind.Footer, CafeteriaText.ReceiptThanks.For(language)));
        return new ReceiptLayout(language, rows);
    }

    /// <summary>
    /// The sale's total in pounds as the receipt prints it: the pounds taken for a sale paid in pounds, else the total at
    /// the sale's own rate rounded to <paramref name="roundingStep"/>; null for a dollar sale without a rate.
    /// </summary>
    public static decimal? TotalSyp(ReceiptDto receipt, int roundingStep = CurrencyRules.DefaultSypRoundingStep)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        return ReceiptMoney.PaidSyp(receipt.Total, receipt.PriceCurrency, receipt.Currency, receipt.PaidAmount, receipt.ExchangeRate, roundingStep);
    }

    /// <summary>The shift (Z) report printed when a shift is closed (or again later), in the shift's cash currency.</summary>
    public static ReceiptLayout ForShift(ShiftSummaryDto summary, AppLanguage language, DateTime printedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var shift = summary.Shift;
        var cash = shift.CashCurrency;
        var rows = new List<ReceiptRow>
        {
            new(ReceiptRowKind.Brand, BrandName),
            new(ReceiptRowKind.Title, CafeteriaText.ZReportTitle.For(language)),
            new(ReceiptRowKind.Separator),
            new(ReceiptRowKind.Info, CafeteriaText.ShiftNumber.For(language), Number(shift.Id)),
            new(ReceiptRowKind.Info, CafeteriaText.ReceiptStation.For(language), shift.Station),
            new(ReceiptRowKind.Info, CafeteriaText.ReceiptCashier.For(language), shift.CashierName),
            new(ReceiptRowKind.Info, CafeteriaText.ShiftOpened.For(language), DateText.DateAndTime(shift.OpenedAt, language)),
            new(ReceiptRowKind.Info, CafeteriaText.ShiftClosed.For(language),
                shift.ClosedAt is { } closed ? DateText.DateAndTime(closed, language) : CafeteriaText.ShiftStillOpen.For(language)),
        };

        // H2: closed on a till without the server: when it reached the server (or that it still waits).
        if (shift.ClosedOffline && shift.ClosedAt is not null)
        {
            rows.Add(new(ReceiptRowKind.Info, CafeteriaStationText.ReportClosedOffline.For(language), shift.CloseSyncedAt is { } synced
                ? CafeteriaStationText.ReportSyncedAt.Format(language, DateText.DateAndTime(synced, language))
                : CafeteriaStationText.ReportWaitingSync.For(language)));
        }

        rows.AddRange(
        [
            new(ReceiptRowKind.Separator),
            new(ReceiptRowKind.Amount, CafeteriaText.SalesCount.For(language), Number(summary.SaleCount)),
            new(ReceiptRowKind.Total, CafeteriaText.SalesTotal.For(language), Money.Format(cash, summary.SalesTotal, language)),
        ]);
        if (summary.OnAccountTotal != 0)
        {
            rows.Add(new(ReceiptRowKind.Amount, CafeteriaStationText.OnAccount.For(language), Money.Format(cash, summary.OnAccountTotal, language)));
        }

        if (ShiftDesk.Refunded(summary) is { } givenBack)
        {
            Pair(RefundText.Refunds, givenBack);
        }

        if (summary.Cash is { } box)
        {
            // A1: the box, each currency on its own line.
            rows.Add(new(ReceiptRowKind.Separator));
            Pair(ShiftText.Opening, box.Opening);
            if (box.OpeningDifference is { IsZero: false } atOpening)
            {
                Pair(ShiftText.OpeningDifference, atOpening, signed: true);
            }

            Pair(ShiftText.In, box.In);
            Pair(ShiftText.Out, box.Out);
            Pair(ShiftText.ShouldBe, box.Expected);
            if (box.Counted is { } countedNow)
            {
                Pair(ShiftText.Counted, countedNow);
                Pair(ShiftText.Difference, box.Difference ?? countedNow.Minus(box.Expected), signed: true);
            }
            else
            {
                rows.Add(new(ReceiptRowKind.Amount, ShiftText.Counted.For(language), ShiftText.NotCounted.For(language)));
            }
        }
        else
        {
            rows.Add(new(ReceiptRowKind.Amount, CafeteriaText.OpeningCash.For(language), Money.Format(cash, shift.OpeningCash, language)));
            rows.Add(new(ReceiptRowKind.Amount, CafeteriaText.ExpectedCash.For(language), Money.Format(cash, summary.ExpectedCash, language)));
            rows.Add(new(ReceiptRowKind.Amount, CafeteriaText.CountedCash.For(language),
                shift.ClosingCash is { } counted ? Money.Format(cash, counted, language) : CafeteriaText.NotCounted.For(language)));
            if (summary.CashDifference is { } difference)
            {
                rows.Add(new(ReceiptRowKind.Amount, CafeteriaText.CashDifference.For(language), SignedMoney(difference, cash, language)));
            }
        }

        if (shift.HandedTo is { } receiver)
        {
            rows.Add(new(ReceiptRowKind.Info, CafeteriaStationText.ReportHandedTo.For(language), receiver));
        }

        if (summary.Paid is { } paid && cash == Currency.Usd)
        {
            rows.Add(new(ReceiptRowKind.Separator));
            rows.Add(new(ReceiptRowKind.Amount, CafeteriaText.PaidInUsd.For(language), Money.Format(paid.Usd, language)));
            rows.Add(new(ReceiptRowKind.Amount, CafeteriaText.PaidInSyp.For(language), Money.FormatSyp(paid.Syp, language)));
            rows.Add(new(ReceiptRowKind.Amount, CafeteriaText.PaidInSypValue.For(language), Money.Format(paid.SypValue, language)));
        }
        else if (summary.Paid is { UsdCount: > 0 } before)
        {
            // Prices in pounds, with dollar sales from before the switch in this shift: the dollars taken and their pounds.
            rows.Add(new(ReceiptRowKind.Separator));
            rows.Add(new(ReceiptRowKind.Amount, CafeteriaText.PaidInUsd.For(language), Money.Format(before.Usd, language)));
            rows.Add(new(ReceiptRowKind.Amount, CafeteriaText.PaidInUsdValue.For(language), Money.FormatSyp(before.UsdValue, language)));
            rows.Add(new(ReceiptRowKind.Amount, CafeteriaText.PaidInSyp.For(language), Money.FormatSyp(before.Syp, language)));
        }

        rows.Add(new(ReceiptRowKind.Separator));
        rows.Add(new(ReceiptRowKind.Title, CafeteriaText.ItemsSold.For(language)));
        if (summary.Products.Count == 0)
        {
            rows.Add(new(ReceiptRowKind.Footer, CafeteriaText.NoSalesYet.For(language)));
        }

        foreach (var product in summary.Products)
        {
            rows.Add(new(ReceiptRowKind.Item, ProductName(product.NameEn, product.NameAr, language)));
            rows.Add(new(ReceiptRowKind.ItemDetail, CafeteriaText.PiecesSold.Format(language, CafeteriaStationText.Quantity(product.Quantity, product.Unit, language)), Money.Format(cash, product.Total, language)));
        }

        if (!string.IsNullOrWhiteSpace(shift.Note))
        {
            rows.Add(new(ReceiptRowKind.Separator));
            rows.Add(new(ReceiptRowKind.Info, CafeteriaText.ShiftNote.For(language), shift.Note.Trim()));
        }

        rows.Add(new(ReceiptRowKind.Separator));
        rows.Add(new(ReceiptRowKind.Footer, CafeteriaText.PrintedAt.Format(language, DateText.DateAndTime(printedAtUtc, language))));
        return new ReceiptLayout(language, rows);

        // The pounds, then the dollars under them when there are any; the pounds' line stays when both are zero.
        void Pair(LocalText label, CurrencyAmounts amounts, bool signed = false)
        {
            foreach (var currency in new[] { Currency.Syp, Currency.Usd })
            {
                var amount = amounts.In(currency);
                if (amount != 0 || (currency == Currency.Syp && amounts.IsZero))
                {
                    rows.Add(new(ReceiptRowKind.Amount, label.For(language), signed ? SignedMoney(amount, currency, language) : Money.Format(currency, amount, language)));
                }
            }
        }
    }

    /// <summary>A2: the money given back at the till: the items, the amount, why, and the employee who gave it.</summary>
    public static ReceiptLayout ForRefund(RefundDto refund, ReceiptDto sale, string station, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(refund);
        ArgumentNullException.ThrowIfNull(sale);
        var rows = new List<ReceiptRow>
        {
            new(ReceiptRowKind.Brand, BrandName),
            new(ReceiptRowKind.Title, RefundText.ReceiptTitle.For(language)),
            new(ReceiptRowKind.Separator),
            new(ReceiptRowKind.Info, RefundText.Number.For(language), Number(refund.Number)),
            new(ReceiptRowKind.Info, RefundText.OfReceipt.For(language), SyncText.ReceiptNumber(sale.Number, sale.LocalNumber, language)),
            new(ReceiptRowKind.Info, CafeteriaText.ReceiptDate.For(language), DateText.DateAndTime(refund.At, language)),
            new(ReceiptRowKind.Info, CafeteriaText.ReceiptStation.For(language), station),
            new(ReceiptRowKind.Info, RefundText.By.For(language), refund.CreatedBy),
            new(ReceiptRowKind.Separator),
        };
        foreach (var line in refund.Lines ?? [])
        {
            rows.Add(new(ReceiptRowKind.Item, ProductName(line.NameEn, line.NameAr, language)));
            rows.Add(new(
                ReceiptRowKind.ItemDetail,
                Number(line.Quantity) + (line.Waste ? " · " + RefundText.Damaged.For(language) : ""),
                Money.Format(refund.Currency, line.Amount, language)));
        }

        rows.Add(new(ReceiptRowKind.Separator));
        rows.Add(new(
            ReceiptRowKind.Total,
            (refund.OnAccount ? RefundText.OffTheDebt : RefundText.GivenBack).For(language),
            Money.Format(refund.Currency, refund.Amount, language)));
        if (sale.DebtorName is { } debtor)
        {
            rows.Add(new(ReceiptRowKind.Info, CafeteriaStationText.OnAccountOf.For(language), debtor));
        }

        rows.Add(new(ReceiptRowKind.Info, RefundText.Reason.For(language), refund.Reason));
        rows.Add(new(ReceiptRowKind.Separator));
        rows.Add(new(ReceiptRowKind.Footer, RefundText.Signature.For(language)));
        return new ReceiptLayout(language, rows);
    }

    /// <summary>A short page in both languages to check a printer (Arabic shaping, width, cut).</summary>
    public static ReceiptLayout TestPage(string printerName, string station, AppLanguage language, DateTime nowUtc)
    {
        var rows = new List<ReceiptRow>
        {
            new(ReceiptRowKind.Brand, BrandName),
            new(ReceiptRowKind.Title, CafeteriaText.TestPageTitle.For(language)),
            new(ReceiptRowKind.Separator),
            new(ReceiptRowKind.Info, CafeteriaText.Printer.For(language), printerName),
            new(ReceiptRowKind.Info, CafeteriaText.ReceiptStation.For(language), station),
            new(ReceiptRowKind.Info, CafeteriaText.ReceiptDate.For(language), DateText.DateAndTime(nowUtc, language)),
            new(ReceiptRowKind.Separator),
            new(ReceiptRowKind.Item, CafeteriaText.TestPageSample.En),
            new(ReceiptRowKind.Item, CafeteriaText.TestPageSample.Ar),
            new(ReceiptRowKind.ItemDetail, QuantityTimesPrice(2, 2_875m, Currency.Syp), Money.FormatSyp(5_750m, language)),
            new(ReceiptRowKind.Separator),
            new(ReceiptRowKind.Footer, CafeteriaText.TestPageFooter.For(language)),
        };
        return new ReceiptLayout(language, rows);
    }

    /// <summary>The item name in the receipt language (the other one when it is empty).</summary>
    public static string ProductName(string nameEn, string nameAr, AppLanguage language)
    {
        var name = language == AppLanguage.Arabic ? nameAr : nameEn;
        var other = language == AppLanguage.Arabic ? nameEn : nameAr;
        return string.IsNullOrWhiteSpace(name) ? other : name;
    }

    /// <summary>"2 × 1.50" (dollars). Left-to-right marks keep it in that order inside Arabic text.</summary>
    public static string QuantityTimesPrice(int quantity, decimal unitPrice) => QuantityTimesPrice(quantity, unitPrice, Currency.Usd);

    /// <summary>"2 × 1.50" in dollars, "2 × 17,250" in pounds.</summary>
    public static string QuantityTimesPrice(int quantity, decimal unitPrice, Currency currency) =>
        $"‎{Number(quantity)} × {Money.FormatAmount(currency, unitPrice)}‎";

    /// <summary>What the customer had to pay in the sale's currency: the pounds for a sale paid in pounds, else the dollar total.</summary>
    public static decimal AmountDue(ReceiptDto receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        return receipt.Currency == Currency.Syp ? receipt.PaidAmount : receipt.Total;
    }

    /// <summary>"$1 = 11,500 SYP" (left-to-right runs kept in Arabic).</summary>
    public static string RateText(decimal sypPerUsd, AppLanguage language) =>
        BidiText.FixNumbers(CafeteriaText.RateValue.Format(language, Money.FormatSyp(sypPerUsd, language)), language);

    /// <summary>The rows as plain text, one per line ("label: value"), for tests and a future ESC/POS printer.</summary>
    public string ToPlainText() => ReceiptSlip.PlainText(Rows);

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string SignedMoney(decimal amount, Currency currency, AppLanguage language) =>
        amount > 0 ? (language == AppLanguage.Arabic ? "‎+‎" : "+") + Money.Format(currency, amount, language) : Money.Format(currency, amount, language);
}
