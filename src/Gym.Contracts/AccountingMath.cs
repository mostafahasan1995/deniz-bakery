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

    /// <summary>
    /// Expected per currency = opening + in − out, and the lines by kind and currency. <paramref name="withCounts"/>: the
    /// movements are already the ones to add up, the counts of other shifts on the box included.
    /// </summary>
    public static (ShiftCashDto Cash, IReadOnlyList<ShiftCashLineDto> Lines) Of(
        CurrencyAmounts opening, IEnumerable<(CashMovementType Type, Currency Currency, decimal Amount)> movements, CurrencyAmounts? counted,
        bool withCounts = false)
    {
        ArgumentNullException.ThrowIfNull(opening);
        ArgumentNullException.ThrowIfNull(movements);
        var cash = movements.Where(m => withCounts || IsShiftCash(m.Type)).ToList();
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

/// <summary>A bill's discount over its items and its returns.</summary>
public static class PurchaseMath
{
    /// <summary>The part of a bill's discount that goods worth <paramref name="part"/> of its <paramref name="subtotal"/> had (all of it for the whole bill).</summary>
    public static decimal DiscountOf(decimal part, decimal subtotal, decimal discount, Currency currency) =>
        discount <= 0 || subtotal <= 0 || part <= 0 ? 0
        : part >= subtotal ? discount
        : CurrencyRules.Round(discount * part / subtotal, currency);

    /// <summary>
    /// What <paramref name="quantity"/> of an item given back is worth before the discount, counted over all the returns of the
    /// bill, so an item given back in parts is worth exactly what was billed for it. Without the item on the bill at that cost
    /// (<paramref name="bought"/> 0), or for more than was bought: quantity × cost.
    /// </summary>
    /// <param name="bought">The quantity on the bill at this unit cost.</param>
    /// <param name="billed">What the bill has for it.</param>
    /// <param name="before">The quantity given back before.</param>
    /// <param name="returned">What was given back for it before.</param>
    public static decimal ReturnLine(decimal bought, decimal billed, decimal before, decimal returned, decimal quantity, decimal unitCost, Currency currency)
    {
        if (bought <= 0)
        {
            return CurrencyRules.Round(quantity * unitCost, currency);
        }

        var all = before + quantity;
        var worth = all >= bought
            ? billed + CurrencyRules.Round((all - bought) * unitCost, currency)
            : CurrencyRules.Round(billed * all / bought, currency);
        return Math.Max(0, worth - returned);
    }

    /// <summary>
    /// The part of a whole's value that belongs to <paramref name="part"/> of its <paramref name="total"/>, after
    /// <paramref name="before"/>: rounded on the running sum, so the parts add up to the value.
    /// </summary>
    public static decimal ShareOf(decimal value, decimal total, decimal before, decimal part, Currency currency) =>
        total == 0 ? 0 : CurrencyRules.Round(value * (before + part) / total, currency) - CurrencyRules.Round(value * before / total, currency);

    /// <summary>What each line of a sale is worth when the whole is worth <paramref name="value"/>: the lines add up to it.</summary>
    public static IReadOnlyList<decimal> LineValues(IReadOnlyList<decimal> lineTotals, decimal value, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(lineTotals);
        var (total, seen) = (lineTotals.Sum(), 0m);
        var result = new List<decimal>(lineTotals.Count);
        foreach (var line in lineTotals)
        {
            result.Add(ShareOf(value, total, seen, line, currency));
            seen += line;
        }

        return result;
    }

    /// <summary>What each line cost after its share of the discount; the lines add up to the bill's total.</summary>
    public static IReadOnlyList<decimal> NetLines(IReadOnlyList<decimal> lineTotals, decimal discount, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(lineTotals);
        var subtotal = lineTotals.Sum();
        var (seen, taken) = (0m, 0m);
        var result = new List<decimal>(lineTotals.Count);
        foreach (var line in lineTotals)
        {
            seen += line;
            var share = DiscountOf(seen, subtotal, discount, currency) - taken;
            taken += share;
            result.Add(line - share);
        }

        return result;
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
