using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>
/// One box on the form that empties the boxes. <see cref="IsCounted"/>: the person counted it (typed an amount, or said that it
/// matches); until then the box is not counted, it is taken to hold its balance.
/// </summary>
public sealed record CollectionInput(
    CashBoxDto Box, bool IsChosen, string? CountedSyp = null, string? CountedUsd = null, bool IsCounted = false, string? TakenSyp = null, string? TakenUsd = null);

/// <summary>What one box gives: null where the typed text is not an amount (then the error says so).</summary>
public sealed record CollectionFigures(
    CurrencyAmounts Balance, bool IsCounted, CurrencyAmounts? Counted, CurrencyAmounts? Taken, LocalText? CountedSypError, LocalText? CountedUsdError, LocalText? TakenSypError, LocalText? TakenUsdError)
{
    public bool IsValid => Counted is not null && Taken is not null;

    /// <summary>Counted − balance: short when negative. Null: nobody counted the box, so nothing is known.</summary>
    public CurrencyAmounts? Difference => IsCounted ? Counted?.Minus(Balance) : null;

    /// <summary>What stays in the box.</summary>
    public CurrencyAmounts? Stays => Counted is { } counted && Taken is { } taken ? counted.Minus(taken) : null;

    /// <summary>More is taken than was counted (a warning, it never blocks).</summary>
    public bool TakesMore => Stays is { } stays && AccountingFormat.IsBelowZero(stays);
}

/// <summary>The totals of the chosen boxes. <see cref="Difference"/>: of the counted ones; null: none was counted.</summary>
public sealed record CollectionTotals(CurrencyAmounts Balance, CurrencyAmounts Counted, CurrencyAmounts Taken, CurrencyAmounts Stays, CurrencyAmounts? Difference);

/// <summary>Emptying the boxes (A2) without WPF: the first values of the form, its figures, totals and request.</summary>
public static class CollectionForm
{
    private static readonly Currency[] Both = [Currency.Syp, Currency.Usd];

    /// <summary>The active boxes: the cash ones first, the box the money goes to last of them, then the bank ones.</summary>
    public static IReadOnlyList<CashBoxDto> Boxes(IEnumerable<CashBoxDto> boxes, int? target)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        return boxes.Where(b => b.IsActive).OrderBy(b => b.Kind).ThenBy(b => b.Id == target).ThenBy(b => b.Id).ToList();
    }

    /// <summary>The main box, else the first active cash box.</summary>
    public static int? DefaultTarget(IReadOnlyList<CashBoxDto> boxes)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        var cash = boxes.Where(b => b is { IsActive: true, Kind: CashBoxKind.Cash }).ToList();
        return (cash.FirstOrDefault(b => b.Code == AccountingCodes.Main) ?? cash.FirstOrDefault())?.Id;
    }

    /// <summary>Every cash box but the one that receives; a bank box is chosen by hand.</summary>
    public static bool IsChosenAtFirst(CashBoxDto box, int? target)
    {
        ArgumentNullException.ThrowIfNull(box);
        return box.Kind == CashBoxKind.Cash && box.Id != target;
    }

    /// <summary>An amount as it stands in a field: "1,250,000", "20.00"; nothing is "0".</summary>
    public static string Plain(Currency currency, decimal amount) => amount <= 0 ? "0" : Money.FormatAmount(currency, amount);

    /// <summary>What the box gives as the form stands. Nothing is taken from the box that receives.</summary>
    public static CollectionFigures Figures(CollectionInput input, int? target)
    {
        ArgumentNullException.ThrowIfNull(input);
        // A count is of both currencies: one that was left empty is its balance, never 0 (which would be a shortage).
        string? Or(string? text, Currency currency) => string.IsNullOrWhiteSpace(text) ? Plain(currency, input.Box.Balance.In(currency)) : text;
        (CurrencyAmounts? Value, LocalText? Syp, LocalText? Usd) counted =
            input.IsCounted ? AccountingForms.Pair(Or(input.CountedSyp, Currency.Syp), Or(input.CountedUsd, Currency.Usd)) : (input.Box.Balance, null, null);
        (CurrencyAmounts? Value, LocalText? Syp, LocalText? Usd) taken =
            input.Box.Id == target ? (CurrencyAmounts.Zero, null, null) : AccountingForms.Pair(input.TakenSyp, input.TakenUsd);
        return new CollectionFigures(input.Box.Balance, input.IsCounted, counted.Value, taken.Value, counted.Syp, counted.Usd, taken.Syp, taken.Usd);
    }

    /// <summary>The totals of the chosen boxes whose amounts can be read.</summary>
    public static CollectionTotals Totals(IEnumerable<CollectionInput> inputs, int? target)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var figures = inputs.Where(i => i.IsChosen).Select(i => Figures(i, target)).Where(f => f.IsValid).ToList();
        CurrencyAmounts Sum(Func<CollectionFigures, CurrencyAmounts> of) => KindTotals.Sum(figures.Select(of));
        return new CollectionTotals(Sum(f => f.Balance), Sum(f => f.Counted!), Sum(f => f.Taken!), Sum(f => f.Stays!),
            figures.Any(f => f.IsCounted) ? KindTotals.Sum(figures.Where(f => f.IsCounted).Select(f => f.Difference!)) : null);
    }

    public sealed record Result(CreateCashCollectionRequest? Request, LocalText? Error);

    /// <summary>
    /// The request. The count is sent only when somebody counted: a sale made while the form is open, or one that a till without
    /// the server has not sent yet, would otherwise be hidden or look like missing cash. What is taken is always sent as shown: that is what leaves the drawer.
    /// </summary>
    public static Result Request(IReadOnlyList<CollectionInput> inputs, int? target, int? takenBy, string? note, Guid requestId)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var chosen = inputs.Where(i => i.IsChosen).ToList();
        if (chosen.Count == 0)
        {
            return new Result(null, CollectionsText.ChooseBox);
        }

        var lines = chosen.Select(i => (Input: i, Figures: Figures(i, target))).ToList();
        return lines.Any(l => !l.Figures.IsValid)
            ? new Result(null, CollectionsText.CheckAmounts)
            : new Result(
                new CreateCashCollectionRequest(
                    lines.Select(l => new CashCollectionLineRequest(l.Input.Box.Id, l.Input.IsCounted ? l.Figures.Counted : null, l.Figures.Taken)).ToList(),
                    target, takenBy, FormChecks.Optional(note), requestId),
                null);
    }

    /// <summary>"-5,000 SYP · +$2.00": each difference with its sign, or "Matches".</summary>
    public static string DifferenceText(CurrencyAmounts difference, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(difference);
        return difference.IsZero
            ? CashBoxesText.NoDifference.For(language)
            : string.Join(" · ", Both.Where(c => difference.In(c) != 0).Select(c => Signed(c, difference.In(c), language)));
    }

    /// <summary>The difference of one box on paper: "Not counted" where nobody counted it.</summary>
    public static string DifferenceText(CashCollectionLineDto line, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.WasCounted ? DifferenceText(line.Difference, language) : CollectionsText.NotCounted.For(language);
    }

    /// <summary>The difference of the whole record; when only some boxes were counted it says how many.</summary>
    public static string DifferenceText(CashCollectionDto collection, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(collection);
        var counted = collection.Lines.Count(l => l.WasCounted);
        return counted == 0 ? CollectionsText.NotCounted.For(language)
            : counted == collection.Lines.Count ? DifferencesText(collection, language)
            : DifferencesText(collection, language) + " · " + CollectionsText.CountedOf.Format(language, NumberText.Format(counted), NumberText.Format(collection.Lines.Count));
    }

    /// <summary>What is missing and what is too much, each on its own: a box that is short is not hidden by another that has more.</summary>
    private static string DifferencesText(CashCollectionDto collection, AppLanguage language)
    {
        var parts = Both
            .SelectMany(c => new[] { collection.Lines.Sum(l => Math.Min(0, l.Difference.In(c))), collection.Lines.Sum(l => Math.Max(0, l.Difference.In(c))) }
                .Where(amount => amount != 0)
                .Select(amount => Signed(c, amount, language)))
            .ToList();
        return parts.Count == 0 ? DifferenceText(CurrencyAmounts.Zero, language) : string.Join(" · ", parts);
    }

    /// <summary>"+5,000 SYP", "-$2.00", "0 SYP".</summary>
    public static string Signed(Currency currency, decimal amount, AppLanguage language) =>
        amount > 0 ? (language == AppLanguage.Arabic ? BidiText.Lrm + "+" + BidiText.Lrm : "+") + Money.Format(currency, amount, language) : Money.Format(currency, amount, language);

    /// <summary>Red when short, amber when there is more than there should be, quiet when it matches.</summary>
    public static string DifferenceBrush(CurrencyAmounts difference)
    {
        ArgumentNullException.ThrowIfNull(difference);
        return AccountingFormat.IsBelowZero(difference) ? "Brush.Bad" : difference.IsZero ? "Brush.TextTertiary" : "Brush.Warning";
    }
}
