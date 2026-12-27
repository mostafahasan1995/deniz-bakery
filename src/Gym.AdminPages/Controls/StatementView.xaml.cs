using System.Windows;
using System.Windows.Controls;
using Gym.Admin.Logic;
using Gym.Admin.Pages;
using Gym.UI;

namespace Gym.Admin.Controls;

/// <summary>The statement part of the Cash boxes, Suppliers and Debts pages; the page loads it and opens its documents.</summary>
public partial class StatementView : UserControl
{
    private readonly bool ready;
    private bool hasKinds;

    public StatementView()
    {
        InitializeComponent();
        LinesButton.GroupName = KindsButton.GroupName = "Statement" + Guid.NewGuid().ToString("N");
        ready = true;
    }

    public event EventHandler? PeriodChanged;

    public event EventHandler? PrintRequested;

    public event EventHandler? ExportRequested;

    /// <summary>A line's document was asked for.</summary>
    public event Action<StatementSource>? SourceOpened;

    public DateOnly From => Period.From;

    public DateOnly To => Period.To;

    public void ShowPeriod(ReportPreset preset) => Period.Show(preset);

    /// <summary>What stands between the period and the totals (the filters of the log); null: nothing.</summary>
    public void SetFilters(UIElement? filters)
    {
        FilterHost.Content = filters;
        FilterHost.Visibility = filters is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>The totals per kind instead of the movements, or back.</summary>
    public void ShowKinds(bool kinds) => (kinds ? KindsButton : LinesButton).IsChecked = true;

    /// <summary>Shows a statement; null: no account is chosen.</summary>
    public void Show(StatementModel? model, AppLanguage language)
    {
        TotalsList.ItemsSource = model?.Totals;
        LinesGrid.ItemsSource = model?.Lines;
        LastColumn.Header = model?.LastHeader ?? "";
        KindsGrid.ItemsSource = model?.Kinds;
        hasKinds = model?.Kinds is { Count: > 0 };
        KindsBar.Visibility = hasKinds ? Visibility.Visible : Visibility.Collapsed;
        NoteText.Text = model?.Note ?? "";
        NoteText.Visibility = model?.Note is null ? Visibility.Collapsed : Visibility.Visible;
        Switch();
        EmptyText.Text = (model is null ? AccountingUiText.PickAccount : AccountingUiText.NoMovements).For(language);
        EmptyText.Visibility = model is { Lines.Count: > 0 } ? Visibility.Collapsed : Visibility.Visible;
        PrintButton.IsEnabled = model is not null;
        ExportButton.IsEnabled = model is not null;
    }

    private void Switch()
    {
        var kinds = hasKinds && KindsButton.IsChecked == true;
        KindsGrid.Visibility = kinds ? Visibility.Visible : Visibility.Collapsed;
        LinesGrid.Visibility = kinds ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnShowChecked(object sender, RoutedEventArgs e)
    {
        if (ready)
        {
            Switch();
        }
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
