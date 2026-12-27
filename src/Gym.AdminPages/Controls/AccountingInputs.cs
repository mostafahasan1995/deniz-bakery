using System.Windows;
using System.Windows.Controls;
using Gym.Admin.Logic;
using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Controls;

namespace Gym.Admin.Controls;

/// <summary>An amount and the currency really taken or paid: pounds or dollars, whatever the gym enters its prices in (A1).</summary>
internal sealed class MoneyInput
{
    private readonly RadioButton usd;

    private MoneyInput(FormField field, TextBox box, FormField currencyField, RadioButton usd)
    {
        Field = field;
        Box = box;
        CurrencyField = currencyField;
        this.usd = usd;
    }

    /// <summary>The amount or the currency changed.</summary>
    public event EventHandler? Changed;

    public FormField Field { get; }

    public TextBox Box { get; }

    public FormField CurrencyField { get; }

    public Currency Currency => usd.IsChecked == true ? Currency.Usd : Currency.Syp;

    /// <summary>The amount and the currency side by side.</summary>
    public Grid Row => Forms.Columns(Field, CurrencyField);

    public static MoneyInput Create(LocalText? label = null, Currency currency = Currency.Syp, decimal? amount = null)
    {
        var (field, box) = Forms.Text(label ?? AccountingUiText.Amount, Plain(currency, amount), leftToRight: true, maxLength: 18);
        var (segment, first, second) = FinanceUi.Segment(
            "Money" + Guid.NewGuid().ToString("N"), AccountingUiText.Pounds, AccountingUiText.Dollars, firstChecked: currency == Currency.Syp);
        first.MinWidth = 84;
        second.MinWidth = 84;
        var input = new MoneyInput(field, box, FinanceUi.Labelled(AccountingUiText.Currency, segment), second);
        box.TextChanged += (_, _) => input.Changed?.Invoke(input, EventArgs.Empty);
        first.Checked += (_, _) => input.Changed?.Invoke(input, EventArgs.Empty);
        second.Checked += (_, _) => input.Changed?.Invoke(input, EventArgs.Empty);
        return input;
    }

    /// <summary>The typed amount above 0, or null (no error is shown: for hints).</summary>
    public decimal? Peek() => FinanceForms.PositiveAmount(Box.Text, Currency).Value;

    /// <summary>An amount as the person would type it.</summary>
    public static string? Plain(Currency currency, decimal? amount) =>
        amount is { } value ? Money.FormatAmount(currency, value).Replace(",", "", StringComparison.Ordinal) : null;
}

/// <summary>An amount in pounds and one in dollars, side by side: an opening balance, what was owed before (A1).</summary>
internal sealed class PairInput
{
    private PairInput(FormField sypField, TextBox syp, FormField usdField, TextBox usd)
    {
        SypField = sypField;
        Syp = syp;
        UsdField = usdField;
        Usd = usd;
    }

    public FormField SypField { get; }

    public TextBox Syp { get; }

    public FormField UsdField { get; }

    public TextBox Usd { get; }

    public Grid Row => Forms.Columns(SypField, UsdField);

    public static PairInput Create(CurrencyAmounts? value = null, LocalText? hint = null)
    {
        static decimal? NotZero(decimal? amount) => amount is null or 0m ? null : amount;
        var (sypField, syp) = Forms.Text(
            AccountingUiText.AmountInSyp, MoneyInput.Plain(Currency.Syp, NotZero(value?.Syp)), leftToRight: true, hint: hint, placeholder: "0", maxLength: 18);
        var (usdField, usd) = Forms.Text(
            AccountingUiText.AmountInUsd, MoneyInput.Plain(Currency.Usd, NotZero(value?.Usd)), leftToRight: true, placeholder: "0", maxLength: 18);
        return new PairInput(sypField, syp, usdField, usd);
    }

    /// <summary>Both amounts (empty is 0), or null with the errors shown.</summary>
    public CurrencyAmounts? Read(AppLanguage language)
    {
        var (value, sypError, usdError) = AccountingForms.Pair(Syp.Text, Usd.Text);
        SypField.Error = sypError?.For(language);
        UsdField.Error = usdError?.For(language);
        return value;
    }
}
