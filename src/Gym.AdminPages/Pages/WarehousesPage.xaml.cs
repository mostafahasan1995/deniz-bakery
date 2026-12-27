using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Gym.Admin.Controls;
using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>Accounting > Warehouses: stock per warehouse, transfers, goods used and thrown away.</summary>
public partial class WarehousesPage : PageView
{
    private readonly bool ready;
    private WarehouseStockReportDto? report;
    private IReadOnlyList<StockDocumentDto> documents = [];
    private int version;

    public WarehousesPage(PageContext context)
        : base(context)
    {
        InitializeComponent();
        ready = true;
    }

    private bool ShowsDocuments => DocumentsTab.IsChecked == true;

    public override async Task OnShownAsync(CancellationToken cancellationToken)
    {
        report = await Context.Api.GetWarehouseStockAsync(cancellationToken).ConfigureAwait(true);
        await LoadDocumentsAsync(cancellationToken).ConfigureAwait(true);
    }

    public override void OnLanguageChanged() => Render();

    internal async Task DocumentsForSmokeAsync()
    {
        DocumentsTab.IsChecked = true;
        await LoadDocumentsAsync(CancellationToken.None).ConfigureAwait(true);
    }

    internal void TransferForSmoke() => _ = TransferAsync(fill: true);

    internal void WasteForSmoke() => _ = IssueAsync(StockDocumentKind.Waste, fill: true);

    /// <summary>Smoke screenshots: a transfer on paper.</summary>
    internal async Task OpenForSmokeAsync()
    {
        var today = FinanceUi.Today;
        var all = await Context.Api.GetStockDocumentsAsync(today.AddDays(-30), today).ConfigureAwait(true);
        if (all.FirstOrDefault(d => d.Kind == StockDocumentKind.Transfer) is { } document)
        {
            _ = OpenAsync(document);
        }
    }

    private async Task LoadDocumentsAsync(CancellationToken cancellationToken)
    {
        var mine = ++version;
        var result = await Context.Api.GetStockDocumentsAsync(Period.From, Period.To, ct: cancellationToken).ConfigureAwait(true);
        if (mine == version)
        {
            documents = result.OrderByDescending(d => d.Date).ThenByDescending(d => d.At).ToList();
            Render();
        }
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

    private void Render()
    {
        var language = Context.Language;
        var shown = ShowsDocuments;
        StockBar.Visibility = shown ? Visibility.Collapsed : Visibility.Visible;
        ValueBar.Visibility = StockBar.Visibility;
        StockGrid.Visibility = StockBar.Visibility;
        Period.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        DocumentsGrid.Visibility = Period.Visibility;
        int count;
        if (shown)
        {
            DocumentsGrid.ItemsSource = documents.Select(d => new DocumentRow(
                d,
                SlipLayout.StockTitle(d, language),
                DateText.ShortDate(d.Date, language),
                d.ToWarehouseNameEn is { } to
                    ? WarehousesText.Way.Format(
                        language, HrFormat.Name(d.FromWarehouseNameEn, d.FromWarehouseNameAr, language), HrFormat.Name(to, d.ToWarehouseNameAr ?? to, language))
                    : HrFormat.Name(d.FromWarehouseNameEn, d.FromWarehouseNameAr, language),
                BidiText.FixNumbers(d.Note, language),
                WarehouseLists.Items(d, language),
                d.CreatedBy,
                d.Cancelled is not null)).ToList();
            count = documents.Count;
        }
        else
        {
            count = RenderStock(language);
        }

        EmptyText.Text = (shown ? WarehousesText.EmptyDocuments : WarehousesText.EmptyStock).For(language);
        EmptyText.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private int RenderStock(AppLanguage language)
    {
        if (report is not { } r)
        {
            return 0;
        }

        ValueText.Text = WarehousesText.StockValue.Format(language, Money.Format(r.Currency, r.TotalValue, language));
        StockGrid.ItemsSource = null;
        StockGrid.Columns.Clear();
        void Column(string header, string path, DataGridLength width, double minWidth, string? brush = null, bool strong = false, bool marksLow = false) =>
            StockGrid.Columns.Add(new DataGridTextColumn
            {
                Header = header,
                Binding = new Binding(path) { Mode = BindingMode.OneWay },
                Width = width,
                MinWidth = minWidth,
                ElementStyle = CellStyle(brush, strong, marksLow),
            });

        var star = new DataGridLength(1, DataGridLengthUnitType.Star);
        Column(GoodsText.Item.For(language), nameof(WarehouseStockLine.Name), new DataGridLength(1.8, DataGridLengthUnitType.Star), 130, strong: true);
        Column(AccountingText.ColumnUnit.For(language), nameof(WarehouseStockLine.Unit), new DataGridLength(66), 60, "Brush.TextTertiary");
        for (var i = 0; i < r.Warehouses.Count; i++)
        {
            var warehouse = r.Warehouses[i];
            Column(HrFormat.Name(warehouse.NameEn, warehouse.NameAr, language), $"{nameof(WarehouseStockLine.Quantities)}[{i}]", star, 84);
        }

        Column(ReportsText.ColumnTotal.For(language), nameof(WarehouseStockLine.Total), new DataGridLength(84), 76, strong: true, marksLow: true);
        Column(AccountingText.ColumnUnitCost.For(language), nameof(WarehouseStockLine.UnitCost), new DataGridLength(110), 100, "Brush.TextTertiary");
        Column(AccountingText.ColumnValue.For(language), nameof(WarehouseStockLine.Value), new DataGridLength(118), 110, "Brush.Gold", strong: true);
        var rows = WarehouseLists.Lines(r, Search.Text, LowCheck.IsChecked == true, language);
        StockGrid.ItemsSource = rows;
        return rows.Count;
    }

    private static Style CellStyle(string? brush, bool strong, bool marksLow)
    {
        var style = new Style(typeof(TextBlock));
        style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        style.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
        if (brush is not null)
        {
            style.Setters.Add(new Setter(TextBlock.ForegroundProperty, new DynamicResourceExtension(brush)));
        }

        if (strong)
        {
            style.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.SemiBold));
        }

        if (marksLow)
        {
            var low = new DataTrigger { Binding = new Binding(nameof(WarehouseStockLine.IsLow)), Value = true };
            low.Setters.Add(new Setter(TextBlock.ForegroundProperty, new DynamicResourceExtension("Brush.Bad")));
            style.Triggers.Add(low);
        }

        return style;
    }

    private sealed record Lists(IReadOnlyList<WarehouseDto> Warehouses, IReadOnlyList<ProductDto> Products, WarehouseStockReportDto Stock, IReadOnlyList<EmployeeDto> Staff)
    {
        public int? Main => (Warehouses.FirstOrDefault(w => w.IsMain) ?? Warehouses.FirstOrDefault())?.Id;
    }

    private Task<Lists?> LoadListsAsync(bool staff) => AccountingUi.TryAsync(this, async () => new Lists(
        await Context.Api.GetWarehousesAsync().ConfigureAwait(true),
        PurchaseDialog.OrderForBuying(await Context.Api.GetProductsAsync().ConfigureAwait(true)).Where(p => p.TracksStock).ToList(),
        await Context.Api.GetWarehouseStockAsync().ConfigureAwait(true),
        staff ? await Context.Api.GetEmployeesAsync(includeInactive: false).ConfigureAwait(true) : []));

    /// <summary>The items, each with what the chosen warehouse holds.</summary>
    private static GoodsEditor Goods(Lists lists, ComboBox warehouse, AppLanguage language, bool fill)
    {
        var goods = new GoodsEditor(lists.Products, language, withCost: false)
        {
            Info = id => FinanceUi.SelectedId(warehouse) is { } from && lists.Stock.Rows.FirstOrDefault(r => r.ProductId == id) is { } row
                ? GoodsText.InStock.Format(language, AccountingFormat.QuantityWithUnit(row.QuantityIn(from), row.Unit, language))
                : null,
        };
        warehouse.SelectionChanged += (_, _) => goods.Refresh();
        foreach (var product in lists.Products.Where(p => !p.IsForSale).Take(fill ? 2 : 0))
        {
            goods.Add(product, "1.5");
        }

        return goods;
    }

    private async Task TransferAsync(bool fill = false)
    {
        var language = Context.Language;
        if (await LoadListsAsync(staff: true).ConfigureAwait(true) is not { } lists)
        {
            return;
        }

        var choices = PurchaseDialog.WarehouseChoices(lists.Warehouses, language);
        var staff = FinanceUi.StaffChoices(lists.Staff).Prepend(new Choice(null, WarehousesText.NotWritten.For(language))).ToList();
        var from = Forms.Pick(PurchasesText.OutOfWarehouse, choices, lists.Main);
        var to = Forms.Pick(PurchasesText.IntoWarehouse, choices, choices.FirstOrDefault(c => !Equals(c.Value, lists.Main))?.Value);
        var date = Forms.Date(AdminText.Date, FinanceUi.Today);
        var givenBy = Forms.Pick(WarehousesText.GivenBy, staff, null);
        var receivedBy = Forms.Pick(WarehousesText.ReceivedBy, staff, null);
        var note = Forms.Text(FinanceText.NoteOptional, maxLength: 200);
        var goods = Goods(lists, from.Box, language, fill);
        var requestId = Guid.NewGuid(); // one per opened form: a retry never records it twice
        await Context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = WarehousesText.TransferTitle,
            Content = Forms.Stack(
                Forms.Columns(from.Field, to.Field, date.Field), goods.View, Forms.Columns(givenBy.Field, receivedBy.Field), note.Field),
            PrimaryText = WarehousesText.Transfer,
            Width = 700,
            OnPrimary = async () =>
            {
                var result = GoodsForms.Transfer(
                    FinanceUi.SelectedId(from.Box), FinanceUi.SelectedId(to.Box), goods.Lines, FinanceUi.SelectedDay(date.Box),
                    FinanceUi.SelectedId(givenBy.Box), FinanceUi.SelectedId(receivedBy.Box), note.Box.Text);
                from.Field.Error = result.FromError?.For(language);
                to.Field.Error = result.ToError?.For(language);
                date.Field.Error = result.DateError?.For(language);
                goods.ShowErrors(result.LineErrors, result.LinesError);
                return result.Request is { } request && await SaveAsync(() => Context.Api.CreateStockTransferAsync(request with { RequestId = requestId })).ConfigureAwait(true);
            },
        }).ConfigureAwait(true);
    }

    private async Task IssueAsync(StockDocumentKind kind, bool fill = false)
    {
        var language = Context.Language;
        if (await LoadListsAsync(staff: false).ConfigureAwait(true) is not { } lists)
        {
            return;
        }

        var from = Forms.Pick(PurchasesText.OutOfWarehouse, PurchaseDialog.WarehouseChoices(lists.Warehouses, language), lists.Main);
        var date = Forms.Date(AdminText.Date, FinanceUi.Today);
        var reason = Forms.Text(AccountingUiText.Reason, maxLength: 200);
        var goods = Goods(lists, from.Box, language, fill);
        var requestId = Guid.NewGuid(); // one per opened form: a retry never records it twice
        await Context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = kind == StockDocumentKind.Waste ? WarehousesText.WasteTitle : WarehousesText.IssueTitle,
            Content = Forms.Stack(Forms.Columns(from.Field, date.Field), goods.View, reason.Field),
            PrimaryText = CommonText.Save,
            Width = 660,
            OnPrimary = async () =>
            {
                var result = GoodsForms.Issue(kind, FinanceUi.SelectedId(from.Box), goods.Lines, FinanceUi.SelectedDay(date.Box), reason.Box.Text);
                from.Field.Error = result.FromError?.For(language);
                date.Field.Error = result.DateError?.For(language);
                reason.Field.Error = result.ReasonError?.For(language);
                goods.ShowErrors(result.LineErrors, result.LinesError);
                return result.Request is { } request && await SaveAsync(() => Context.Api.CreateStockIssueAsync(request with { RequestId = requestId })).ConfigureAwait(true);
            },
        }).ConfigureAwait(true);
    }

    private async Task<bool> SaveAsync(Func<Task<AccountingResult<StockDocumentDto>>> save)
    {
        if (await AccountingUi.TryAsync(this, save).ConfigureAwait(true) is not { } done)
        {
            return false;
        }

        AccountingUi.Saved(Context, WarehousesText.Saved.Format(Context.Language, SlipLayout.StockTitle(done.Item, Context.Language)), done.Warnings);
        await RunAsync(() => OnShownAsync(CancellationToken.None)).ConfigureAwait(true);
        return true;
    }

    private async Task OpenAsync(StockDocumentDto document)
    {
        var changed = await SlipDialog.ShowAsync(
            this, document, FinanceUi.Both(l => SlipLayout.StockTitle(document, l)), SlipLayout.StockDocument,
            new SlipAction<StockDocumentDto>(
                WarehousesText.CancelDocument, UiIcons.Close,
                d => d.Cancelled is null && AccountingUi.Allows(this, PermissionNames.AccountingCancel),
                async d =>
                {
                    var done = await AccountingUi.CancelAsync(
                        this, FinanceUi.Both(l => WarehousesText.CancelTitle.Format(l, SlipLayout.StockTitle(d, l))), WarehousesText.CancelDocument,
                        request => Context.Api.CancelStockDocumentAsync(d.Id, request)).ConfigureAwait(true);
                    if (done is { Warnings.Count: > 0 })
                    {
                        AccountingUi.Saved(Context, "", done.Warnings);
                    }

                    return done?.Item;
                })).ConfigureAwait(true);
        if (changed)
        {
            await RunAsync(() => OnShownAsync(CancellationToken.None)).ConfigureAwait(true);
        }
    }

    private void OnTabChecked(object sender, RoutedEventArgs e)
    {
        if (ready)
        {
            Render();
        }
    }

    private void OnFilterChanged(object? sender, EventArgs e) => Render();

    private void OnLowClick(object sender, RoutedEventArgs e) => Render();

    private async void OnPeriodChanged(object? sender, EventArgs e) => await RunAsync(() => LoadDocumentsAsync(CancellationToken.None)).ConfigureAwait(true);

    private async void OnTransferClick(object sender, RoutedEventArgs e) => await TransferAsync().ConfigureAwait(true);

    private async void OnIssueClick(object sender, RoutedEventArgs e) => await IssueAsync(StockDocumentKind.Issue).ConfigureAwait(true);

    private async void OnWasteClick(object sender, RoutedEventArgs e) => await IssueAsync(StockDocumentKind.Waste).ConfigureAwait(true);

    private void OnPrintClick(object sender, RoutedEventArgs e)
    {
        if (report is { } r)
        {
            FinanceOutput.PrintReport(this, Context, AccountingTables.WarehouseStock(r, FinanceUi.Today, Context.Language));
        }
    }

    private async void OnExportClick(object sender, RoutedEventArgs e)
    {
        if (report is { } r)
        {
            await FinanceOutput.SaveCsvAsync(this, Context, AccountingTables.WarehouseStock(r, FinanceUi.Today, Context.Language)).ConfigureAwait(true);
        }
    }

    private async void OnOpenClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: DocumentRow row })
        {
            await OpenAsync(row.Document).ConfigureAwait(true);
        }
    }

    private async void OnGridDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DocumentsGrid.SelectedItem is DocumentRow row)
        {
            await OpenAsync(row.Document).ConfigureAwait(true);
        }
    }

    public sealed record DocumentRow(StockDocumentDto Document, string Title, string Date, string Way, string Note, string Items, string By, bool IsCancelled)
    {
        public Visibility CancelledVisibility => IsCancelled ? Visibility.Visible : Visibility.Collapsed;
    }
}
