using System.Windows;
using System.Windows.Controls;
using Gym.Admin.Logic;
using Gym.Admin.Pages;

namespace Gym.Admin.Controls;

/// <summary>The period picker of the accounting pages: opens on this month and tells the page when it changed.</summary>
public partial class PeriodBar : UserControl
{
    private bool updating;

    public PeriodBar()
    {
        InitializeComponent();
        var group = "Period" + Guid.NewGuid().ToString("N");
        TodayButton.GroupName = group;
        ThisMonthButton.GroupName = group;
        LastMonthButton.GroupName = group;
        Show(ReportPreset.ThisMonth);
    }

    /// <summary>A valid period was chosen.</summary>
    public event EventHandler? PeriodChanged;

    public DateOnly From => FinanceUi.SelectedDay(FromPicker) ?? FinanceUi.Today;

    public DateOnly To => FinanceUi.SelectedDay(ToPicker) ?? FinanceUi.Today;

    /// <summary>Sets a period without telling the page (which loads itself).</summary>
    public void Show(ReportPreset preset)
    {
        updating = true;
        TodayButton.IsChecked = preset == ReportPreset.Today;
        ThisMonthButton.IsChecked = preset == ReportPreset.ThisMonth;
        LastMonthButton.IsChecked = preset == ReportPreset.LastMonth;
        SetDates(preset);
        updating = false;
    }

    private void SetDates(ReportPreset preset)
    {
        var (from, to) = ReportPeriod.For(preset, FinanceUi.Today);
        FromPicker.SelectedDate = from.ToDateTime(TimeOnly.MinValue);
        ToPicker.SelectedDate = to.ToDateTime(TimeOnly.MinValue);
        ErrorText.Visibility = Visibility.Collapsed;
    }

    private void OnPresetChecked(object sender, RoutedEventArgs e)
    {
        if (updating)
        {
            return;
        }

        updating = true;
        SetDates(ReferenceEquals(sender, TodayButton) ? ReportPreset.Today
            : ReferenceEquals(sender, LastMonthButton) ? ReportPreset.LastMonth
            : ReportPreset.ThisMonth);
        updating = false;
        PeriodChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnDateChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (updating)
        {
            return;
        }

        TodayButton.IsChecked = false;
        ThisMonthButton.IsChecked = false;
        LastMonthButton.IsChecked = false;
        var valid = ReportPeriod.IsValid(From, To);
        ErrorText.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
        if (valid)
        {
            PeriodChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
