using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using Gym.Client;
using Gym.Contracts;
using Gym.Domain;
using Gym.Reception.Logic;
using Gym.Reception.Views;
using Gym.UI;
using Gym.UI.Controls;
using Gym.UI.Shell;
using Gym.UI.Station;

namespace Gym.Reception.Pages;

/// <summary>What came in or went out during the shift, by kind: "Subscription" and its amounts.</summary>
public sealed record ShiftMoveRow(string Name, string Amount);

/// <summary>A shift in the list.</summary>
public sealed record ShiftHistoryRow(ShiftSummaryDto Summary, AppLanguage Language)
{
    public int Id => Summary.Shift.Id;

    public string Day => DateText.ShortDate(DateOnly.FromDateTime(Summary.Shift.OpenedAt.ToLocalTime()), Language);

    public string Hours => Summary.Shift.ClosedAt is { } closed
        ? $"{DateText.Time(Summary.Shift.OpenedAt)} – {DateText.Time(closed)}"
        : DateText.Time(Summary.Shift.OpenedAt);

    private bool IsShort => ShiftDesk.Cash(Summary).Difference is { } difference && (difference.Usd < 0 || difference.Syp < 0);

    public PillTone Tone => Summary.Shift.ClosedAt is null ? PillTone.Good : IsShort ? PillTone.Bad : PillTone.Neutral;

    public string Status => (Summary.Shift.ClosedAt is null ? ReceptionShiftText.Open : IsShort ? ReceptionShiftText.Short : ReceptionShiftText.Closed).For(Language);
}

/// <summary>The reception's cash box page (A1, permission <c>reception.shift</c>). Logic in <see cref="ShiftBoard"/>.</summary>
public partial class ShiftPage : PageView
{
    private readonly ShiftBoard board;
    private readonly PageGate gate;
    private bool loaded;
    private bool syncing;

    public ShiftPage(PageContext context)
        : base(context)
    {
        InitializeComponent();
        board = new ShiftBoard(context.Api, () => Context.StationName, context.Session.Staff.Id);
        gate = new PageGate(this, PermissionNames.ReceptionShift, ReceptionShiftText.Page);
        gate.Access.Changed += async (_, _) =>
        {
            if (IsVisible)
            {
                await OnShownAsync(CancellationToken.None).ConfigureAwait(true);
            }
        };
    }

    public override async Task OnShownAsync(CancellationToken cancellationToken)
    {
        if (!await gate.CheckAsync(cancellationToken).ConfigureAwait(true))
        {
            return;
        }

        await board.LoadAsync(cancellationToken).ConfigureAwait(true);
        loaded = true;
        Render();
    }

    public override void OnLanguageChanged()
    {
        gate.ApplyLanguage();
        Render();
    }

    /// <summary>Smoke screenshots "shift-open" and "shift-open-offline": the count at the opening and its difference.</summary>
    internal Task ShowOpenSampleAsync(bool offline = false)
    {
        _ = OpenAsync(new CurrencyAmounts(50, 400_000), offline);
        return Task.CompletedTask;
    }

    /// <summary>Smoke screenshot "shift-running": an open shift that took two renewals, one in dollars and one in pounds.</summary>
    internal async Task ShowRunningSampleAsync()
    {
        if (board.Current is null)
        {
            await board.OpenAsync(new CurrencyAmounts(50, 400_000)).ConfigureAwait(true);
            var plan = (await Context.Api.GetPlansAsync().ConfigureAwait(true)).First(p => p.IsActive);
            var members = (await Context.Api.SearchMembersAsync(pageSize: 2).ConfigureAwait(true)).Items;
            foreach (var (member, currency) in members.Zip([Currency.Usd, Currency.Syp]))
            {
                await Context.Api.RenewMemberAsync(member.Id, plan.Id, new PaymentRequest(currency)).ConfigureAwait(true);
            }
        }

        await OnShownAsync(CancellationToken.None).ConfigureAwait(true);
    }

    /// <summary>Smoke screenshot "shift-count": the count at the close, some pounds short.</summary>
    internal async Task ShowCountSampleAsync()
    {
        await ShowRunningSampleAsync().ConfigureAwait(true);
        if (board.Current is { } current)
        {
            _ = CloseAsync(ShiftDesk.Cash(current).Expected.Minus(new CurrencyAmounts(0, 10_000)));
        }
    }

    /// <summary>Smoke screenshot "shift-closed": the shift closed 10,000 pounds short and handed to a colleague.</summary>
    internal async Task ShowClosedSampleAsync()
    {
        await ShowRunningSampleAsync().ConfigureAwait(true);
        if (board.Current is { } current)
        {
            var receiver = (await ShiftDesk.ReceiversAsync(Context.Api, Context.Session.Staff.Id).ConfigureAwait(true)).FirstOrDefault();
            await board.CloseAsync(new CloseShiftRequest(
                Counted: ShiftDesk.Cash(current).Expected.Minus(new CurrencyAmounts(0, 10_000)), HandToStaffId: receiver?.Id)).ConfigureAwait(true);
        }

        Render();
    }

    private void Render()
    {
        var language = Context.Language;
        var box = board.Place?.CashBox is { } place ? StationSections.Name(place.NameEn, place.NameAr, language) : ReceptionShiftText.Page.For(language);
        BoxName.Text = box;
        var current = board.Current;
        BoxLabel.Text = (current is null ? ReceptionShiftText.NoShiftOpen : ShiftText.Expected).For(language);
        var expected = current is null ? null : ShiftDesk.Cash(current).Expected;
        BoxSyp.Visibility = BoxUsd.Visibility = expected is null ? Visibility.Collapsed : Visibility.Visible;
        BoxSyp.Text = Money.FormatSyp(expected?.Syp ?? 0, language);
        BoxUsd.Text = Money.Format(expected?.Usd ?? 0, language);
        ActionButton.Content = (current is null ? ShiftText.Open : ShiftText.CountAndClose).For(language);
        ThemeAssist.SetIcon(ActionButton, current is null ? UiIcons.Clock : UiIcons.Lock);

        syncing = true;
        var rows = board.History.Select(h => new ShiftHistoryRow(h, language)).ToList();
        HistoryList.ItemsSource = rows;
        HistoryList.SelectedItem = rows.FirstOrDefault(r => r.Id == board.Shown?.Shift.Id);
        syncing = false;
        RenderShift(language);
    }

    private void RenderShift(AppLanguage language)
    {
        ShiftPanel.Visibility = board.Shown is null ? Visibility.Collapsed : Visibility.Visible;
        NoShift.Visibility = board.Shown is null && loaded ? Visibility.Visible : Visibility.Collapsed;
        if (board.Shown is not { } summary)
        {
            return;
        }

        var shift = summary.Shift;
        var row = new ShiftHistoryRow(summary, language);
        BidiText.SetText(ShiftCashier, shift.CashierName);
        ShiftStatus.Tone = row.Tone;
        ShiftStatus.Text = row.Status;
        ShiftWhen.Text = BidiText.FixNumbers(
            shift.ClosedAt is { } closed
                ? ReceptionShiftText.OpenedClosed.Format(language, DateText.DateAndTime(shift.OpenedAt, language), DateText.Time(closed))
                : ReceptionShiftText.OpenedAt.Format(language, DateText.DateAndTime(shift.OpenedAt, language)),
            language);
        var cash = ShiftDesk.Cash(summary);
        CashView.Show(cash, language);
        ProvisionalText.Visibility = cash.IsProvisional ? Visibility.Visible : Visibility.Collapsed;
        Show(HandedText, shift.HandedTo is { } receiver ? ShiftText.HandedTo.Format(language, receiver) : null);
        Show(NoteText, shift.Note);
        Show(NotCashText, summary.NonCashTotal == 0 ? null : ReceptionShiftText.NotCash.Format(language, Money.Format(shift.CashCurrency, summary.NonCashTotal, language)));
        var moves = (summary.CashLines ?? [])
            .GroupBy(l => l.Type)
            .Select(g => new ShiftMoveRow(
                Gym.Admin.Pages.AccountingText.Movement(g.Key).For(language), Money.Format(CurrencyAmounts.Sum(g.Select(l => (l.Currency, l.Amount))), language)))
            .ToList();
        MoveList.ItemsSource = moves;
        NoMoves.Visibility = moves.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void Show(TextBlock block, string? text)
    {
        block.Text = text ?? "";
        block.Visibility = string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void OnActionClick(object sender, RoutedEventArgs e)
    {
        try
        {
            // The box may have moved since the page opened (another PC, a voucher).
            await board.LoadAsync().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is GymApiException or HttpRequestException or TaskCanceledException)
        {
            Context.Ui.ShowError(ex);
            return;
        }

        Render();
        await (board.Current is null ? OpenAsync() : CloseAsync()).ConfigureAwait(true);
    }

    private async Task OpenAsync(CurrencyAmounts? typed = null, bool offline = false)
    {
        await ShiftDialogs.OpenAsync(Context, board.Place, opening => board.OpenAsync(opening), typed, offline).ConfigureAwait(true);
        Render();
    }

    private async Task CloseAsync(CurrencyAmounts? typed = null)
    {
        if (board.Current is { } current)
        {
            await ShiftDialogs.CloseAsync(Context, current, board.Place, goodsCount: false, request => board.CloseAsync(request), typed).ConfigureAwait(true);
            Render();
        }
    }

    private void OnHistorySelected(object sender, SelectionChangedEventArgs e)
    {
        if (!syncing && HistoryList.SelectedItem is ShiftHistoryRow row)
        {
            board.Show(row.Id);
            RenderShift(Context.Language);
        }
    }
}
