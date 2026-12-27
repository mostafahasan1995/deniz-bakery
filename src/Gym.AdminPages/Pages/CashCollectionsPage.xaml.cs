using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>Accounting > Emptying the boxes (A2, permission <c>accounting.transfers</c>).</summary>
public partial class CashCollectionsPage : PageView
{
    private IReadOnlyList<CashCollectionDto> collections = [];
    private int version;

    public CashCollectionsPage(PageContext context)
        : base(context)
    {
        InitializeComponent();
    }

    public override async Task OnShownAsync(CancellationToken cancellationToken)
    {
        var mine = ++version;
        var result = await Context.Api.GetCashCollectionsAsync(Period.From, Period.To, ct: cancellationToken).ConfigureAwait(true);
        if (mine == version)
        {
            collections = result;
            Render();
        }
    }

    public override void OnLanguageChanged() => Render();

    /// <summary>Smoke screenshots: the form, with a box that is short and one that keeps its change.</summary>
    internal void NewForSmoke() => _ = CollectionDialog.ShowAsync(this, fill: true);

    /// <summary>Smoke screenshots: the official receipt of the newest one (of any day of the last month).</summary>
    internal async Task OpenForSmokeAsync()
    {
        var today = FinanceUi.Today;
        if ((await Context.Api.GetCashCollectionsAsync(today.AddDays(-30), today).ConfigureAwait(true)).FirstOrDefault() is { } newest)
        {
            _ = CollectionDialog.OpenAsync(this, newest);
        }
    }

    private void Render()
    {
        var language = Context.Language;
        var rows = CollectionLists.Rows(collections, language);
        var (taken, difference) = CollectionLists.Totals(collections);
        TakenText.Text = CollectionsText.TotalTaken.Format(language, AccountingFormat.Pair(taken, language));
        DifferenceText.Text = CollectionsText.TotalDifference.Format(language, collections.Any(c => c.Cancelled is null && c.Lines.Any(l => l.WasCounted))
            ? CollectionForm.DifferenceText(difference, language) : CollectionsText.NotCounted.For(language));
        DifferenceText.SetResourceReference(TextBlock.ForegroundProperty, CollectionForm.DifferenceBrush(difference));
        CollectionsGrid.ItemsSource = rows;
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task ReloadAsync()
    {
        try
        {
            await OnShownAsync(CancellationToken.None).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Any failure is shown as a toast; the page stays usable.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Context.Ui.ShowError(ex);
        }
    }

    private async Task OpenAsync(CollectionRow row)
    {
        if (await CollectionDialog.OpenAsync(this, row.Collection).ConfigureAwait(true))
        {
            await ReloadAsync().ConfigureAwait(true);
        }
    }

    private async void OnPeriodChanged(object? sender, EventArgs e) => await ReloadAsync().ConfigureAwait(true);

    private async void OnEmptyClick(object sender, RoutedEventArgs e)
    {
        if (await CollectionDialog.ShowAsync(this).ConfigureAwait(true) is { } saved)
        {
            await ReloadAsync().ConfigureAwait(true);
            if (await CollectionDialog.OpenAsync(this, saved).ConfigureAwait(true)) // the receipt, to print and sign
            {
                await ReloadAsync().ConfigureAwait(true);
            }
        }
    }

    private async void OnOpenClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: CollectionRow row })
        {
            await OpenAsync(row).ConfigureAwait(true);
        }
    }

    private async void OnGridDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (CollectionsGrid.SelectedItem is CollectionRow row)
        {
            await OpenAsync(row).ConfigureAwait(true);
        }
    }
}
