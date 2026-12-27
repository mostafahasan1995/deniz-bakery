using System.Windows;
using System.Windows.Controls;
using Gym.Admin.Logic;
using Gym.Admin.Pages;
using Gym.UI;

namespace Gym.Admin.Controls;

/// <summary>The statement part of the Cash boxes, Suppliers and Debts pages; the page loads it and opens its documents.</summary>
public partial class StatementView : UserControl
{
    public StatementView()
    {
        InitializeComponent();
    }

    public event EventHandler? PeriodChanged;

    public event EventHandler? PrintRequested;

    public event EventHandler? ExportRequested;

    /// <summary>A line's document was asked for.</summary>
    public event Action<StatementSource>? SourceOpened;

    public DateOnly From => Period.From;

    public DateOnly To => Period.To;

    public void ShowPeriod(ReportPreset preset) => Period.Show(preset);

    /// <summary>Shows a statement; null: no account is chosen.</summary>
    public void Show(StatementModel? model, AppLanguage language)
    {
        TotalsList.ItemsSource = model?.Totals;
        LinesGrid.ItemsSource = model?.Lines;
        LastColumn.Header = model?.LastHeader ?? "";
        EmptyText.Text = (model is null ? AccountingUiText.PickAccount : AccountingUiText.NoMovements).For(language);
        EmptyText.Visibility = model is { Lines.Count: > 0 } ? Visibility.Collapsed : Visibility.Visible;
        PrintButton.IsEnabled = model is not null;
        ExportButton.IsEnabled = model is not null;
    }

    private void OnPeriodChanged(object? sender, EventArgs e) => PeriodChanged?.Invoke(this, EventArgs.Empty);

    private void OnPrintClick(object sender, RoutedEventArgs e) => PrintRequested?.Invoke(this, EventArgs.Empty);

    private void OnExportClick(object sender, RoutedEventArgs e) => ExportRequested?.Invoke(this, EventArgs.Empty);

    private void OnOpenClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: StatementLine { Source: StatementSource source } })
        {
            SourceOpened?.Invoke(source);
        }
    }
}
