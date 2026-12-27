using System.Windows.Controls;
using Gym.Admin.Controls;
using Gym.Admin.Logic;
using Gym.UI;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>A small report in a dialog (what we owe, who owes us): the rows and total, Print, and the CSV file for Excel.</summary>
internal static class ReportChoice
{
    public static Task ShowAsync(PageView page, ReportDocument report)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(report);
        var context = page.Context;
        var frame = new Border { BorderThickness = new System.Windows.Thickness(1), Child = SlipOutput.Paper(page, Slip(report, context.Language)) };
        frame.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        var export = AccountingUi.Button(ReportsText.ExportCsv, UiIcons.Reports, "Button.Secondary", () => FinanceOutput.SaveCsvAsync(page, context, report));
        export.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        return context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = new LocalText(report.Title, report.Title),
            Content = Forms.Stack(export, frame),
            PrimaryText = ReportsText.Print,
            SecondaryText = CommonText.Close,
            Width = 640,
            OnPrimary = () =>
            {
                FinanceOutput.PrintReport(page, context, report);
                return Task.FromResult(false);
            },
        });
    }

    /// <summary>The report's first table as a slip: the same rows and totals as the print-out and the CSV file.</summary>
    internal static PaperSlip Slip(ReportDocument report, AppLanguage language) => new(
        language,
        report.Title,
        report.Range,
        null,
        [],
        null,
        report.Tables.Count == 0
            ? null
            : new SlipTable(report.Tables[0].Columns.Select(c => c.Header).ToList(), report.Tables[0].Rows.Select(r => (IReadOnlyList<string>)r.Select(c => c.Display).ToList()).ToList()),
        report.Totals.Select(t => new SlipRow(t.Label, t.Display)).ToList(),
        [],
        "TITANFIT " + report.FileKey);
}
