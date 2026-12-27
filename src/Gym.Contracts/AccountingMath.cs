namespace Gym.Contracts;

// Accounting (A1): the sums shared by the server, the stations (offline) and the sample.

/// <summary>The cash of a shift from its opening and its box's movements.</summary>
public static class ShiftCashRules
{
    /// <summary>
    /// True for a movement that changes what the drawer should hold during a shift. An opening balance and a count
    /// difference only bring the box's balance in line with a count.
    /// </summary>
    public static bool IsShiftCash(CashMovementType type) => type is not (CashMovementType.OpeningBalance or CashMovementType.CountDifference);

    /// <summary>Expected per currency = opening + in − out, and the lines by kind and currency.</summary>
    public static (ShiftCashDto Cash, IReadOnlyList<ShiftCashLineDto> Lines) Of(
        CurrencyAmounts opening, IEnumerable<(CashMovementType Type, Currency Currency, decimal Amount)> movements, CurrencyAmounts? counted)
    {
        ArgumentNullException.ThrowIfNull(opening);
        ArgumentNullException.ThrowIfNull(movements);
        var cash = movements.Where(m => IsShiftCash(m.Type)).ToList();
        var into = CurrencyAmounts.Sum(cash.Where(m => m.Amount > 0).Select(m => (m.Currency, m.Amount)));
        var outOf = CurrencyAmounts.Sum(cash.Where(m => m.Amount < 0).Select(m => (m.Currency, -m.Amount)));
        var expected = opening.Plus(into).Minus(outOf);
        var lines = cash
            .GroupBy(m => (m.Type, m.Currency))
            .OrderBy(g => g.Key.Type).ThenBy(g => g.Key.Currency)
            .Select(g => new ShiftCashLineDto(g.Key.Type, g.Key.Currency, g.Sum(m => m.Amount), g.Count()))
            .ToList();
        return (new ShiftCashDto(opening, into, outOf, expected, counted, counted?.Minus(expected)), lines);
    }

    /// <summary>
    /// The count per currency behind one typed amount (an app from before A1 counts everything in
    /// <paramref name="cashCurrency"/>, the other currency at its value): the other currency is taken as expected and the
    /// whole difference shows in the shift's currency.
    /// </summary>
    public static CurrencyAmounts CountedFrom(decimal closingCash, decimal expectedValue, Currency cashCurrency, CurrencyAmounts expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        return expected.Plus(CurrencyAmounts.Of(cashCurrency, CurrencyRules.Round(closingCash - expectedValue, cashCurrency)));
    }
}

/// <summary>An account statement (a supplier's, a debtor's) from its dated entries.</summary>
public static class AccountStatementRules
{
    /// <summary>
    /// The entries of the days with the running balance in each one's currency, and the opening and closing balances.
    /// The balances in <paramref name="entries"/> are not read.
    /// </summary>
    public static (CurrencyAmounts Opening, CurrencyAmounts Closing, IReadOnlyList<AccountEntryDto> Entries) Build(
        IEnumerable<AccountEntryDto> entries, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var ordered = entries.Where(e => e.Date <= to).OrderBy(e => e.Date).ThenBy(e => e.At).ToList();
        var opening = CurrencyAmounts.Sum(ordered.Where(e => e.Date < from).Select(e => (e.Currency, e.Amount)));
        var balance = opening;
        var shown = new List<AccountEntryDto>();
        foreach (var entry in ordered.Where(e => e.Date >= from))
        {
            balance = balance.Plus(CurrencyAmounts.Of(entry.Currency, entry.Amount));
            shown.Add(entry with { Balance = balance.In(entry.Currency) });
        }

        return (opening, balance, shown);
    }
}
