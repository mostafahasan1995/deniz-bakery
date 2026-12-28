namespace Gym.Domain;

/// <summary>
/// Puts recorded amounts into one currency (<see cref="Target"/>, the gym's input currency today) for reports, the
/// dashboard and a shift summary, also over a period that spans a change of the input currency. Every payment, sale and
/// shift keeps the currency of its amounts (<c>price_currency</c> / <c>cash_currency</c>), what was paid and in which
/// currency, and the day's rate (dollar prices only). Nothing recorded is changed.
/// <list type="bullet">
/// <item>Same currency as the target: the amount as recorded.</item>
/// <item>A dollar payment taken in pounds, shown in pounds: the pounds really taken.</item>
/// <item>Otherwise: converted at the row's own rate (the day's rate stored with a dollar payment), else at the rate of
/// the currency change that ended the row's period (pounds to dollars, or dollars without a day's rate), else at
/// <c>fallbackRate</c>. Pounds are whole, dollars have cents.</item>
/// <item>While the prices were in pounds nobody had to enter a rate, so the one stored with a bill or an expense of that time
/// can be old: pounds of such a period are all worth the rate of the change to dollars that ended it.</item>
/// <item>A row with a day of its own (a bill, an expense, a transfer of goods) belongs to the period of that day, also when it
/// was entered after a change.</item>
/// </list>
/// </summary>
public sealed class MoneyConverter
{
    private readonly List<(DateTime At, DateOnly Day, decimal SypPerUsd, Currency? To)> changes;
    private readonly decimal? fallbackRate;

    /// <param name="target">The currency to show totals in.</param>
    /// <param name="changes">The changes of the input currency (when, and the rate the prices were converted at).</param>
    /// <param name="fallbackRate">Used when neither the row nor a later change has a rate (the newest rate).</param>
    public MoneyConverter(Currency target, IEnumerable<(DateTime At, decimal SypPerUsd)>? changes = null, decimal? fallbackRate = null)
        : this(target, (changes ?? []).Select(c => (c.At, c.SypPerUsd, (Currency?)null)).ToList(), fallbackRate)
    {
    }

    /// <summary>With the currency each change went to (<c>To</c>), which tells the periods whose prices were in pounds.</summary>
    /// <param name="dayOf">The gym's local day of a time (null: the day it says).</param>
    public MoneyConverter(
        Currency target, IReadOnlyCollection<(DateTime At, decimal SypPerUsd, Currency? To)> changes, decimal? fallbackRate, Func<DateTime, DateOnly>? dayOf = null)
    {
        ArgumentNullException.ThrowIfNull(changes);
        Target = target;
        this.changes = changes.Where(c => c.SypPerUsd > 0).OrderBy(c => c.At).Select(c => (c.At, (dayOf ?? DateOnly.FromDateTime)(c.At), c.SypPerUsd, c.To)).ToList();
        this.fallbackRate = fallbackRate is > 0 ? fallbackRate : null;
    }

    public Currency Target { get; }

    /// <summary>The rate of the first currency change after <paramref name="at"/> (the one that ended that period), or null.</summary>
    public decimal? RateAfter(DateTime at) => ChangeAfter(null, at)?.SypPerUsd;

    private (DateTime At, DateOnly Day, decimal SypPerUsd, Currency? To)? ChangeAfter(DateOnly? day, DateTime at)
    {
        foreach (var change in changes)
        {
            if (day is null || day == change.Day ? change.At > at : change.Day > day)
            {
                return change;
            }
        }

        return null;
    }

    /// <summary>
    /// A payment (subscription or sale) in <see cref="Target"/>: <paramref name="value"/> is its amount in
    /// <paramref name="priceCurrency"/>, <paramref name="paidAmount"/> what was taken in <paramref name="paidCurrency"/>,
    /// <paramref name="rate"/> the rate stored with it, <paramref name="at"/> when it was made.
    /// </summary>
    public decimal Payment(Currency priceCurrency, decimal value, Currency paidCurrency, decimal paidAmount, decimal? rate, DateTime at)
    {
        if (priceCurrency == Target)
        {
            return value;
        }

        return Target == Currency.Syp && paidCurrency == Currency.Syp
            ? paidAmount
            : Amount(priceCurrency, value, rate, at);
    }

    /// <summary>Another amount of a row (a line total, cash) in <see cref="Target"/>, at the row's rate or the change's rate.</summary>
    public decimal Amount(Currency currency, decimal value, decimal? rate, DateTime at) => Amount(currency, value, rate, null, at);

    /// <summary>An amount of a <paramref name="day"/> of its own, entered at <paramref name="at"/> (maybe days later).</summary>
    public decimal Amount(Currency currency, decimal value, decimal? rate, DateOnly? day, DateTime at)
    {
        if (currency == Target)
        {
            return value;
        }

        return RateOf(currency, rate, day, at) is not { } sypPerUsd ? 0m
            : Target == Currency.Syp ? CurrencyRules.ToSyp(value, sypPerUsd)
            : CurrencyRules.ToUsd(value, sypPerUsd);
    }

    /// <summary>The cost of one unit in <see cref="Target"/> with four decimals (a gram costs less than a cent): to show, never to multiply.</summary>
    public decimal UnitAmount(Currency currency, decimal value, decimal? rate, DateOnly? day, DateTime at)
    {
        var converted = currency == Target ? value
            : RateOf(currency, rate, day, at) is not { } sypPerUsd ? 0m
            : Target == Currency.Syp ? value * sypPerUsd
            : value / sypPerUsd;
        return Math.Round(converted, 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>The rate of the change to dollars that ended the time with prices in pounds an amount in pounds is of, or null.</summary>
    public decimal? RateOfPounds(Currency currency, DateOnly? day, DateTime at) =>
        currency == Currency.Syp && ChangeAfter(day, at) is { } change && change.To == Currency.Usd ? change.SypPerUsd : null;

    private decimal? RateOf(Currency currency, decimal? rate, DateOnly? day, DateTime at) =>
        RateOfPounds(currency, day, at) ?? (rate is > 0 ? rate : ChangeAfter(day, at)?.SypPerUsd ?? fallbackRate);
}
