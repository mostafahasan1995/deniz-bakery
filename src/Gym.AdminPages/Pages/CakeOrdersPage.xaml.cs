using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Gym.Admin.Controls;
using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>Cake orders: today, coming, late and finished; take one, mark it ready, deliver it with the rest paid, or cancel it.</summary>
public partial class CakeOrdersPage : PageView
{
    public const string Id = "cake-orders";

    private readonly bool ready;
    private IReadOnlyList<CakeOrderDto> open = [];
    private IReadOnlyList<CakeOrderDto> closed = [];
    private CakeOrderTab tab = CakeOrderTab.Today;
    private int? chosen;
    private bool filling;
    private int version;

    public CakeOrdersPage(PageContext context)
        : base(context)
    {
        InitializeComponent();
        Period.Show(ReportPreset.ThisMonth);
        ready = true;
    }

    private CakeOrderDto? Selected => (OrdersGrid.SelectedItem as CakeOrderRow)?.Order;

    public override Task OnShownAsync(CancellationToken cancellationToken) => LoadAsync(cancellationToken);

    public override void OnLanguageChanged() => Render();

    /// <summary>Smoke screenshots: a tab.</summary>
    public void ShowTabForSmoke(CakeOrderTab wanted) => ButtonOf(wanted).IsChecked = true;

    /// <summary>Smoke screenshots: the form of a new order, filled in.</summary>
    public Task NewForSmoke() => EditAsync(null, sample: true);

    /// <summary>Smoke screenshots: the delivery, or the cancelling, of the first order with a deposit.</summary>
    public Task ActForSmoke(bool cancel)
    {
        var order = open.First(o => o.Deposit > 0);
        return cancel ? CancelAsync(order, "الزبون ألغى المناسبة") : DeliverAsync(order);
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        var mine = ++version;
        var isClosed = tab == CakeOrderTab.Closed;
        var orders = await Context.Api.GetCakeOrdersAsync(ct: ct).ConfigureAwait(true);
        var finished = isClosed ? await Context.Api.GetCakeOrdersAsync(true, Period.From, Period.To, ct).ConfigureAwait(true) : closed;
        if (mine == version)
        {
            (open, closed) = (orders, finished);
            Render();
        }
    }

    private void Render()
    {
        var language = Context.Language;
        var now = DateTime.UtcNow;
        TodayButton.Content = Count(CakeOrdersText.Today, CakeOrderTab.Today);
        ComingButton.Content = Count(CakeOrdersText.Coming, CakeOrderTab.Coming);
        LateButton.Content = Count(CakeOrdersText.Late, CakeOrderTab.Late);
        Period.Visibility = tab == CakeOrderTab.Closed ? Visibility.Visible : Visibility.Collapsed;
        var rows = (tab == CakeOrderTab.Closed ? closed : CakeOrderLists.Of(tab, open, now)).Select(o => CakeOrderLists.Row(o, language, now)).ToList();
        filling = true;
        OrdersGrid.ItemsSource = rows;
        OrdersGrid.SelectedItem = rows.FirstOrDefault(r => r.Order.Id == chosen) ?? rows.FirstOrDefault();
        filling = false;
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RenderDetails();

        string Count(LocalText text, CakeOrderTab of) => text.Format(language, CakeOrderLists.Of(of, open, now).Count);
    }

    private void RenderDetails()
    {
        var language = Context.Language;
        DetailsPanel.Children.Clear();
        ActionPanel.Children.Clear();
        if (Selected is not { } order)
        {
            DetailsPanel.Children.Add(Forms.Note(CakeOrdersText.Choose.For(language)));
            return;
        }

        var row = CakeOrderLists.Row(order, language, DateTime.UtcNow);
        Line(CakeOrdersText.Order.Format(language, row.Number), "Text.H2", 0);
        Pair(CakeOrdersText.Due, DateText.DateAndTime(order.DueAt, language));
        Pair(CakeOrdersText.Customer, row.Customer);
        Pair(CakeOrdersText.Phone, row.Phone, leftToRight: true);
        Pair(CakeOrdersText.Cake, CakeOrderLists.Cake(order, language));
        Pair(CakeOrdersText.People, order.OptionName?.Any(char.IsAsciiDigit) == true ? null : order.People?.ToString(CultureInfo.InvariantCulture)); // "6 people" is the size already
        Pair(CakeOrdersText.OnCake, order.CakeText);
        Pair(CakeOrdersText.Note, order.Note);
        Pair(CakeOrdersText.Price, row.Price);
        Pair(CakeOrdersText.Deposit, order.Deposit > 0 ? Money.Format(order.PriceCurrency, order.Deposit, language) : null);
        if (order.IsOpen)
        {
            Pair(CakeOrdersText.Rest, row.Rest);
        }
        else if (order.State == CakeOrderState.Cancelled)
        {
            Pair(CakeOrdersText.Reason, order.CancelReason);
            if (order.Deposit > 0)
            {
                Line((order.DepositKept ? CakeOrdersText.Kept : CakeOrdersText.GivenBack).For(language), "Text.Strong", 8);
            }
        }

        Line(CakeOrdersText.TakenBy.Format(language, order.CreatedBy, DateText.DateAndTime(order.CreatedAt, language)), "Text.Caption", 10);
        if (order.ClosedAt is { } at)
        {
            Line(CakeOrdersText.ClosedBy.Format(language, order.ClosedBy ?? "", DateText.DateAndTime(at, language)), "Text.Caption", 2);
        }

        if (order.IsOpen)
        {
            Act(CakeOrdersText.Deliver, UiIcons.Cash, "Button.Primary", () => DeliverAsync(order));
            var ready = AccountingUi.Button(
                order.State == CakeOrderState.Ready ? CakeOrdersText.SetNotReady : CakeOrdersText.SetReady, UiIcons.Check, "Button.Secondary",
                () => ChangeAsync(() => Context.Api.SetCakeOrderReadyAsync(order.Id, order.State != CakeOrderState.Ready)));
            var edit = AccountingUi.Button(CommonText.Edit, UiIcons.Settings, "Button.Secondary", () => EditAsync(order));
            ready.Padding = edit.Padding = new Thickness(6, 0, 6, 0); // side by side in the narrow panel
            var both = Forms.Columns(ready, edit);
            both.Margin = new Thickness(0, 8, 0, 0);
            ActionPanel.Children.Add(both);
            if (AccountingUi.Allows(this, PermissionNames.CafeteriaOrdersCancel))
            {
                Act(CakeOrdersText.Cancel, UiIcons.Close, "Button.Ghost", () => CancelAsync(order));
            }
        }
        else if (order.SaleId is { } saleId && AccountingUi.Allows(this, PermissionNames.CafeteriaSell, PermissionNames.CafeteriaAllSales))
        {
            Act(CakeOrdersText.Receipt, UiIcons.Receipt, "Button.Secondary", () => SaleReceiptDialog.OpenAsync(this, saleId));
        }

        void Line(string text, string style, double top)
        {
            var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None, Margin = new Thickness(0, top, 0, 0) };
            block.SetResourceReference(StyleProperty, style);
            DetailsPanel.Children.Add(block);
        }

        void Pair(LocalText label, string? value, bool leftToRight = false)
        {
            if (string.IsNullOrEmpty(value))
            {
                return;
            }

            var line = new DockPanel { Margin = new Thickness(0, 5, 0, 0) };
            var name = Forms.Note(label.For(language));
            name.Margin = new Thickness(0, 2, 10, 0);
            var text = new TextBlock { Text = value, FontSize = 14, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None, TextAlignment = TextAlignment.Right };
            text.SetResourceReference(StyleProperty, "Text.Strong");
            if (leftToRight)
            {
                text.FlowDirection = FlowDirection.LeftToRight;
                text.TextAlignment = language == AppLanguage.Arabic ? TextAlignment.Left : TextAlignment.Right;
            }

            DockPanel.SetDock(name, Dock.Left);
            line.Children.Add(name);
            line.Children.Add(text);
            DetailsPanel.Children.Add(line);
        }

        void Act(LocalText text, System.Windows.Media.Geometry icon, string style, Func<Task> run)
        {
            var button = AccountingUi.Button(text, icon, style, run);
            button.Margin = new Thickness(0, 8, 0, 0);
            ActionPanel.Children.Add(button);
        }
    }

    private async Task EditAsync(CakeOrderDto? order, bool sample = false)
    {
        if (await CakeOrderDialog.ShowAsync(this, order, sample).ConfigureAwait(true) is { } saved)
        {
            var language = Context.Language;
            Context.Ui.Toast(CakeOrdersText.Saved.Format(language, saved.Number, Money.Format(saved.PriceCurrency, Math.Max(0, saved.Rest), language)));
            await ShowAsync(saved).ConfigureAwait(true);
        }
    }

    private async Task DeliverAsync(CakeOrderDto order)
    {
        if (await CakeOrderDialog.DeliverAsync(this, order).ConfigureAwait(true) is { } done)
        {
            Context.Ui.Toast(CakeOrdersText.DeliveredToast.Format(Context.Language, done.Number));
            await LoadSafeAsync().ConfigureAwait(true);
        }
    }

    private async Task CancelAsync(CakeOrderDto order, string? sampleReason = null)
    {
        if (await CakeOrderDialog.CancelAsync(this, order, sampleReason).ConfigureAwait(true) is { } done)
        {
            Context.Ui.Toast(CakeOrdersText.CancelledToast.Format(Context.Language, done.Number));
            await LoadSafeAsync().ConfigureAwait(true);
        }
    }

    private async Task ChangeAsync(Func<Task<CakeOrderDto>> change)
    {
        await AccountingUi.TryAsync(this, change).ConfigureAwait(true);
        await LoadSafeAsync().ConfigureAwait(true);
    }

    /// <summary>Goes to the tab the order is in now.</summary>
    private async Task ShowAsync(CakeOrderDto order)
    {
        chosen = order.Id;
        var now = DateTime.UtcNow;
        var wanted = new[] { tab, CakeOrderTab.Today, CakeOrderTab.Coming, CakeOrderTab.Late }.First(t => t != CakeOrderTab.Closed && CakeOrderLists.Of(t, [order], now).Count > 0);
        if (wanted == tab)
        {
            await LoadSafeAsync().ConfigureAwait(true);
        }
        else
        {
            ButtonOf(wanted).IsChecked = true;
        }
    }

    private RadioButton ButtonOf(CakeOrderTab wanted) => wanted switch
    {
        CakeOrderTab.Coming => ComingButton,
        CakeOrderTab.Late => LateButton,
        CakeOrderTab.Closed => ClosedButton,
        _ => TodayButton,
    };

    private async Task LoadSafeAsync()
    {
        try
        {
            await LoadAsync(CancellationToken.None).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Any failure is shown as a toast; the page stays usable.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Context.Ui.ShowError(ex);
        }
    }

    private async void OnTabChecked(object sender, RoutedEventArgs e)
    {
        if (ready && sender is FrameworkElement { Tag: string name })
        {
            tab = Enum.Parse<CakeOrderTab>(name);
            Render();
            await LoadSafeAsync().ConfigureAwait(true);
        }
    }

    private async void OnPeriodChanged(object? sender, EventArgs e)
    {
        if (ready)
        {
            await LoadSafeAsync().ConfigureAwait(true);
        }
    }

    private void OnOrderSelected(object sender, SelectionChangedEventArgs e)
    {
        if (ready && !filling)
        {
            chosen = Selected?.Id;
            RenderDetails();
        }
    }

    private async void OnNewClick(object sender, RoutedEventArgs e) => await EditAsync(null).ConfigureAwait(true);
}
