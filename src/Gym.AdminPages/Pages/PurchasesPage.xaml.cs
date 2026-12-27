using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Gym.Admin.Controls;
using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Controls;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>Accounting > Purchase bills.</summary>
public partial class PurchasesPage : PageView
{
    private IReadOnlyList<PurchaseSummaryDto> bills = [];
    private IReadOnlyList<SupplierDto> suppliers = [];
    private IReadOnlyList<WarehouseDto> warehouses = [];
    private int? supplierId;
    private bool updating;
    private int version;

    public PurchasesPage(PageContext context)
        : base(context)
    {
        InitializeComponent();
    }

    public override async Task OnShownAsync(CancellationToken cancellationToken)
    {
        suppliers = await Context.Api.GetSuppliersAsync(includeInactive: true, ct: cancellationToken).ConfigureAwait(true);
        warehouses = await Context.Api.GetWarehousesAsync(includeInactive: true, ct: cancellationToken).ConfigureAwait(true);
        FillSuppliers();
        await LoadAsync(cancellationToken).ConfigureAwait(true);
    }

    public override void OnLanguageChanged()
    {
        FillSuppliers();
        Render();
    }

    internal void NewForSmoke() => _ = PurchaseDialog.NewBillAsync(this, fill: true);

    internal void ReturnForSmoke() => _ = ReturnOfFirstAsync();

    /// <summary>Smoke screenshots: the bill paid in parts, with its payments.</summary>
    internal void OpenForSmoke()
    {
        if (bills.FirstOrDefault(b => b.Paid > 0 && b.Remaining > 0) is { } bill)
        {
            _ = PurchaseDialog.OpenAsync(this, bill.Id);
        }
    }

    internal Task ShowUnpaidForSmokeAsync()
    {
        UnpaidCheck.IsChecked = true;
        Period.IsEnabled = false;
        return LoadAsync(CancellationToken.None);
    }

    private async Task ReturnOfFirstAsync()
    {
        if (bills.FirstOrDefault(b => b.Kind == PurchaseKind.Bill && b.Cancelled is null) is { } bill)
        {
            await PurchaseDialog.ReturnAsync(this, await Context.Api.GetPurchaseAsync(bill.Id).ConfigureAwait(true), fill: true).ConfigureAwait(true);
        }
    }

    private void FillSuppliers()
    {
        updating = true;
        var choices = suppliers.OrderBy(s => s.Name, StringComparer.CurrentCulture).Select(s => new Choice(s.Id, s.Name))
            .Prepend(new Choice(null, PurchasesText.AllSuppliers.For(Context.Language))).ToList();
        SupplierFilter.ItemsSource = choices;
        SupplierFilter.SelectedItem = choices.FirstOrDefault(c => Equals(c.Value, supplierId)) ?? choices[0];
        updating = false;
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        var mine = ++version;
        var unpaid = UnpaidCheck.IsChecked == true;
        var result = await Context.Api.GetPurchasesAsync(unpaid ? null : Period.From, unpaid ? null : Period.To, supplierId, unpaid, cancellationToken).ConfigureAwait(true);
        if (mine != version)
        {
            return; // a newer request is on its way
        }

        bills = result;
        Render();
    }

    private async Task RunAsync(Func<Task> work)
    {
        try
        {
            await work().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Any failure is shown as a toast; the page stays usable.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Context.Ui.ShowError(ex);
        }
    }

    private Task ReloadAsync() => RunAsync(() => LoadAsync(CancellationToken.None));

    private void Render()
    {
        var language = Context.Language;
        var (total, left) = PurchaseLists.Totals(bills);
        TotalText.Text = PurchasesText.TotalBills.Format(language, AccountingFormat.Pair(total, language));
        LeftText.Text = PurchasesText.TotalLeft.Format(language, AccountingFormat.Pair(left, language));
        var rows = bills.Select(b => ToRow(b, language)).ToList();
        BillsGrid.ItemsSource = rows;
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private BillRow ToRow(PurchaseSummaryDto bill, AppLanguage language)
    {
        var isReturn = bill.Kind == PurchaseKind.Return;
        var number = (isReturn ? PurchasesText.ReturnNumber : PurchasesText.BillNumber).Format(language, bill.Number);
        var (tone, state) = PurchaseLists.State(bill);
        return new BillRow(
            bill.Id,
            bill.SupplierName,
            string.IsNullOrWhiteSpace(bill.SupplierBillNo)
                ? number
                : AccountingUiText.Joined.Format(language, number, PurchasesText.SupplierNo.Format(language, BidiText.Ltr(bill.SupplierBillNo))),
            warehouses.FirstOrDefault(w => w.Id == bill.WarehouseId) is { } w ? HrFormat.Name(w.NameEn, w.NameAr, language) : AdminText.Dash.For(language),
            DateText.ShortDate(bill.Date, language),
            Money.Format(bill.Currency, isReturn ? -bill.Total : bill.Total, language),
            ItemsText.ItemCount.Format(language, NumberText.Format((long)bill.Lines)),
            state.For(language),
            tone,
            bill.Remaining == 0 ? "" : PurchasesText.Left.Format(language, Money.Format(bill.Currency, bill.Remaining, language)));
    }

    private async Task OpenAsync(BillRow row)
    {
        if (await PurchaseDialog.OpenAsync(this, row.Id).ConfigureAwait(true))
        {
            await ReloadAsync().ConfigureAwait(true);
        }
    }

    private async void OnSupplierChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!updating)
        {
            supplierId = FinanceUi.SelectedId(SupplierFilter);
            await ReloadAsync().ConfigureAwait(true);
        }
    }

    private async void OnUnpaidClick(object sender, RoutedEventArgs e)
    {
        Period.IsEnabled = UnpaidCheck.IsChecked != true;
        await ReloadAsync().ConfigureAwait(true);
    }

    private async void OnPeriodChanged(object? sender, EventArgs e) => await ReloadAsync().ConfigureAwait(true);

    private async void OnNewClick(object sender, RoutedEventArgs e)
    {
        if (await PurchaseDialog.NewBillAsync(this).ConfigureAwait(true))
        {
            await ReloadAsync().ConfigureAwait(true);
        }
    }

    private async void OnReturnClick(object sender, RoutedEventArgs e)
    {
        if (await PurchaseDialog.ReturnAsync(this, null).ConfigureAwait(true) is not null)
        {
            await ReloadAsync().ConfigureAwait(true);
        }
    }

    private async void OnOpenClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: BillRow row })
        {
            await OpenAsync(row).ConfigureAwait(true);
        }
    }

    private async void OnGridDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (BillsGrid.SelectedItem is BillRow row)
        {
            await OpenAsync(row).ConfigureAwait(true);
        }
    }

    private async void OnReportClick(object sender, RoutedEventArgs e) =>
        await RunAsync(async () => FinanceOutput.PrintReport(this, Context, await ReportAsync().ConfigureAwait(true))).ConfigureAwait(true);

    private async void OnExportClick(object sender, RoutedEventArgs e) =>
        await RunAsync(async () => await FinanceOutput.SaveCsvAsync(this, Context, await ReportAsync().ConfigureAwait(true)).ConfigureAwait(true)).ConfigureAwait(true);

    /// <summary>The purchases of the period by supplier, section and item.</summary>
    private async Task<ReportDocument> ReportAsync() =>
        AccountingTables.Purchases(await Context.Api.GetPurchasesReportAsync(Period.From, Period.To).ConfigureAwait(true), Context.Language);

    public sealed record BillRow(
        int Id, string Supplier, string Number, string Place, string Date, string Total, string Kind, string State, PillTone Tone, string Left)
    {
        public Visibility LeftVisibility => Left.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }
}
