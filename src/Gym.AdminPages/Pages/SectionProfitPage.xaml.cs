using System.Windows;
using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.UI;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>Accounting > Section profit.</summary>
public partial class SectionProfitPage : PageView
{
    private SectionProfitReportDto? report;
    private int version;

    public SectionProfitPage(PageContext context)
        : base(context)
    {
        InitializeComponent();
    }

    public override async Task OnShownAsync(CancellationToken cancellationToken)
    {
        var mine = ++version;
        var result = await Context.Api.GetSectionProfitAsync(Period.From, Period.To, cancellationToken).ConfigureAwait(true);
        if (mine == version)
        {
            report = result;
            Render();
        }
    }

    public override void OnLanguageChanged() => Render();

    /// <summary>Smoke screenshots: last month (a whole month with salaries).</summary>
    internal Task ShowLastMonthForSmokeAsync()
    {
        Period.Show(ReportPreset.LastMonth);
        return OnShownAsync(CancellationToken.None);
    }

    private void Render()
    {
        var language = Context.Language;
        ExportButton.IsEnabled = report is not null;
        PrintButton.IsEnabled = report is not null;
        if (report is not { } r)
        {
            return;
        }

        SectionsGrid.ItemsSource = SectionProfitRows.Of(r, language);
        NotesList.ItemsSource = SectionProfitRows.Notes(r, language);
        RawMaterialsText.Text = SectionProfitText.RawMaterials.Format(language, Money.Format(r.Currency, r.RawMaterialsExpenses, language));
        RawMaterialsText.Visibility = r.RawMaterialsExpenses > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnPeriodChanged(object? sender, EventArgs e)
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

    private async void OnExportClick(object sender, RoutedEventArgs e)
    {
        if (report is { } r)
        {
            await FinanceOutput.SaveCsvAsync(this, Context, AccountingTables.SectionProfit(r, Context.Language)).ConfigureAwait(true);
        }
    }

    private void OnPrintClick(object sender, RoutedEventArgs e)
    {
        if (report is { } r)
        {
            FinanceOutput.PrintReport(this, Context, AccountingTables.SectionProfit(r, Context.Language));
        }
    }
}
