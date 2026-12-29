using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>How the accounting screens (A1) write amounts in two currencies, balances, names and warnings. Pounds first.</summary>
public static class AccountingFormat
{
    /// <summary>The currencies in the order they are shown.</summary>
    public static IReadOnlyList<Currency> Currencies { get; } = [Currency.Syp, Currency.Usd];

    /// <summary>"1,000,000 SYP · $20.00": only what is not 0; nothing at all is "0 SYP".</summary>
    public static string Pair(CurrencyAmounts amounts, AppLanguage language) => Money.Format(amounts, language);

    /// <summary>Below zero in either currency.</summary>
    public static bool IsBelowZero(CurrencyAmounts amounts)
    {
        ArgumentNullException.ThrowIfNull(amounts);
        return amounts.Usd < 0 || amounts.Syp < 0;
    }

    /// <summary>
    /// An account in words: "We owe 1,000,000 SYP · We have $5.00 with them", or the settled text. A positive balance is
    /// owed (<paramref name="owed"/>), a negative one is credit (<paramref name="credit"/>), per currency.
    /// </summary>
    public static string Account(CurrencyAmounts balance, LocalText owed, LocalText credit, LocalText settled, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(balance);
        var positive = new CurrencyAmounts(Math.Max(0, balance.Usd), Math.Max(0, balance.Syp));
        var negative = new CurrencyAmounts(Math.Max(0, -balance.Usd), Math.Max(0, -balance.Syp));
        var parts = new List<string>();
        if (!positive.IsZero)
        {
            parts.Add(owed.Format(language, Pair(positive, language)));
        }

        if (!negative.IsZero)
        {
            parts.Add(credit.Format(language, Pair(negative, language)));
        }

        return parts.Count == 0 ? settled.For(language) : string.Join(" · ", parts);
    }

    public static string Supplier(CurrencyAmounts balance, AppLanguage language) =>
        Account(balance, SuppliersText.WeOwe, SuppliersText.Credit, SuppliersText.Settled, language);

    public static string Debtor(CurrencyAmounts balance, AppLanguage language) =>
        Account(balance, DebtsText.Owes, DebtsText.Credit, DebtsText.Settled, language);

    /// <summary>The sum of balances above zero (what is really owed; credits are not taken off).</summary>
    public static CurrencyAmounts OwedTotal(IEnumerable<CurrencyAmounts> balances)
    {
        ArgumentNullException.ThrowIfNull(balances);
        return balances.Aggregate(CurrencyAmounts.Zero, (sum, b) => sum.Plus(new CurrencyAmounts(Math.Max(0, b.Usd), Math.Max(0, b.Syp))));
    }

    /// <summary>
    /// The debt a payment without a bill takes off: the one in the paid currency; when nothing is owed in it but something is
    /// in the other currency, that one (converted at the day's rate). Null: the paid currency.
    /// </summary>
    public static Currency? SettleCurrency(CurrencyAmounts? owed, Currency paid)
    {
        var other = paid == Currency.Syp ? Currency.Usd : Currency.Syp;
        return owed is not null && owed.In(paid) <= 0 && owed.In(other) > 0 ? other : null;
    }

    /// <summary>An amount in the other currency at a rate (pounds for 1 dollar), or null without a rate.</summary>
    public static decimal? Convert(decimal amount, Currency from, Currency to, decimal? sypPerUsd) =>
        from == to ? amount
        : sypPerUsd is not { } rate || rate <= 0 ? null
        : to == Currency.Syp ? CurrencyRules.ToSyp(amount, rate) : CurrencyRules.ToUsd(amount, rate);

    /// <summary>What the person is told after saving; a warning never blocks.</summary>
    public static string Warning(AccountingWarningDto warning, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(warning);
        var name = HrFormat.Name(warning.NameEn, warning.NameAr, language);
        return warning.Kind switch
        {
            AccountingWarningKind.BoxBelowZero => AccountingUiText.WarnBoxBelowZero.Format(language, name, Money.Format(warning.Currency ?? Currency.Syp, warning.Value, language)),
            AccountingWarningKind.StockBelowZero => AccountingUiText.WarnStockBelowZero.Format(language, name, Quantity(warning.Value)),
            AccountingWarningKind.CostUnknown => AccountingUiText.WarnCostUnknown.Format(language, name),
            AccountingWarningKind.ReturnAboveBought => AccountingUiText.WarnReturnAboveBought.Format(language, name, Quantity(warning.Value)),
            AccountingWarningKind.CarriedDebtSettled =>
                AccountingUiText.WarnCarriedDebtSettled.Format(language, name, Money.Format(warning.Currency ?? Currency.Syp, warning.Value, language)),
            _ => AccountingUiText.WarnOverpaid.Format(language, name, Money.Format(warning.Currency ?? Currency.Syp, warning.Value, language)),
        };
    }

    /// <summary>A quantity that may be negative, kept left-to-right in Arabic text.</summary>
    public static string Quantity(decimal quantity) => quantity < 0 ? BidiText.Ltr(NumberText.Format(quantity)) : NumberText.Format(quantity);

    /// <summary>A number as the person would type it ("15000", "0.0125").</summary>
    public static string Plain(decimal value) => QuantityRules.Trim(value).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>"2.5 kg".</summary>
    public static string QuantityWithUnit(decimal quantity, ProductUnit unit, AppLanguage language) =>
        Quantity(quantity) + " " + AccountingText.Unit(unit).For(language);

    /// <summary>"Cancelled on 20 Dec 2026 by Rana: typed twice".</summary>
    public static string Cancelled(CancelledDto cancelled, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(cancelled);
        return AccountingUiText.CancelledNote.Format(language, DateText.ShortDate(HrFormat.LocalDay(cancelled.At), language), cancelled.By, cancelled.Reason);
    }
}
