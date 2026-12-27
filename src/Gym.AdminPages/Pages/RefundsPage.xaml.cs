using System.Windows;
using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Shell;
using Gym.UI.Station;

namespace Gym.Admin.Pages;

/// <summary>Accounting > Refunds: a sale to give back, and what was given back in a period.</summary>
public partial class RefundsPage : PageView
{
    private readonly bool ready;
    private IReadOnlyList<SaleSummaryDto> sales = [];
    private IReadOnlyList<RefundDto> refunds = [];
    private IReadOnlyList<CashBoxDto> boxes = [];
    private int version;

    public RefundsPage(PageContext context)
        : base(context)
    {
        InitializeComponent();
        Period.Show(ReportPreset.Today); // a receipt comes back mostly on its own day
        ready = true;
    }

    private bool ShowsSales => SalesTab.IsChecked == true;

    public override Task OnShownAsync(CancellationToken cancellationToken) => LoadAsync(cancellationToken);

    public override void OnLanguageChanged() => Render();

    /// <summary>Smoke screenshots: what was given back this month.</summary>
    internal async Task ShowRefundsForSmokeAsync()
    {
        Period.Show(ReportPreset.ThisMonth);
        RefundsTab.IsChecked = true;
        await LoadAsync(CancellationToken.None).ConfigureAwait(true);
    }

    /// <summary>Smoke screenshots: the refund form of the sale with the most items.</summary>
    internal void RefundForSmoke()
    {
        if (sales.OrderByDescending(s => s.ItemCount).FirstOrDefault(s => !s.IsOnAccount) is { } sale)
        {
            _ = RefundDialog.SaleAsync(this, sale.Id, fill: true);
        }
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        var mine = ++version;
        var showsSales = ShowsSales;
        var newSales = showsSales ? await Context.Api.GetSalesAsync(Period.From, Period.To, null, cancellationToken).ConfigureAwait(true) : [];
        var newRefunds = showsSales ? [] : await Context.Api.GetRefundsAsync(Period.From, Period.To, null, cancellationToken).ConfigureAwait(true);
        if (boxes.Count == 0)
        {
            boxes = await Context.Api.GetCashBoxesAsync(includeInactive: true, ct: cancellationToken).ConfigureAwait(true);
        }

        if (mine != version)
        {
            return; // a newer request is on its way
        }

        sales = newSales;
        refunds = newRefunds;
        Render();
    }

    private async Task ReloadAsync()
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

    private void Render()
    {
        var language = Context.Language;
        var rows = ShowsSales ? RefundLists.Sales(sales, Search.Text, language) : RefundLists.Refunds(refunds, boxes, language);
        ListGrid.ItemsSource = rows;
        ActionColumn.Visibility = ShowsSales ? Visibility.Visible : Visibility.Collapsed;
        Search.Visibility = ShowsSales ? Visibility.Visible : Visibility.Hidden;
        TopText.Text = ShowsSales ? RefundsText.SalesHint.For(language) : RefundsText.Total.Format(language, AccountingFormat.Pair(RefundLists.Total(refunds), language));
        EmptyText.Text = (ShowsSales ? RefundsText.NoSales : RefundsText.NoRefunds).For(language);
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnTabChecked(object sender, RoutedEventArgs e)
    {
        if (ready)
        {
            await ReloadAsync().ConfigureAwait(true);
        }
    }

    private async void OnPeriodChanged(object? sender, EventArgs e) => await ReloadAsync().ConfigureAwait(true);

    private void OnSearchChanged(object? sender, EventArgs e)
    {
        if (ready)
        {
            Render();
        }
    }

    private async void OnRefundClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: RefundListRow { SaleId: { } saleId } } && await RefundDialog.SaleAsync(this, saleId).ConfigureAwait(true))
        {
            await ReloadAsync().ConfigureAwait(true);
        }
    }
}
