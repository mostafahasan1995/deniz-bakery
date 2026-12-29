using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Gym.Admin.Logic;
using Gym.Client;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Controls;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

public static class DashboardText
{
    public static LocalText OrdersToday { get; } = new("Orders today", "طلبات اليوم");

    public static LocalText BusiestHour { get; } = new("Busiest hour {0}", "ساعة الذروة {0}");

    public static LocalText NoOrdersYet { get; } = new("No orders yet", "لا توجد طلبات بعد");

    public static LocalText BoxesTotal { get; } = new("In the cash boxes", "في الصناديق");

    public static LocalText BoxesLine { get; } = new("{0} · {1} boxes", "{0} · عدد الصناديق {1}");

    public static LocalText BelowMinimum { get; } = new("Below the minimum", "تحت الحد الأدنى");

    public static LocalText NotYetIn { get; } = new("Not signed in yet: {0}", "لم يسجّلوا بعد: {0}");

    public static LocalText AllIn { get; } = new("Everyone expected is in", "حضر كل المتوقعين");

    public static LocalText SalesToday { get; } = new("Sales today", "مبيعات اليوم");

    public static LocalText AverageOrder { get; } = new("Average order {0}", "متوسط الطلب {0}");

    public static LocalText ChartTitle { get; } = new("Orders by hour · today", "الطلبات حسب الساعة · اليوم");

    public static LocalText Peak { get; } = new("Busiest {0} · {1} orders", "الذروة {0} · عدد الطلبات {1}");

    public static LocalText MonthTitle { get; } = new("Sales this month", "مبيعات هذا الشهر");

    public static LocalText MonthRange { get; } = new("{0} to {1}", "من {0} إلى {1}");

    public static LocalText Paid { get; } = new("Paid", "مدفوع");

    public static LocalText OnAccount { get; } = new("On account", "على الحساب");

    public static LocalText Refunds { get; } = new("Refunds", "مرتجعات");

    public static LocalText BoxesTitle { get; } = new("Cash boxes now", "الصناديق الآن");

    public static LocalText BoxCount { get; } = new("{0} boxes", "عدد الصناديق {0}");

    public static LocalText Box { get; } = new("Box", "الصندوق");

    public static LocalText Holder { get; } = new("Held by", "بعهدة");

    public static LocalText Dollars { get; } = new("Dollars", "دولار");

    public static LocalText Pounds { get; } = new("Pounds", "ليرة");

    public static LocalText NoBoxes { get; } = new("No cash boxes to show", "لا توجد صناديق للعرض");

    public static LocalText NoBoxesText { get; } = new("The boxes and what they hold show up here.", "تظهر هنا الصناديق وما فيها.");

    public static LocalText LowStock { get; } = new("Low stock", "مخزون منخفض");

    public static LocalText LowItems { get; } = new("{0} items", "عدد الأصناف {0}");

    public static LocalText LeftOfMin { get; } = new("{0} left · min {1}", "المتبقي {0} · الحد الأدنى {1}");

    public static LocalText StockOk { get; } = new("Stock is fine", "المخزون جيد");

    public static LocalText StockOkText { get; } = new("No item is below its minimum.", "لا يوجد صنف تحت الحد الأدنى.");

    public static LocalText BackupFailedTitle { get; } = new("The last backup failed", "فشل آخر نسخ احتياطي");

    public static LocalText BackupTooOldTitle { get; } = new("No backup for more than 2 days", "لا يوجد نسخ احتياطي منذ أكثر من يومين");

    public static LocalText BackupNeverTitle { get; } = new("No backup yet", "لا يوجد نسخ احتياطي بعد");

    public static LocalText BackupLastGood { get; } = new("Last good backup: {0}. Open Backups to check the drive.", "آخر نسخة ناجحة: {0}. افتح صفحة النسخ الاحتياطي وتحقّق من القرص.");

    public static LocalText BackupNeverText { get; } = new("Open Backups and press Back up now.", "افتح صفحة النسخ الاحتياطي واضغط «نسخ احتياطي الآن».");

    // Luxe dashboard (2026-12-05)

    public static LocalText DailyTitle { get; } = new("Daily sales · last 30 days", "المبيعات اليومية · آخر 30 يومًا");

    public static LocalText DailySubUsd { get; } = new("{0} to {1} · in dollars", "من {0} إلى {1} · بالدولار");

    public static LocalText DailySubSyp { get; } = new("{0} to {1} · in Syrian pounds", "من {0} إلى {1} · بالليرة السورية");

    public static LocalText AveragePerDay { get; } = new("Average per day", "متوسط اليوم");

    public static LocalText BestDay { get; } = new("Best day", "أعلى يوم");

    public static LocalText TodayBubble { get; } = new("Today {0}", "اليوم {0}");

    public static LocalText Total { get; } = new("Total", "المجموع");

    public static LocalText StaffNowTitle { get; } = new("Staff in now", "الموظفون الآن");

    public static LocalText Live { get; } = new("Live", "مباشر");

    public static LocalText StaffNowSub { get; } = new("From the staff sign-in", "حسب تسجيل دوام الموظفين");

    public static LocalText InNow { get; } = new("In now", "موجود الآن");

    public static LocalText StaffDetail { get; } = new("{0} · in since {1}", "{0} · موجود منذ {1}");

    public static LocalText StaffSince { get; } = new("In since {0}", "موجود منذ {0}");

    public static LocalText OnTime { get; } = new("On time", "في الموعد");

    public static LocalText ArrivedNow { get; } = new("Just arrived", "وصل الآن");

    public static LocalText NobodyIn { get; } = new("Nobody has clocked in yet.", "لم يسجّل أحد دخوله بعد.");
}


/// <summary>
/// The admin dashboard (luxe design). Loads on show (numbers count up from 0, the revenue line draws in, the hour bars
/// grow) and refreshes on live events and once a minute while shown (numbers count from the old value, a changed tile
/// glows, a new arrival slides into the staff list).
/// </summary>
public partial class DashboardPage : PageView
{
    private readonly DispatcherTimer refreshSoon;
    private readonly DispatcherTimer everyMinute;
    private readonly ObservableCollection<StaffRow> staffRows = [];
    private DashboardDto? dashboard;
    private BackupStatusDto? backup;
    private IReadOnlyList<AlertDto> alerts = [];
    private (decimal Paid, decimal OnAccount, decimal Refunds, decimal Total, DateOnly From, DateOnly To)? month;
    private IReadOnlyList<DayRevenue> daily = [];
    private IReadOnlyList<SaleSummaryDto> orders = [];
    private IReadOnlyList<CashBoxDto> boxes = [];
    private IReadOnlyList<AttendanceDayDto>? staffDays;
    private Dictionary<int, StaffDto> staff = [];
    private Dictionary<int, PositionDto> positions = [];
    private (int Orders, decimal Boxes, int Low, int Present, decimal Sales)? shownKpis;
    private bool loading;

    public DashboardPage(PageContext context)
        : base(context)
    {
        InitializeComponent();
        StaffList.ItemsSource = staffRows;
        foreach (var number in new[] { OrdersValue, LowValue, PresentValue, HoursTotal, StaffCount })
        {
            number.Format = value => NumberText.Format((long)Math.Round(value));
        }

        // The money counts after the tiles have risen; the month's parts one after another.
        BoxesValue.CountDelay = 360;
        RevenueValue.CountDelay = 540;
        MonthTotal.CountDelay = 700;
        MonthTotal.CountDuration = 1100;
        MonthPaid.CountDelay = 900;
        MonthOnAccount.CountDelay = 990;
        MonthRefunds.CountDelay = 1080;
        foreach (var part in new[] { MonthPaid, MonthOnAccount, MonthRefunds })
        {
            part.CountDuration = 700;
        }

        refreshSoon = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        refreshSoon.Tick += async (_, _) =>
        {
            refreshSoon.Stop();
            await RefreshAsync().ConfigureAwait(true);
        };
        everyMinute = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        everyMinute.Tick += async (_, _) => await RefreshAsync().ConfigureAwait(true);

        Loaded += (_, _) =>
        {
            Subscribe(true);
            everyMinute.Start();
        };
        Unloaded += (_, _) =>
        {
            Subscribe(false);
            everyMinute.Stop();
            refreshSoon.Stop();
        };
    }

    public override async Task OnShownAsync(CancellationToken cancellationToken) =>
        await LoadAsync(animate: true, cancellationToken).ConfigureAwait(true);

    public override void OnLanguageChanged()
    {
        Show(animate: false);
        ContractReminders.Render();
    }

    /// <summary>The low-stock rows keep copies of theme brushes: draw them again (the charts follow by themselves).</summary>
    public override void OnThemeChanged() => Show(animate: false);

    /// <summary>Smoke screenshots: a failed backup (drive unplugged) and the dashboard's warning.</summary>
    internal async Task ShowBackupFailureForSmokeAsync()
    {
        if (Context.Api is Client.Sample.SampleGymApi sample)
        {
            sample.FailNextBackup = true;
            await sample.RunBackupAsync().ConfigureAwait(true);
        }

        await OnShownAsync(CancellationToken.None).ConfigureAwait(true);
    }

    /// <summary>Smoke screenshots: the list of the alerts from the stations.</summary>
    internal async Task ShowAlertsForSmokeAsync()
    {
        await OnShownAsync(CancellationToken.None).ConfigureAwait(true);
        _ = ShowAlertsAsync();
    }

    private async Task LoadAsync(bool animate, CancellationToken ct)
    {
        dashboard = await Context.Api.GetDashboardAsync(ct).ConfigureAwait(true);
        var today = dashboard.Date;
        var first = new DateOnly(today.Year, today.Month, 1);
        var sales = await Context.Api.GetSalesReportAsync(first, today, ct).ConfigureAwait(true);
        month = (sales.Total - sales.OnAccountTotal, sales.OnAccountTotal, sales.Refunds, sales.NetTotal, first, today);

        // The last 30 days: the sales report by day, less the refunds.
        var from = today.AddDays(-(DashboardSeries.RevenueDays - 1));
        var salesDays = await Context.Api.GetSalesReportAsync(from, today, ct).ConfigureAwait(true);
        daily = DashboardSeries.DailyRevenue(today, DashboardSeries.RevenueDays, [], salesDays.ByDay, salesDays.RefundsByDay ?? []);

        try
        {
            orders = await Context.Api.GetSalesAsync(today, today, ct: ct).ConfigureAwait(true);
        }
        catch (GymApiException)
        {
            orders = []; // this account may not see the orders: the tile shows 0
        }

        try
        {
            boxes = (await Context.Api.GetCashBoxesAsync(ct: ct).ConfigureAwait(true)).Where(b => b.IsActive && !b.BalanceHidden).ToList();
        }
        catch (GymApiException)
        {
            boxes = []; // this account may not see the boxes
        }

        try
        {
            backup = await Context.Api.GetBackupStatusAsync(ct).ConfigureAwait(true);
        }
        catch (GymApiException)
        {
            backup = null; // an older server without backups: no banner
        }

        try
        {
            alerts = await Context.Api.GetAlertsAsync(ct: ct).ConfigureAwait(true);
        }
        catch (GymApiException)
        {
            alerts = []; // an older server without the stations' sync: no alerts
        }

        // H1 attendance: who is in now, with his job.
        try
        {
            staffDays = await Context.Api.GetAttendanceDaysAsync(today, today, ct: ct).ConfigureAwait(true);
            if (staff.Count == 0 || animate)
            {
                staff = (await Context.Api.GetStaffAsync(ct: ct).ConfigureAwait(true)).ToDictionary(s => s.Id);
                positions = (await Context.Api.GetPositionsAsync(includeInactive: true, ct: ct).ConfigureAwait(true)).ToDictionary(p => p.Id);
            }
        }
        catch (GymApiException)
        {
            staffDays = null; // an older server without attendance: the panel says nobody is in
        }

        await ContractReminders.LoadAsync(Context, ct).ConfigureAwait(true); // H3: contracts to look at

        Show(animate);
    }

    /// <summary>The alerts from the stations' sync (owner's conflict rules, refused changes): the banner and its list.</summary>
    private void ShowAlertsBanner(AppLanguage language)
    {
        if (alerts.Count == 0)
        {
            AlertsBanner.Visibility = Visibility.Collapsed;
            return;
        }

        AlertsTitle.Text = alerts.Count == 1
            ? AlertMessages.BannerOne.For(language)
            : BidiText.FixNumbers(AlertMessages.BannerTitle.Format(language, NumberText.Format(alerts.Count)), language);
        BidiText.SetText(AlertsText, string.Join(" · ", alerts.Take(3).Select(a => AlertMessages.Describe(a, language).Title)));
        AlertsBanner.Visibility = Visibility.Visible;
    }

    private async Task ShowAlertsAsync()
    {
        var list = new System.Windows.Controls.StackPanel();
        void Fill()
        {
            list.Children.Clear();
            var language = Context.Language;
            if (alerts.Count == 0)
            {
                list.Children.Add(new System.Windows.Controls.TextBlock { Text = AlertMessages.NoAlerts.For(language), Style = (Style)FindResource("Text.Body") });
            }

            foreach (var alert in alerts)
            {
                list.Children.Add(AlertRow(alert, language, async () =>
                {
                    await Context.Api.ResolveAlertAsync(alert.Id).ConfigureAwait(true);
                    alerts = alerts.Where(a => a.Id != alert.Id).ToList();
                    Fill();
                    ShowAlertsBanner(Context.Language);
                }));
            }
        }

        Fill();
        await Context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = AlertMessages.AlertsTitle,
            Message = AlertMessages.AlertsText,
            Content = list,
            PrimaryText = CommonText.Close,
            SecondaryText = null,
            Width = 680,
        }).ConfigureAwait(true);
    }

    private FrameworkElement AlertRow(AlertDto alert, AppLanguage language, Func<Task> seen)
    {
        var (title, text) = AlertMessages.Describe(alert, language);
        var card = new System.Windows.Controls.Border { Margin = new Thickness(0, 0, 0, 10) };
        card.SetResourceReference(StyleProperty, "Card.Inset");
        var panel = new System.Windows.Controls.DockPanel();
        var button = new System.Windows.Controls.Button { Content = AlertMessages.Seen.For(language), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        button.SetResourceReference(StyleProperty, "Button.Secondary");
        button.Click += async (_, _) =>
        {
            try
            {
                await seen().ConfigureAwait(true);
            }
#pragma warning disable CA1031 // Shown as a toast; the list stays.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Context.Ui.ShowError(ex);
            }
        };
        System.Windows.Controls.DockPanel.SetDock(button, System.Windows.Controls.Dock.Right);
        panel.Children.Add(button);
        var lines = new System.Windows.Controls.StackPanel();
        var head = new System.Windows.Controls.TextBlock { TextWrapping = TextWrapping.Wrap };
        head.SetResourceReference(StyleProperty, "Text.Strong");
        BidiText.SetText(head, title);
        lines.Children.Add(head);
        var body = new System.Windows.Controls.TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
        body.SetResourceReference(StyleProperty, "Text.Body");
        body.Text = BidiText.FixNumbers(text, language);
        lines.Children.Add(body);
        var origin = new System.Windows.Controls.TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
        origin.SetResourceReference(StyleProperty, "Text.Caption");
        origin.Text = BidiText.FixNumbers(AlertMessages.Origin(alert, language), language);
        lines.Children.Add(origin);
        panel.Children.Add(lines);
        card.Child = panel;
        return card;
    }

    private async void OnAlertsClick(object sender, RoutedEventArgs e) => await ShowAlertsAsync().ConfigureAwait(true);

    private void OnSyncChanged(SyncChangedEvent change) => RefreshSoon();

    private async Task RefreshAsync()
    {
        if (loading || !IsLoaded)
        {
            return;
        }

        loading = true;
        try
        {
            await LoadAsync(animate: false, CancellationToken.None).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // A failed background refresh keeps the last numbers; the header shows the connection state.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
        finally
        {
            loading = false;
        }
    }

    private void Show(bool animate)
    {
        if (dashboard is not { } d)
        {
            return;
        }

        var language = Context.Language;

        // Tiles: today's orders, the money in the boxes, the items to buy or bake, who is in, and today's sales.
        OrdersValue.Value = orders.Count;
        var byHour = orders.GroupBy(o => o.At.ToLocalTime().Hour).Select(g => new HourCount(g.Key, g.Count())).ToList();
        var peak = byHour.OrderByDescending(h => h.Count).ThenBy(h => h.Hour).FirstOrDefault();
        OrdersSub.Text = peak is null ? DashboardText.NoOrdersYet.For(language) : DashboardText.BusiestHour.Format(language, HourText(peak.Hour));

        // The boxes hold two currencies: the shop's own large, the other below it.
        var inBoxes = boxes.Aggregate(CurrencyAmounts.Zero, (sum, box) => sum.Plus(box.Balance));
        var second = d.Currency == Currency.Syp ? Currency.Usd : Currency.Syp;
        BoxesValue.Currency = d.Currency;
        BoxesValue.Amount = inBoxes.In(d.Currency);
        BoxesSub.Text = BidiText.FixNumbers(
            DashboardText.BoxesLine.Format(language, Money.Format(second, inBoxes.In(second), language), NumberText.Format(boxes.Count)), language);
        LowValue.Value = d.LowStock.Count;
        LowSub.Text = (d.LowStock.Count == 0 ? DashboardText.StockOk : DashboardText.BelowMinimum).For(language);
        var board = AttendanceLogic.Today(staffDays ?? [], [], d.Date);
        PresentValue.Value = board.InNow.Count;
        PresentSub.Text = board.NotArrived.Count == 0
            ? DashboardText.AllIn.For(language)
            : DashboardText.NotYetIn.Format(language, NumberText.Format(board.NotArrived.Count));
        if (ShopParts.ShowsGym)
        {
            UnpaidVisits.Show(Context, d.AttendingUnpaid);
        }

        // Money in the shop's input currency (the server converts sales recorded before a currency change).
        RevenueValue.Currency = d.Currency;
        RevenueValue.Amount = d.RevenueCafeteria;
        RevenueSyp.Amount = d.RevenueCafeteria;
        RevenueSub.Text = orders.Count == 0
            ? DashboardText.NoOrdersYet.For(language)
            : DashboardText.AverageOrder.Format(language, Money.Format(d.Currency, CurrencyRules.Round(d.RevenueCafeteria / orders.Count, d.Currency), language));
        GlowChangedTiles((orders.Count, inBoxes.In(d.Currency), d.LowStock.Count, board.InNow.Count, d.RevenueCafeteria), animate);

        ShowDaily(d.Currency, language, animate);
        ShowHours(byHour, peak, language, animate);
        ShowMonth(d.Currency, language, animate);
        ShowStaff(d.Date, language, animate);

        // The cash boxes and what each one holds
        BoxesCount.Text = boxes.Count == 0 ? "" : DashboardText.BoxCount.Format(language, NumberText.Format(boxes.Count));
        BoxesGrid.ItemsSource = boxes.Select(b => new BoxRow(
            HrFormat.Name(b.NameEn, b.NameAr, language),
            b.OpenShiftStaff ?? b.HolderName ?? AdminText.Dash.For(language),
            Money.Format(Currency.Usd, b.Balance.Usd, language),
            Money.Format(Currency.Syp, b.Balance.Syp, language))).ToList();
        BoxesGrid.Visibility = boxes.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        BoxesEmpty.Visibility = boxes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        // Low stock
        var low = d.LowStock.OrderBy(l => l.MinStock == 0 ? 1 : (double)(l.Stock / l.MinStock)).ThenBy(l => l.NameEn, StringComparer.OrdinalIgnoreCase)
            .Select(l => new LowRow(
                language == AppLanguage.Arabic ? l.NameAr : l.NameEn,
                DashboardText.LeftOfMin.Format(language, NumberText.Format(l.Stock), NumberText.Format(l.MinStock)),
                ShareRow.Part(l.Stock, Math.Max(1, l.MinStock)),
                ShareRow.Part(Math.Max(0, l.MinStock - l.Stock), Math.Max(1, l.MinStock)),
                l.Stock == 0 ? ThemeBrush("Brush.Bad") : ThemeBrush("Brush.Warning"),
                l.Stock == 0 ? ThemeBrush("Brush.BadSoft") : ThemeBrush("Brush.WarningSoft")))
            .ToList();
        LowList.ItemsSource = low;
        LowCount.Text = low.Count == 0 ? "" : DashboardText.LowItems.Format(language, NumberText.Format(low.Count));
        LowEmpty.Visibility = low.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        ShowNotEntered(d.LowStock.Where(l => l.NotEntered > 0).ToList(), language);
        ShowBackupBanner(language);
        ShowAlertsBanner(language);
    }

    /// <summary>Deniz: items below zero, until their goods are entered or counted.</summary>
    private void ShowNotEntered(List<StockLevelDto> items, AppLanguage language)
    {
        NotEnteredBanner.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        NotEnteredTitle.Text = BidiText.FixNumbers(UnrecordedText.BelowZero.Format(language, NumberText.Format(items.Count)), language);
        BidiText.SetText(NotEnteredText, string.Join(" · ", items.OrderByDescending(l => l.NotEntered).Take(4)
            .Select(l => HrFormat.Name(l.NameEn, l.NameAr, language) + " (" + NumberText.Format(l.NotEntered) + ")")));
        NotEnteredHint.Text = UnrecordedText.BelowZeroHint.For(language);
    }

    /// <summary>On show the numbers count up from 0; on a live refresh a tile whose number changed glows for a moment.</summary>
    private void GlowChangedTiles((int Orders, decimal Boxes, int Low, int Present, decimal Sales) now, bool animate)
    {
        if (animate)
        {
            foreach (var number in new[] { OrdersValue, LowValue, PresentValue })
            {
                number.Replay();
            }

            BoxesValue.Replay();
            RevenueValue.Replay();
        }
        else if (shownKpis is { } before)
        {
            Glow(OrdersGlow, before.Orders != now.Orders);
            Glow(BoxesGlow, before.Boxes != now.Boxes);
            Glow(LowGlow, before.Low != now.Low);
            Glow(PresentGlow, before.Present != now.Present);
            Glow(RevenueGlow, before.Sales != now.Sales);
        }

        shownKpis = now;

        static void Glow(UIElement glow, bool changed)
        {
            if (changed)
            {
                Motion.Flash(glow, 0.9, 120, 800);
            }
        }
    }

    /// <summary>The daily revenue of the last 30 days: the gold line, average and best day, today's bubble.</summary>
    private void ShowDaily(Currency currency, AppLanguage language, bool animate)
    {
        if (daily.Count == 0)
        {
            return;
        }

        var today = daily[^1];
        RevenueChart.SetData(daily, currency, language, DashboardText.TodayBubble.Format(language, Money.Format(currency, today.Total, language)));
        DailySub.Text = (currency == Currency.Syp ? DashboardText.DailySubSyp : DashboardText.DailySubUsd)
            .Format(language, DayMonth(daily[0].Date, language), DateText.ShortDate(today.Date, language));
        AverageText.Text = Money.Format(currency, DashboardSeries.Average(daily), language);
        BestText.Text = DashboardSeries.Best(daily) is { } best ? Money.Format(currency, best.Total, language) : AdminText.Dash.For(language);
        if (animate)
        {
            RevenueChart.Animate(450);
        }
    }

    /// <summary>Orders by hour: the bars, the busiest hour and the day's total.</summary>
    private void ShowHours(IReadOnlyList<HourCount> byHour, HourCount? peak, AppLanguage language, bool animate)
    {
        HourBars.SetData(DashboardSeries.Hours(byHour));
        PeakText.Text = peak is null
            ? DashboardText.NoOrdersYet.For(language)
            : DashboardText.Peak.Format(language, HourText(peak.Hour), NumberText.Format(peak.Count));
        HoursTotal.Value = orders.Count;
        if (animate)
        {
            HourBars.Animate(600);
            HoursTotal.Replay();
        }
    }

    /// <summary>This month: the gold total and its three parts, each with a bar for its share of the largest part.</summary>
    private void ShowMonth(Currency currency, AppLanguage language, bool animate)
    {
        if (month is not { } m)
        {
            return;
        }

        MonthRange.Text = DashboardText.MonthRange.Format(language, DateText.ShortDate(m.From, language), DateText.ShortDate(m.To, language));
        var total = m.Total;
        var largest = Math.Max(m.Paid, Math.Max(m.OnAccount, m.Refunds));
        MonthTotal.Currency = currency;
        MonthTotal.Amount = total;
        MonthSyp.Amount = total;
        var parts = new (Gym.UI.Controls.MoneyText Amount, decimal Value, System.Windows.Controls.ColumnDefinition Share, System.Windows.Controls.ColumnDefinition Remainder, UIElement Bar)[]
        {
            (MonthPaid, m.Paid, PaidShare, PaidRest, PaidBar),
            (MonthOnAccount, m.OnAccount, OnAccountShare, OnAccountRest, OnAccountBar),
            (MonthRefunds, m.Refunds, RefundsShare, RefundsRest, RefundsBar),
        };
        for (var i = 0; i < parts.Length; i++)
        {
            var (amount, value, share, rest, bar) = parts[i];
            amount.Currency = currency;
            amount.Amount = value;
            share.Width = ShareRow.Part(value, largest);
            rest.Width = ShareRow.Part(Math.Max(0, largest - value), largest);
            if (animate)
            {
                amount.Replay();
                GrowBar(bar, 900 + (i * 90));
            }
        }

        if (animate)
        {
            MonthTotal.Replay();
        }
    }

    /// <summary>A share bar grows from the start side (scale, not layout), 700 ms.</summary>
    private static void GrowBar(UIElement bar, double delayMs)
    {
        var scale = Motion.Parts(bar).Scale;
        scale.ScaleX = 1;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Motion.IsReduced ? null : Motion.Tween(0, 1, delayMs, 700, Motion.OutSoft));
    }

    /// <summary>
    /// The staff in now (punched in, not out), newest arrival first. The list changes in place: a new arrival slides in
    /// at the top (the panel moves the others down) with an aqua light that fades; someone who left goes.
    /// </summary>
    private void ShowStaff(DateOnly today, AppLanguage language, bool animate)
    {
        IReadOnlyList<AttendanceDayDto> inNow = staffDays is null ? [] : AttendanceLogic.Today(staffDays, [], today).InNow;
        var now = DateTime.UtcNow;
        var target = inNow
            .Select(day => (Day: day, In: day.Punches.LastOrDefault(p => p.Direction == PunchDirection.In)?.At ?? day.FirstIn ?? now))
            .OrderByDescending(x => x.In)
            .ThenBy(x => x.Day.StaffName, StringComparer.CurrentCulture)
            .ToList();
        var ids = target.Select(t => t.Day.StaffId).ToHashSet();
        for (var i = staffRows.Count - 1; i >= 0; i--)
        {
            if (!ids.Contains(staffRows[i].StaffId))
            {
                staffRows.RemoveAt(i);
            }
        }

        var fresh = !animate && staffRows.Count > 0;
        for (var i = 0; i < target.Count; i++)
        {
            var (day, at) = target[i];
            var index = IndexOfStaff(day.StaffId);
            StaffRow row;
            if (index < 0)
            {
                row = new StaffRow(day.StaffId) { IsNew = fresh };
                staffRows.Insert(i, row);
            }
            else
            {
                if (index != i)
                {
                    staffRows.Move(index, i);
                }

                row = staffRows[i];
            }

            Fill(row, day, at, now, language);
        }

        StaffCount.Value = target.Count;
        StaffEmpty.Visibility = target.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (animate)
        {
            StaffCount.Replay();
        }
        else if (fresh && target.Count > 0)
        {
            Motion.Bump(StaffChip, 1.06, 120, 500);
        }
    }

    private int IndexOfStaff(int staffId)
    {
        for (var i = 0; i < staffRows.Count; i++)
        {
            if (staffRows[i].StaffId == staffId)
            {
                return i;
            }
        }

        return -1;
    }

    private void Fill(StaffRow row, AttendanceDayDto day, DateTime lastIn, DateTime now, AppLanguage language)
    {
        var time = HrFormat.LocalTime(lastIn);
        var job = JobOf(day.StaffId, language);
        row.Name = day.StaffName;
        row.NameDirection = BidiText.HasRtl(day.StaffName) ? language.ToFlowDirection() : FlowDirection.LeftToRight;
        row.Initial = day.StaffName.Trim().Length > 0 ? day.StaffName.Trim()[..1] : "?";
        row.AvatarTone = Math.Abs(day.StaffId) % 4;
        row.Detail = BidiText.FixNumbers(
            job.Length > 0 ? DashboardText.StaffDetail.Format(language, job, time) : DashboardText.StaffSince.Format(language, time), language);
        if ((now - lastIn).TotalMinutes is >= 0 and <= 10)
        {
            row.Tone = PillTone.Info;
            row.Pill = DashboardText.ArrivedNow.For(language);
        }
        else if (day.LateMinutes > 0)
        {
            row.Tone = PillTone.Warning;
            row.Pill = BidiText.FixNumbers(HrText.IssueLate.Format(language, HrFormat.Minutes(day.LateMinutes, language)), language);
        }
        else
        {
            row.Tone = PillTone.Good;
            row.Pill = DashboardText.OnTime.For(language);
        }
    }

    /// <summary>His position's name, or his staff type when he has none.</summary>
    private string JobOf(int staffId, AppLanguage language)
    {
        if (!staff.TryGetValue(staffId, out var member))
        {
            return "";
        }

        if (member.PositionId is { } id && positions.TryGetValue(id, out var position))
        {
            return language == AppLanguage.Arabic ? position.NameAr : position.NameEn;
        }

        return StaffPage.JobName(member.Type).For(language);
    }

    /// <summary>A new arrival's row lights up and fades (2.6 s).</summary>
    private void OnStaffRowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: StaffRow { IsNew: true } row } light)
        {
            row.IsNew = false;
            Motion.Flash(light, 1, 140, 2600, 200);
        }
    }

    private void ShowBackupBanner(AppLanguage language)
    {
        if (backup is not { Warning: not BackupWarning.None } status)
        {
            BackupBanner.Visibility = Visibility.Collapsed;
            return;
        }

        var bad = status.Warning == BackupWarning.LastFailed;
        BackupBanner.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, bad ? "Brush.BadSoft" : "Brush.WarningSoft");
        BackupBanner.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty, bad ? "Brush.BadLine" : "Brush.WarningLine");
        BackupBannerIcon.SetResourceReference(Icon.ForegroundProperty, bad ? "Brush.Bad" : "Brush.Warning");
        BackupBannerTitle.Text = (status.Warning switch
        {
            BackupWarning.LastFailed => DashboardText.BackupFailedTitle,
            BackupWarning.TooOld => DashboardText.BackupTooOldTitle,
            _ => DashboardText.BackupNeverTitle,
        }).For(language);
        var reason = status.Warning == BackupWarning.LastFailed && AdminErrors.ForCode(status.LastRun?.ErrorCode) is { } why ? why.For(language) + " " : "";
        BackupBannerText.Text = status.LastSuccess is { } good
            ? reason + DashboardText.BackupLastGood.Format(language, DateText.DateAndTime(good.FinishedAt, language))
            : reason + DashboardText.BackupNeverText.For(language);
        BackupBanner.Visibility = Visibility.Visible;
    }

    private void Subscribe(bool on)
    {
        var live = Context.Live;
        if (on)
        {
            live.SaleCompleted += OnSale;
            live.StockChanged += OnStock;
            live.ProductChanged += OnProduct;
            live.SettingsChanged += OnSettings;
            live.SyncChanged += OnSyncChanged;
            live.StaffPunched += OnStaffPunched;
        }
        else
        {
            live.SaleCompleted -= OnSale;
            live.StockChanged -= OnStock;
            live.ProductChanged -= OnProduct;
            live.SettingsChanged -= OnSettings;
            live.SyncChanged -= OnSyncChanged;
            live.StaffPunched -= OnStaffPunched;
        }
    }

    private void OnSale(SaleCompletedEvent e) => RefreshSoon();

    private void OnStock(StockChangedEvent e) => RefreshSoon();

    private void OnProduct(ProductChangedEvent e) => RefreshSoon();

    private void OnSettings(SettingsDto e) => RefreshSoon();

    private void OnStaffPunched(PunchDto e) => RefreshSoon();

    // Live events come on a background thread; several in a row give one refresh.
    private void RefreshSoon() => Dispatcher.InvokeAsync(() =>
    {
        refreshSoon.Stop();
        refreshSoon.Start();
    });

    private static string HourText(int hour) => hour.ToString("00", CultureInfo.InvariantCulture) + ":00";

    /// <summary>"6 Nov" or "6 تشرين الثاني" (without the year).</summary>
    private static string DayMonth(DateOnly date, AppLanguage language)
    {
        var text = DateText.ShortDate(date, language);
        var space = text.LastIndexOf(' ');
        return space > 0 ? text[..space] : text;
    }

    private static Brush ThemeBrush(string key) => Application.Current?.TryFindResource(key) as Brush ?? Brushes.Transparent;

    /// <summary>A bar share.</summary>
    public static class ShareRow
    {
        /// <summary>The bar share; a total of 0 shows empty bars.</summary>
        public static GridLength Part(decimal part, decimal total) =>
            new(total <= 0 ? 0 : Math.Max(0, (double)(part / total)), GridUnitType.Star);
    }

    /// <summary>One person in the staff-in-now list (changes in place on a live refresh).</summary>
    public sealed class StaffRow(int staffId) : System.ComponentModel.INotifyPropertyChanged
    {
        private string name = "";
        private FlowDirection nameDirection;
        private string initial = "";
        private int avatarTone;
        private string detail = "";
        private string pill = "";
        private PillTone tone;

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        public int StaffId { get; } = staffId;

        /// <summary>Arrived on a live refresh: the row lights up once when it appears.</summary>
        public bool IsNew { get; set; }

        public string Name { get => name; set => Set(ref name, value); }

        public FlowDirection NameDirection { get => nameDirection; set => Set(ref nameDirection, value); }

        public string Initial { get => initial; set => Set(ref initial, value); }

        /// <summary>0 aqua, 1 green, 2 gold, 3 amber: the colour of the round initial.</summary>
        public int AvatarTone { get => avatarTone; set => Set(ref avatarTone, value); }

        public string Detail { get => detail; set => Set(ref detail, value); }

        public string Pill { get => pill; set => Set(ref pill, value); }

        public PillTone Tone { get => tone; set => Set(ref tone, value); }

        private void Set<T>(ref T slot, T value, [System.Runtime.CompilerServices.CallerMemberName] string property = "")
        {
            if (!EqualityComparer<T>.Default.Equals(slot, value))
            {
                slot = value;
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(property));
            }
        }
    }

    public sealed record BoxRow(string Name, string Holder, string Usd, string Syp);

    public sealed record LowRow(string Name, string Detail, GridLength Share, GridLength Rest, Brush Brush, Brush SoftBrush);
}
