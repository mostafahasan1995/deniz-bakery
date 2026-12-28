namespace Gym.IntegrationTests.Api;

/// <summary>
/// A small double-entry ledger written from the accounting principles for the audit, on purpose without any calculation code
/// of the product (its own rounding, conversion, box and result rules), so that both can be compared:
/// <list type="bullet">
/// <item>every event is posted with equal debits (+) and credits (−) in each currency;</item>
/// <item>the result (income and costs) is kept per day and section in the currency of the prices, at the value the money had
/// on the day it was earned or spent;</item>
/// <item>a box holds what was counted last plus what moved after that; without a count, its opening balance plus everything.
/// What a count finds more or less is cash over or short, not profit.</item>
/// </list>
/// </summary>
internal sealed class ReferenceLedger(Currency home)
{
    private readonly List<(DateOnly Day, decimal SypPerUsd)> rates = [];
    private readonly Dictionary<(string Account, Currency Currency), decimal> balances = [];
    private readonly List<Entry> results = [];
    private readonly List<BoxMove> moves = [];
    private readonly List<BoxCount> counts = [];
    private readonly Dictionary<int, CurrencyAmounts> openings = [];
    private readonly Dictionary<(int Product, int Warehouse), decimal> goods = [];
    private long order;

    public sealed record Line(string Account, Currency Currency, decimal Amount);

    public sealed record Entry(DateOnly Day, string Kind, int? Section, decimal Value);

    public sealed class BoxCount(int box, DateTime at, long order, CurrencyAmounts counted)
    {
        public int Box => box;

        public DateTime At => at;

        public long Order => order;

        public CurrencyAmounts Counted => counted;

        public bool Void { get; set; }
    }

    private sealed record BoxMove(int Box, DateTime At, long Order, Currency Currency, decimal Amount);

    public Currency Home => home;

    public const string Memberships = "memberships";
    public const string Sales = "sales";
    public const string Purchases = "purchases";
    public const string Salaries = "salaries";
    public const string Expenses = "expenses";

    // Money

    public static decimal Round(decimal amount, Currency currency) => Math.Round(amount, currency == Currency.Usd ? 2 : 0, MidpointRounding.AwayFromZero);

    public void SetRate(DateOnly day, decimal sypPerUsd) => rates.Add((day, sypPerUsd));

    public decimal Rate => rates[^1].SypPerUsd;

    /// <summary>The last rate entered until the day; before the first one, the first one.</summary>
    public decimal RateOn(DateOnly day) => rates.Any(r => r.Day <= day) ? rates.Last(r => r.Day <= day).SypPerUsd : rates[0].SypPerUsd;

    public static decimal Convert(decimal amount, Currency from, Currency to, decimal sypPerUsd) =>
        from == to ? amount : Round(to == Currency.Syp ? amount * sypPerUsd : amount / sypPerUsd, to);

    /// <summary>What an amount was worth in the currency of the prices.</summary>
    public decimal Worth(decimal amount, Currency currency, decimal sypPerUsd) => Convert(amount, currency, home, sypPerUsd);

    /// <summary>The part of a whole's value that belongs to <paramref name="part"/>, so that the parts always make the whole.</summary>
    public decimal Share(decimal value, decimal whole, decimal before, decimal part) =>
        Round(value * (before + part) / whole, home) - Round(value * before / whole, home);

    // The journal

    public void Post(params Line[] lines)
    {
        foreach (var currency in lines.GroupBy(l => l.Currency))
        {
            if (currency.Sum(l => l.Amount) != 0)
            {
                throw new InvalidOperationException("The reference posted an entry that does not balance: " + string.Join(", ", lines.Select(l => $"{l.Account} {l.Amount} {l.Currency}")));
            }
        }

        foreach (var line in lines)
        {
            balances[(line.Account, line.Currency)] = balances.GetValueOrDefault((line.Account, line.Currency)) + line.Amount;
        }
    }

    public decimal Balance(string account, Currency currency) => balances.GetValueOrDefault((account, currency));

    public CurrencyAmounts Balance(string account) => new(Balance(account, Currency.Usd), Balance(account, Currency.Syp));

    /// <summary>Assets − liabilities − equity in a currency: 0 at any time.</summary>
    public decimal Everything(Currency currency) => balances.Where(b => b.Key.Currency == currency).Sum(b => b.Value);

    /// <summary>Income (+) or a cost (−) of a day.</summary>
    public Entry Result(DateOnly day, string kind, int? section, decimal value)
    {
        var entry = new Entry(day, kind, section, value);
        results.Add(entry);
        return entry;
    }

    public void Remove(Entry entry) => results.RemoveAt(results.FindIndex(e => ReferenceEquals(e, entry)));

    public decimal Total(DateOnly from, DateOnly to, string kind) => results.Where(r => r.Day >= from && r.Day <= to && r.Kind == kind).Sum(r => r.Value);

    public decimal TotalOf(DateOnly from, DateOnly to, string kind, int? section) =>
        results.Where(r => r.Day >= from && r.Day <= to && r.Kind == kind && r.Section == section).Sum(r => r.Value);

    public decimal Profit(DateOnly from, DateOnly to) => results.Where(r => r.Day >= from && r.Day <= to).Sum(r => r.Value);

    // The boxes

    public static string Box(int id) => "box:" + id;

    /// <summary>Money in (+) or out (−) of a box at a time, against another account.</summary>
    public void Cash(int box, DateTime at, Currency currency, decimal amount, string against)
    {
        moves.Add(new BoxMove(box, at, ++order, currency, amount));
        Post(new Line(Box(box), currency, amount), new Line(against, currency, -amount));
        OverOrShort(box);
    }

    public void SetOpening(int box, CurrencyAmounts amount)
    {
        var before = openings.GetValueOrDefault(box, CurrencyAmounts.Zero);
        openings[box] = amount;
        foreach (var currency in Enum.GetValues<Currency>())
        {
            var change = amount.In(currency) - before.In(currency);
            Post(new Line(Box(box), currency, change), new Line("owner", currency, -change));
        }

        OverOrShort(box);
    }

    /// <summary>Somebody counted the box: that is what it held then.</summary>
    public BoxCount Count(int box, DateTime at, CurrencyAmounts counted)
    {
        var count = new BoxCount(box, at, ++order, counted);
        counts.Add(count);
        OverOrShort(box);
        return count;
    }

    public void Cancel(BoxCount count)
    {
        count.Void = true;
        OverOrShort(count.Box);
    }

    public CurrencyAmounts Held(int box)
    {
        var last = counts.Where(c => c.Box == box && !c.Void).OrderBy(c => c.At).ThenBy(c => c.Order).LastOrDefault();
        var after = moves.Where(m => m.Box == box && (last is null || m.At > last.At || (m.At == last.At && m.Order > last.Order))).ToList();
        decimal Of(Currency currency) =>
            (last?.Counted ?? openings.GetValueOrDefault(box, CurrencyAmounts.Zero)).In(currency) + after.Where(m => m.Currency == currency).Sum(m => m.Amount);
        return new CurrencyAmounts(Of(Currency.Usd), Of(Currency.Syp));
    }

    /// <summary>What the counts found more or less than the books: the box account always says what the box holds.</summary>
    private void OverOrShort(int box)
    {
        var held = Held(box);
        foreach (var currency in Enum.GetValues<Currency>())
        {
            var difference = held.In(currency) - Balance(Box(box), currency);
            if (difference != 0)
            {
                Post(new Line(Box(box), currency, difference), new Line("cash over or short", currency, -difference));
            }
        }
    }

    // The goods

    public void Move(int product, int warehouse, decimal quantity) => goods[(product, warehouse)] = Quantity(product, warehouse) + quantity;

    public decimal Quantity(int product, int warehouse) => goods.GetValueOrDefault((product, warehouse));
}
