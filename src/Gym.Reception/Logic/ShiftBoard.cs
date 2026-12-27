using Gym.Client;
using Gym.Contracts;
using Gym.UI.Station;

namespace Gym.Reception.Logic;

/// <summary>
/// The reception's cash box without WPF (A1): this PC's box, the login's open shift on it, opening, closing and the past
/// shifts. Unit tested on the sample.
/// </summary>
public sealed class ShiftBoard(IGymApi api, Func<string> station, int staffId)
{
    public const int HistoryDays = 14;
    private const int HistoryRows = 20;

    /// <summary>This PC's section and box (null: not known).</summary>
    public WorkplaceDto? Place { get; private set; }

    /// <summary>The login's open shift on this PC's box, or null.</summary>
    public ShiftSummaryDto? Current { get; private set; }

    /// <summary>The shift on screen: the open one, or a past one picked in the list.</summary>
    public ShiftSummaryDto? Shown { get; private set; }

    /// <summary>The login's shifts of the last days on this box, newest first.</summary>
    public IReadOnlyList<ShiftSummaryDto> History { get; private set; } = [];

    public async Task LoadAsync(CancellationToken ct = default)
    {
        Place = await ShiftDesk.PlaceAsync(api, ct).ConfigureAwait(true);
        var open = await ShiftDesk.CurrentAsync(api, Place, ct).ConfigureAwait(true);
        Current = open is null ? null : await api.GetShiftSummaryAsync(open.Id, ct).ConfigureAwait(true);
        var today = DateOnly.FromDateTime(DateTime.Now);
        var shifts = await api.GetShiftsAsync(today.AddDays(1 - HistoryDays), today, staffId, ct).ConfigureAwait(true);
        var history = new List<ShiftSummaryDto>();
        foreach (var shift in shifts
                     .Where(s => s.CashierId == staffId && (Place is null || s.CashBoxId is null || s.CashBoxId == Place.CashBox.Id))
                     .OrderByDescending(s => s.OpenedAt).Take(HistoryRows))
        {
            history.Add(Current is { } now && now.Shift.Id == shift.Id ? now : await api.GetShiftSummaryAsync(shift.Id, ct).ConfigureAwait(true));
        }

        History = history;
        Shown = Current ?? history.FirstOrDefault(h => h.Shift.Id == Shown?.Shift.Id) ?? history.FirstOrDefault();
    }

    public void Show(int shiftId) => Shown = History.FirstOrDefault(h => h.Shift.Id == shiftId) ?? Shown;

    /// <summary>Opens the shift on this PC's box with what was counted in it.</summary>
    public async Task OpenAsync(CurrencyAmounts opening, CancellationToken ct = default)
    {
        await api.OpenShiftAsync(new OpenShiftRequest(station(), 0, opening, Place?.CashBox.Id), ct).ConfigureAwait(true);
        await LoadAsync(ct).ConfigureAwait(true);
    }

    /// <summary>Closes the open shift with the count and the handover.</summary>
    public async Task<ShiftSummaryDto> CloseAsync(CloseShiftRequest request, CancellationToken ct = default)
    {
        var open = Current ?? throw new InvalidOperationException("No shift is open.");
        var closed = await api.CloseShiftAsync(open.Shift.Id, request, ct).ConfigureAwait(true);
        await LoadAsync(ct).ConfigureAwait(true);
        Shown = closed;
        return closed;
    }
}
