using System.Windows;
using System.Windows.Controls;
using Gym.Cafeteria.Receipts;
using Gym.Cafeteria.Sales;
using Gym.Client;
using Gym.Contracts;
using Gym.UI;
using Gym.UI.Controls;
using Gym.UI.Shell;
using Gym.UI.Station;

namespace Gym.Cafeteria.Pages;

/// <summary>The shift-close screen. Logic in <see cref="ShiftViewModel"/>; this class wires the controls and the printer.</summary>
public partial class ShiftClosePage : PageView
{
    private readonly ShiftViewModel model;
    private readonly IReceiptPrinter printer;
    private bool loaded;
    private bool syncing;

    public ShiftClosePage(PageContext context)
        : base(context)
    {
        InitializeComponent();
        printer = CafeteriaApp.PrinterFor(context);
        // H2: every cashier's shifts with cafeteria.all-sales (an administrator has it), otherwise his own.
        var allSales = context.Session.Access.Allows(PermissionNames.CafeteriaAllSales);
        model = new ShiftViewModel(context.Api, () => Context.StationName, allSales ? null : context.Session.Staff.Id, context.Language);
        StationAccess.For(context).Changed += (_, _) => UpdateCloseState();
        HistoryList.ItemsSource = model.History;
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ShiftViewModel.Shown) or nameof(ShiftViewModel.Current))
            {
                UpdateView();
            }
        };
        Context.Live.SaleCompleted += sale => _ = Dispatcher.InvokeAsync(async () =>
        {
            if (loaded && IsVisible)
            {
                await QuietlyAsync(() => model.LoadAsync()).ConfigureAwait(true);
            }
        });
        if (context.Sync is { } sync)
        {
            System.ComponentModel.PropertyChangedEventManager.AddHandler(sync, OnSyncChanged, string.Empty);
        }
    }

    public ShiftViewModel Model => model;

    public override async Task OnShownAsync(CancellationToken cancellationToken)
    {
        await model.LoadAsync(cancellationToken).ConfigureAwait(true);
        loaded = true;
        UpdateView();
    }

    public override void OnLanguageChanged()
    {
        model.Language = Context.Language;
        UpdateView();
    }

    /// <summary>
    /// H2 (owner, 2026-12-05): a shift can be closed also offline (the close goes through the outbox after the sales), so
    /// <see cref="ISyncStatus.CanCloseShift"/> is always true now and the blocked state below is no longer reached.
    /// </summary>
    private void UpdateCloseState()
    {
        var language = Context.Language;
        if (Context.Sync is not { } sync || sync.CanCloseShift)
        {
            // H2: closing needs cafeteria.shift-close (off with the reason otherwise).
            var allowed = StationAccess.For(Context).Allows(PermissionNames.CafeteriaShiftClose);
            CloseButton.IsEnabled = allowed;
            ToolTipService.SetShowOnDisabled(CloseButton, true);
            CloseButton.ToolTip = allowed ? null : CafeteriaStationText.ActionNotAllowed.For(language);
            CloseBlockedText.Visibility = Visibility.Collapsed;
            return;
        }

        // The cash is counted when the shift can be closed: until then only the reason and the (off) button.
        CloseButton.IsEnabled = false;
        CloseBlockedText.Text = !sync.IsOnline
            ? SyncText.ShiftCloseOffline.For(language)
            : BidiText.FixNumbers(SyncText.ShiftClosePending.Format(language, sync.PendingCount), language);
        CloseBlockedText.Visibility = Visibility.Visible;
    }

    private void OnSyncChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => _ = Dispatcher.InvokeAsync(UpdateCloseState);

    private void UpdateView()
    {
        var language = Context.Language;
        var shown = model.Shown;
        SummaryPanel.Visibility = shown is null ? Visibility.Collapsed : Visibility.Visible;
        NoShift.Visibility = shown is null && loaded ? Visibility.Visible : Visibility.Collapsed;
        CloseCard.Visibility = model.Current is null ? Visibility.Collapsed : Visibility.Visible;
        OpenCard.Visibility = model.Current is null && loaded ? Visibility.Visible : Visibility.Collapsed;
        syncing = true;
        HistoryList.SelectedItem = shown is null ? null : model.History.FirstOrDefault(h => h.Id == shown.Shift.Id);
        syncing = false;
        UpdateBox();
        UpdateCloseState();
        if (shown is null)
        {
            return;
        }

        var shift = shown.Shift;
        var isOpen = shift.ClosedAt is null;
        ShiftTitle.Text = BidiText.FixNumbers(CafeteriaText.ShiftTitle.Format(language, NumberText.Format(shift.Id)), language);
        ShiftStatus.Tone = isOpen ? PillTone.Good : PillTone.Neutral;
        ShiftStatus.Text = (isOpen ? CafeteriaText.ShiftStillOpen : CafeteriaText.ShiftClosedState).For(language);
        BidiText.SetText(ShiftStation, shift.Station);
        BidiText.SetText(ShiftCashier, shift.CashierName);
        ShiftWhen.Text = BidiText.FixNumbers(
            shift.ClosedAt is { } closed
                ? CafeteriaText.OpenedClosed.Format(language, DateText.DateAndTime(shift.OpenedAt, language), DateText.Time(closed))
                : CafeteriaText.OpenedAt.Format(language, DateText.DateAndTime(shift.OpenedAt, language)),
            language);
        var offlineLine = ShiftCloseInfo.OfflineLine(shift, language);
        OfflineCloseText.Text = offlineLine ?? "";
        OfflineCloseRow.Visibility = offlineLine is null ? Visibility.Collapsed : Visibility.Visible;

        // The sales are in the shift's cash currency (a past shift keeps the currency it was recorded in); the cash of the
        // box is per currency (A1).
        var cash = shift.CashCurrency;
        SalesCountText.Text = NumberText.Format(shown.SaleCount);
        SalesTotalText.Currency = cash;
        SalesTotalText.Amount = shown.SalesTotal;
        var box = ShiftDesk.Cash(shown);
        ShowPair(OpeningSypText, OpeningUsdText, box.Opening);
        ShowPair(ExpectedSypText, ExpectedUsdText, box.Expected);
        var atOpening = ShiftDesk.OpeningDifferenceLine(box, language);
        OpeningGapText.Text = atOpening ?? "";
        OpeningGapText.Visibility = atOpening is null ? Visibility.Collapsed : Visibility.Visible;
        OpeningGapText.SetResourceReference(TextBlock.ForegroundProperty, ShiftDesk.DifferenceBrush(box.OpeningDifference ?? CurrencyAmounts.Zero));
        if (shown.Paid is { } paid && cash == Gym.Domain.Currency.Usd)
        {
            PaidSplitText.Text = BidiText.FixNumbers(
                CafeteriaText.PaidSplit.Format(language, Money.Format(paid.Usd, language), Money.FormatSyp(paid.Syp, language), Money.Format(paid.SypValue, language)),
                language);
            PaidSplitText.Visibility = Visibility.Visible;
        }
        else if (shown.Paid is { UsdCount: > 0 } before)
        {
            // Prices in pounds now, with dollar sales from before the switch in this shift.
            PaidSplitText.Text = BidiText.FixNumbers(
                CafeteriaText.PaidSplitSyp.Format(language, Money.FormatSyp(before.Syp, language), Money.Format(before.Usd, language), Money.FormatSyp(before.UsdValue, language)),
                language);
            PaidSplitText.Visibility = Visibility.Visible;
        }
        else
        {
            PaidSplitText.Visibility = Visibility.Collapsed;
        }

        if (shown.OnAccountTotal != 0)
        {
            var onAccount = CafeteriaStationText.SoldOnAccount.Format(language, Money.Format(cash, shown.OnAccountTotal, language));
            PaidSplitText.Text = PaidSplitText.Visibility == Visibility.Visible ? PaidSplitText.Text + " · " + onAccount : onAccount;
            PaidSplitText.Visibility = Visibility.Visible;
        }

        if (ShiftDesk.Refunded(shown) is { } givenBack)
        {
            var refunds = RefundText.InShift.Format(language, Money.Format(givenBack, language));
            PaidSplitText.Text = PaidSplitText.Visibility == Visibility.Visible ? PaidSplitText.Text + " · " + refunds : refunds;
            PaidSplitText.Visibility = Visibility.Visible;
        }

        CountedBox.Visibility = !isOpen ? Visibility.Visible : Visibility.Collapsed;
        var handed = shift.HandedTo is { } receiver ? " · " + ShiftText.HandedTo.Format(language, receiver) : "";
        if (box.Counted is { } counted)
        {
            var difference = box.Difference ?? counted.Minus(box.Expected);
            CountedText.Text = BidiText.FixNumbers(CafeteriaText.CountedWas.Format(language, Money.Format(counted, language)), language) + handed;
            CountedDifferenceText.Text = ShiftDesk.DifferenceText(difference, language);
            CountedDifferenceText.SetResourceReference(TextBlock.ForegroundProperty, ShiftDesk.DifferenceBrush(difference));
            CountedDifferenceText.Visibility = Visibility.Visible;
        }
        else
        {
            CountedText.Text = CafeteriaText.NotCounted.For(language) + handed;
            CountedDifferenceText.Visibility = Visibility.Collapsed;
        }

        var items = shown.Products.Select(p => new SoldItem(p, language, cash)).ToList();
        ItemsGrid.ItemsSource = items;
        NoSales.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>A1: the box this PC works on and what should be in it now.</summary>
    private void UpdateBox()
    {
        var language = Context.Language;
        var name = model.Place?.CashBox is { } box ? StationSections.Name(box.NameEn, box.NameAr, language) : null;
        CloseBoxText.Text = name ?? CafeteriaText.CloseShiftTitle.For(language);
        OpenBoxText.Text = name ?? "";
        OpenBoxText.Visibility = name is null ? Visibility.Collapsed : Visibility.Visible;
        if (model.Current is { } current)
        {
            var cash = ShiftDesk.Cash(current);
            ShowPair(CloseExpectedSyp, CloseExpectedUsd, cash.Expected);
            ProvisionalText.Visibility = cash.IsProvisional ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void ShowPair(TextBlock pounds, TextBlock dollars, CurrencyAmounts amounts)
    {
        pounds.Text = Money.FormatSyp(amounts.Syp, Context.Language);
        dollars.Text = Money.Format(amounts.Usd, Context.Language);
    }

    private async Task QuietlyAsync(Func<Task> work)
    {
        try
        {
            await work().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // A background refresh that fails is caught up on the next visit.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }

    private void Print(ShiftSummaryDto summary)
    {
        if (Context.IsSample)
        {
            return;
        }

        try
        {
            printer.Print(ReceiptLayout.ForShift(summary, Context.Language, DateTime.UtcNow), Context.Station.PrinterName);
            Context.Ui.Toast(CafeteriaText.ZReportPrinted);
        }
        catch (ReceiptPrintException ex)
        {
            Context.Ui.Toast(CafeteriaText.PrintFailedDetail.Format(Context.Language, ex.Text.For(Context.Language) + (ex.Detail is { Length: > 0 } detail ? " " + detail : "")),
                ToastKind.Error);
        }
    }

    private async void OnCloseClick(object sender, RoutedEventArgs e) => await CloseAsync().ConfigureAwait(true);

    private async Task CloseAsync(CurrencyAmounts? typed = null)
    {
        if (model.Current is not { } current)
        {
            return;
        }

        // The box may have moved since the page opened (a voucher, another till): the count compares with the figure of now.
        await QuietlyAsync(() => model.LoadAsync()).ConfigureAwait(true);
        current = model.Current ?? current;
        var goods = StationAccess.For(Context).Allows(PermissionNames.CafeteriaStockCount) && Context.Sync is not { IsOnline: false };
        if (await ShiftDialogs.CloseAsync(Context, current, model.Place, goods, request => model.CloseAsync(request), typed).ConfigureAwait(true) is { } closed)
        {
            Print(closed);
        }
        else
        {
            await QuietlyAsync(() => model.LoadAsync()).ConfigureAwait(true);
        }
    }

    private async void OnOpenClick(object sender, RoutedEventArgs e)
    {
        // The box may have moved since the page opened (emptied by the management): the count compares with the figure of now.
        await QuietlyAsync(() => model.LoadAsync()).ConfigureAwait(true);
        if (model.Current is null)
        {
            await OpenAsync().ConfigureAwait(true);
        }
    }

    private Task<bool> OpenAsync(CurrencyAmounts? typed = null, bool offline = false) =>
        ShiftDialogs.OpenAsync(Context, model.Place, opening => model.OpenAsync(opening), typed, offline);

    /// <summary>Smoke screenshot "shift-close-count": counting the box, some pounds short (the screenshot closes the dialog).</summary>
    internal Task ShowCountSampleAsync()
    {
        if (model.Current is { } current)
        {
            var expected = ShiftDesk.Cash(current).Expected;
            _ = CloseAsync(expected.Minus(new CurrencyAmounts(0, Math.Min(5_000, expected.Syp))));
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Smoke screenshot "shift-open": the shift is closed and the opening count asked, with its difference (last of the page's
    /// states); <paramref name="offline"/>: with the note that the server confirms the figure.
    /// </summary>
    internal async Task ShowOpenSampleAsync(bool offline = false)
    {
        if (model.Current is { } current)
        {
            await model.CloseAsync(new CloseShiftRequest(Counted: ShiftDesk.Cash(current).Expected)).ConfigureAwait(true);
        }

        var box = model.Place?.CashBox.Balance ?? CurrencyAmounts.Zero;
        _ = OpenAsync(new CurrencyAmounts(box.Usd, Math.Max(0, box.Syp - 5_000)), offline);
    }

    /// <summary>Smoke screenshot "shift-opened-short": a shift that was opened 5,000 pounds short.</summary>
    internal async Task ShowOpenedShortSampleAsync()
    {
        if (model.Current is { } current)
        {
            await model.CloseAsync(new CloseShiftRequest(Counted: ShiftDesk.Cash(current).Expected)).ConfigureAwait(true);
        }

        var box = model.Place?.CashBox.Balance ?? CurrencyAmounts.Zero;
        await model.OpenAsync(new CurrencyAmounts(box.Usd, Math.Max(0, box.Syp - 5_000))).ConfigureAwait(true);
    }

    private async void OnPrintClick(object sender, RoutedEventArgs e) => await ShowReportAsync().ConfigureAwait(true);

    /// <summary>
    /// Smoke screenshots (H2): yesterday's shift, closed on a till without the server; its close reached the server this
    /// morning. <paramref name="report"/>: its shift (Z) report too.
    /// </summary>
    internal async Task ShowClosedOfflineSampleAsync(bool report)
    {
        var yesterday = DateOnly.FromDateTime(DateTime.Today.AddDays(-1));
        var shifts = await Context.Api.GetShiftsAsync(yesterday, yesterday).ConfigureAwait(true);
        if (shifts.FirstOrDefault(s => s.ClosedOffline) is { } shift)
        {
            await model.ShowAsync(shift.Id).ConfigureAwait(true);
            if (report)
            {
                _ = ShowReportAsync();
            }
        }
    }

    /// <summary>Smoke screenshot "shift-report": opens the report preview (the screenshot closes it).</summary>
    internal Task OpenReportForScreenshot()
    {
        _ = ShowReportAsync();
        return Task.CompletedTask;
    }

    /// <summary>The shift (Z) report of the shown shift as it prints, with a Print button.</summary>
    private async Task ShowReportAsync()
    {
        if (model.Shown is not { } summary)
        {
            return;
        }

        var paper = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 12),
            Child = ReceiptView.Create(ReceiptLayout.ForShift(summary, Context.Language, DateTime.UtcNow), ReceiptView.PaperWidth),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 16,
                ShadowDepth = 3,
                Opacity = 0.45,
                Color = TryFindResource("Color.Shadow") as System.Windows.Media.Color? ?? System.Windows.Media.Colors.Black,
            },
        };
        paper.SetResourceReference(Border.BackgroundProperty, "Brush.Paper");
        var scroller = new ScrollViewer
        {
            Content = paper,
            MaxHeight = 560,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
        };
        await Context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = CafeteriaText.ZReportTitle,
            Message = Context.IsSample ? CafeteriaText.SamplePrinterNote : null,
            Content = scroller,
            PrimaryText = CafeteriaText.Print,
            SecondaryText = CommonText.Close,
            Width = 460,
            OnPrimary = () =>
            {
                Print(summary);
                return Task.FromResult(true);
            },
        }).ConfigureAwait(true);
    }

    private async void OnHistorySelected(object sender, SelectionChangedEventArgs e)
    {
        if (syncing || HistoryList.SelectedItem is not ShiftListItem item || item.Id == model.Shown?.Shift.Id)
        {
            return;
        }

        try
        {
            await model.ShowAsync(item.Id).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Show it; the list stays usable.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Context.Ui.ShowError(ex);
        }
    }
}
