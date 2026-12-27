using Gym.Client;
using Gym.Contracts;
using Gym.Domain;

namespace Gym.UI.Station;

/// <summary>What was typed for the cash in a box: both empty = not counted; one empty = nothing in that currency.</summary>
public sealed record CashCount(CurrencyAmounts? Counted, LocalText? PoundsError, LocalText? DollarsError)
{
    public bool IsValid => PoundsError is null && DollarsError is null;

    public static CashCount Read(string? pounds, string? dollars)
    {
        var (syp, sypError) = One(Currency.Syp, pounds, ShiftText.InvalidPounds);
        var (usd, usdError) = One(Currency.Usd, dollars, ShiftText.InvalidDollars);
        return sypError is not null || usdError is not null ? new CashCount(null, sypError, usdError)
            : syp is null && usd is null ? new CashCount(null, null, null)
            : new CashCount(new CurrencyAmounts(usd ?? 0m, syp ?? 0m), null, null);
    }

    private static (decimal? Value, LocalText? Error) One(Currency currency, string? text, LocalText error)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return (null, null);
        }

        return Money.Parse(currency, text) is { } value and >= 0m ? (value, null) : (null, error);
    }
}

/// <summary>The shift of this PC's cash box, for the tills and the reception (A1). No WPF: unit tested on the sample.</summary>
public static class ShiftDesk
{
    /// <summary>This PC's section, box and warehouse; null when it cannot be read (a server from before A1).</summary>
    public static async Task<WorkplaceDto?> PlaceAsync(IGymApi api, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(api);
        try
        {
            return await api.GetWorkplaceAsync(ct: ct).ConfigureAwait(true);
        }
        catch (GymApiException)
        {
            return null;
        }
    }

    /// <summary>
    /// The login's open shift on this PC's box. The same person may have another shift open on another box (the reception and
    /// the bar): that one is not this PC's. A shift from before the boxes (no box) counts for any PC.
    /// </summary>
    public static async Task<ShiftDto?> CurrentAsync(IGymApi api, WorkplaceDto? place, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(api);
        var open = await api.GetCurrentShiftAsync(ct).ConfigureAwait(true);
        if (open is null || place is null || open.CashBoxId is null || open.CashBoxId == place.CashBox.Id)
        {
            return open;
        }

        var today = DateOnly.FromDateTime(DateTime.Now);
        return (await api.GetShiftsAsync(today.AddDays(-30), today, open.CashierId, ct).ConfigureAwait(true))
            .FirstOrDefault(s => s.ClosedAt is null && s.CashierId == open.CashierId && s.CashBoxId == place.CashBox.Id);
    }

    /// <summary>The box during the shift per currency; from a server before A1 its one amount in the shift's currency.</summary>
    public static ShiftCashDto Cash(ShiftSummaryDto summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        if (summary.Cash is { } cash)
        {
            return cash;
        }

        var currency = summary.Shift.CashCurrency;
        var opening = CurrencyAmounts.Of(currency, summary.Shift.OpeningCash);
        var expected = CurrencyAmounts.Of(currency, summary.ExpectedCash);
        return new ShiftCashDto(
            opening, expected.Minus(opening), CurrencyAmounts.Zero, expected,
            summary.Shift.ClosingCash is { } counted ? CurrencyAmounts.Of(currency, counted) : null,
            summary.CashDifference is { } difference ? CurrencyAmounts.Of(currency, difference) : null);
    }

    /// <summary>
    /// What was counted at the opening less what the system says is in the box. Null: nothing to compare with (the balance is
    /// not known or hidden from this login, nothing is typed yet, or it is the first count of the box, which sets its start).
    /// </summary>
    public static CurrencyAmounts? OpeningGap(WorkplaceDto? place, CurrencyAmounts? counted) =>
        place is null or { CashBox.BalanceHidden: true } or { IsFirstCount: true } || counted is null ? null : counted.Minus(place.CashBox.Balance);

    /// <summary>"At the start: Short 5,000 SYP", or null when the opening matched (or was not counted).</summary>
    public static string? OpeningDifferenceLine(ShiftCashDto cash, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(cash);
        return cash.OpeningDifference is { IsZero: false } gap ? ShiftText.OpeningDifferenceLine.Format(language, DifferenceText(gap, language)) : null;
    }

    /// <summary>What was given back out of the box during the shift (A2); null: nothing.</summary>
    public static CurrencyAmounts? Refunded(ShiftSummaryDto summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var given = (summary.CashLines ?? []).Where(l => l.Type == CashMovementType.Refund).Aggregate(CurrencyAmounts.Zero, (sum, l) => sum.Plus(CurrencyAmounts.Of(l.Currency, -l.Amount)));
        return given.IsZero ? null : given;
    }

    /// <summary>"Short 5,000 SYP · Extra $2.00", or "Matches".</summary>
    public static string DifferenceText(CurrencyAmounts difference, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(difference);
        var parts = new[] { Currency.Syp, Currency.Usd }
            .Where(c => difference.In(c) != 0)
            .Select(c => (difference.In(c) < 0 ? ShiftText.Short : ShiftText.Extra).Format(language, Money.Format(c, Math.Abs(difference.In(c)), language)))
            .ToList();
        return parts.Count == 0 ? ShiftText.Matches.For(language) : string.Join(" · ", parts);
    }

    /// <summary>Short in any currency is bad, extra is a warning, nothing is good.</summary>
    public static string DifferenceBrush(CurrencyAmounts difference)
    {
        ArgumentNullException.ThrowIfNull(difference);
        return difference.Usd < 0 || difference.Syp < 0 ? "Brush.Bad" : difference.IsZero ? "Brush.Good" : "Brush.Warning";
    }

    /// <summary>To whom the box can be handed: every active colleague but the cashier.</summary>
    public static async Task<IReadOnlyList<StaffNameDto>> ReceiversAsync(IGymApi api, int cashierId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(api);
        try
        {
            return (await api.GetColleaguesAsync(ct).ConfigureAwait(true)).Where(s => s.Id != cashierId).ToList();
        }
        catch (GymApiException)
        {
            return []; // the shift closes without a handover
        }
    }

    /// <summary>The stock counts made since the shift opened, newest first (they need the server: none offline).</summary>
    public static async Task<IReadOnlyList<StockCountSummaryDto>> GoodsCountsAsync(IGymApi api, ShiftDto shift, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(api);
        ArgumentNullException.ThrowIfNull(shift);
        try
        {
            var from = DateOnly.FromDateTime(shift.OpenedAt.ToLocalTime());
            return (await api.GetStockCountsAsync(from, DateOnly.FromDateTime(DateTime.Now), ct).ConfigureAwait(true))
                .Where(c => c.Status != StockCountStatus.Cancelled && c.StartedAt >= shift.OpenedAt)
                .OrderByDescending(c => c.StartedAt)
                .ToList();
        }
        catch (Exception ex) when (ex is GymApiException or System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            return [];
        }
    }
}
