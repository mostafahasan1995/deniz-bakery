using System.Windows;
using System.Windows.Controls;
using Gym.Admin.Controls;
using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.UI;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>Unrecorded sales: what was sold above the recorded stock, for the manager to look into.</summary>
public partial class UnrecordedPage : PageView
{
    public const string Id = "unrecorded-sales";

    private readonly bool ready;
    private IReadOnlyList<UnrecordedSaleDto> lines = [];
    private bool filling;
    private int version;

    public UnrecordedPage(PageContext context)
        : base(context)
    {
        InitializeComponent();
        Period.Show(ReportPreset.ThisMonth);
        ready = true;
    }

    public override Task OnShownAsync(CancellationToken cancellationToken) => LoadAsync(cancellationToken);

    public override void OnLanguageChanged() => Render();

    private async Task LoadAsync(CancellationToken ct)
    {
        var mine = ++version;
        var loaded = await Context.Api.GetUnrecordedSalesAsync(Period.From, Period.To, null, ct).ConfigureAwait(true);
        if (mine == version)
        {
            lines = loaded;
            Render();
        }
    }

    private void Render()
    {
        var language = Context.Language;
        var chosen = Forms.Selected<int?>(CashierBox);
        var cashiers = UnrecordedLists.Cashiers(lines, language);
        var choices = new List<Choice> { new(null, UnrecordedText.AllCashiers.For(language)) };
        choices.AddRange(cashiers.OrderBy(c => c.Name, StringComparer.CurrentCulture).Select(c => new Choice(c.Id, c.Name)));
        filling = true;
        CashierBox.ItemsSource = choices;
        CashierBox.SelectedItem = choices.FirstOrDefault(c => Equals(c.Value, chosen)) ?? choices[0];
        filling = false;
        chosen = Forms.Selected<int?>(CashierBox);

        var rows = UnrecordedLists.Rows(lines.Where(l => chosen is null || l.CashierId == chosen), language);
        ListGrid.ItemsSource = rows;
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CashierList.ItemsSource = cashiers.Where(c => chosen is null || c.Id == chosen).ToList();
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

    private async void OnPeriodChanged(object? sender, EventArgs e)
    {
        if (ready)
        {
            await RunAsync(() => LoadAsync(CancellationToken.None)).ConfigureAwait(true);
        }
    }

    private void OnCashierChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ready && !filling)
        {
            Render();
        }
    }

    private async void OnSaleClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: UnrecordedRow row })
        {
            await RunAsync(() => SaleReceiptDialog.OpenAsync(this, row.SaleId)).ConfigureAwait(true);
        }
    }
}
