using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Gym.Admin.Logic;
using Gym.UI;
using Gym.UI.Controls;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>Draws a <see cref="PaperSlip"/> (a voucher, a transfer, a bill) on screen as it prints, and prints it.</summary>
internal static class SlipOutput
{
    private static readonly SolidColorBrush Shade = Frozen(Color.FromRgb(0xEE, 0xF2, 0xF3));

    private static readonly SolidColorBrush Cancelled = Frozen(Color.FromRgb(0xB4, 0x23, 0x18));

    /// <summary>The slip on screen: black on white paper in both themes.</summary>
    public static FrameworkElement Paper(FrameworkElement owner, PaperSlip slip)
    {
        ArgumentNullException.ThrowIfNull(slip);
        var font = owner.TryFindResource("Font.Body") as FontFamily ?? new FontFamily("Segoe UI");
        var heading = owner.TryFindResource("Font.Heading") as FontFamily ?? font;
        var panel = new StackPanel();

        TextBlock Text(string text, double size = 13, FontWeight? weight = null, Brush? brush = null, Thickness? margin = null) => new()
        {
            Text = text,
            FontFamily = font,
            FontSize = size,
            FontWeight = weight ?? FontWeights.Normal,
            Foreground = brush ?? Brushes.Black,
            TextWrapping = TextWrapping.Wrap,
            Margin = margin ?? new Thickness(0),
        };

        void Row(SlipRow row, bool strong)
        {
            var line = new Grid();
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = strong ? new GridLength(1, GridUnitType.Star) : new GridLength(150) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = strong ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
            line.Children.Add(Text(row.Label, strong ? 15 : 13, strong ? FontWeights.Bold : null, strong ? null : Brushes.DimGray, new Thickness(0, 0, 10, 0)));
            var value = Text(row.Value, strong ? 18 : 13, strong ? FontWeights.Bold : FontWeights.SemiBold);
            if (strong)
            {
                value.FontFamily = heading;
            }

            Grid.SetColumn(value, 1);
            line.Children.Add(value);
            panel.Children.Add(new Border
            {
                Child = line,
                Padding = strong ? new Thickness(10, 8, 10, 8) : new Thickness(2, 5, 2, 5),
                Margin = strong ? new Thickness(0, 10, 0, 4) : new Thickness(0),
                Background = strong ? Shade : Brushes.Transparent,
                BorderBrush = Brushes.LightGray,
                BorderThickness = strong ? new Thickness(0) : new Thickness(0, 0, 0, 0.6),
                CornerRadius = new CornerRadius(strong ? 6 : 0),
            });
        }

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        if (FinanceOutput.PaperLogo() is { } logo)
        {
            var image = new Image { Source = logo, Width = 48, Height = 48, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top };
            DockPanel.SetDock(image, Dock.Left);
            header.Children.Add(image);
        }

        var titles = new StackPanel();
        titles.Children.Add(Text(slip.Title, 18, FontWeights.Bold));
        titles.Children.Add(Text("TITANFIT · " + slip.Date, 13, null, Brushes.DimGray, new Thickness(0, 2, 0, 0)));
        header.Children.Add(titles);
        panel.Children.Add(header);
        if (slip.Cancelled is { } cancelled)
        {
            panel.Children.Add(Text(cancelled, 13, FontWeights.Bold, Cancelled, new Thickness(0, 0, 0, 6)));
        }

        foreach (var row in slip.Rows)
        {
            Row(row, strong: false);
        }

        if (slip.Lines is { } lines)
        {
            panel.Children.Add(LinesGrid(lines, (text, bold) => Text(text, 12.5, bold ? FontWeights.Bold : null)));
        }

        foreach (var row in slip.Sums)
        {
            Row(row, strong: false);
        }

        if (slip.Total is { } total)
        {
            Row(total, strong: true);
        }

        if (slip.Signatures.Count > 0)
        {
            var signatures = new Grid { Margin = new Thickness(0, 18, 0, 8) };
            const int PerRow = 3;
            for (var i = 0; i < Math.Min(PerRow, slip.Signatures.Count); i++)
            {
                signatures.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }

            for (var i = 0; i < slip.Signatures.Count; i++)
            {
                if (i % PerRow == 0)
                {
                    signatures.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                }

                var text = Text(slip.Signatures[i], 12, null, Brushes.DimGray);
                FrameworkElement cell = slip.IsWide
                    ? new Border
                    {
                        Child = text, Padding = new Thickness(0, 0, 0, 34), Margin = new Thickness(0, 0, 18, 12), BorderBrush = Brushes.DimGray, BorderThickness = new Thickness(0, 0, 0, 0.8),
                    }
                    : text;
                Grid.SetColumn(cell, i % PerRow);
                Grid.SetRow(cell, i / PerRow);
                signatures.Children.Add(cell);
            }

            panel.Children.Add(signatures);
        }

        return new Border
        {
            Child = panel,
            Background = Brushes.White,
            Padding = new Thickness(22, 18, 22, 18),
            FlowDirection = slip.Language.ToFlowDirection(),
            Language = slip.Language.ToXmlLanguage(),
        };
    }

    /// <summary>Prints the slip on A5 (a wide one on A4) on the printer the person picks. False when it was not printed.</summary>
    public static bool Print(FrameworkElement owner, PageContext context, PaperSlip slip)
    {
        if (context.IsSample)
        {
            return false; // no printer in CI
        }

        var dialog = new PrintDialog();
        var (width, height) = FinanceOutput.PageSize(slip.IsWide ? PaperSize.A4 : PaperSize.A5);
        dialog.PrintTicket.PageMediaSize = new PageMediaSize(slip.IsWide ? PageMediaSizeName.ISOA4 : PageMediaSizeName.ISOA5, width, height);
        if (dialog.ShowDialog() != true)
        {
            return false;
        }

        var flow = Document(owner, slip);
        flow.PageWidth = dialog.PrintableAreaWidth;
        flow.PageHeight = dialog.PrintableAreaHeight;
        flow.ColumnWidth = dialog.PrintableAreaWidth;
        flow.PagePadding = new Thickness(34);
        dialog.PrintDocument(((IDocumentPaginatorSource)flow).DocumentPaginator, slip.JobName);
        return true;
    }

    /// <summary>The slip as a document (a long bill continues on the next page).</summary>
    internal static FlowDocument Document(FrameworkElement owner, PaperSlip slip)
    {
        var flow = FinanceOutput.NewDocument(owner, slip.Language);
        flow.Blocks.Add(FinanceOutput.Title("TITANFIT · " + slip.Title, 17));
        flow.Blocks.Add(new Paragraph(new Run(slip.Date)) { Margin = new Thickness(0, 0, 0, 8) });
        if (slip.Cancelled is { } cancelled)
        {
            flow.Blocks.Add(new Paragraph(new Run(cancelled)) { FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) });
        }

        flow.Blocks.Add(Pairs(slip.Rows));
        if (slip.Lines is { } lines)
        {
            var table = FinanceOutput.PrintTable(lines.Headers, lines.Rows, boldLast: false, wide: slip.IsWide ? 0 : 1);
            table.Margin = new Thickness(0, 10, 0, 10);
            flow.Blocks.Add(table);
        }

        if (slip.Sums.Count > 0)
        {
            flow.Blocks.Add(Pairs(slip.Sums));
        }

        if (slip.Total is { } total)
        {
            flow.Blocks.Add(new Paragraph(new Run($"{total.Label}: {total.Value}"))
            {
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Background = Shade,
                Padding = new Thickness(8),
                Margin = new Thickness(0, 10, 0, 0),
            });
        }

        foreach (var signature in slip.Signatures)
        {
            flow.Blocks.Add(new Paragraph(new Run(signature + ": ____________________")) { Margin = new Thickness(0, 18, 0, 0) });
        }

        flow.Blocks.Add(FinanceOutput.Printed(slip.Language));
        return flow;
    }

    private static Table Pairs(IReadOnlyList<SlipRow> rows) =>
        FinanceOutput.PrintTable(["", ""], rows.Select(r => (IReadOnlyList<string>)new[] { r.Label, r.Value }), boldLast: false, header: false);

    private static Grid LinesGrid(SlipTable table, Func<string, bool, TextBlock> text)
    {
        var grid = new Grid { Margin = new Thickness(0, 12, 0, 8) };
        for (var c = 0; c < table.Headers.Count; c++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(c == 0 ? 1.8 : 1, GridUnitType.Star) });
        }

        void Add(IReadOnlyList<string> cells, bool header)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var row = grid.RowDefinitions.Count - 1;
            for (var c = 0; c < cells.Count; c++)
            {
                var cell = new Border
                {
                    Child = text(cells[c], header),
                    Padding = new Thickness(6, 5, 6, 5),
                    Background = header ? Shade : Brushes.Transparent,
                    BorderBrush = Brushes.LightGray,
                    BorderThickness = new Thickness(0, 0, 0, 0.6),
                };
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
        }

        Add(table.Headers, header: true);
        foreach (var row in table.Rows)
        {
            Add(row, header: false);
        }

        return grid;
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

/// <summary>A button of the slip dialog (Pay, Cancel…): runs, and gives the changed document or null when nothing changed.</summary>
internal sealed record SlipAction<T>(LocalText Text, Geometry Icon, Func<T, bool> IsShown, Func<T, Task<T?>> Run)
    where T : class;

/// <summary>A document opened from a list: its paper, Print, and what can still be done with it.</summary>
internal static class SlipDialog
{
    /// <summary>True when one of the actions changed the document (the page loads again).</summary>
    public static async Task<bool> ShowAsync<T>(PageView page, T item, LocalText title, Func<T, AppLanguage, PaperSlip> build, params SlipAction<T>[] actions)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(page);
        var context = page.Context;
        var language = context.Language;
        var changed = false;
        var current = item;
        var frame = new Border { BorderThickness = new Thickness(1) };
        frame.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        var bar = new WrapPanel();

        void Fill()
        {
            frame.Child = SlipOutput.Paper(page, build(current, language));
            bar.Children.Clear();
            foreach (var action in actions.Where(a => a.IsShown(current)))
            {
                var button = AccountingUi.Button(action.Text, action.Icon, "Button.Secondary", async () =>
                {
                    if (await action.Run(current).ConfigureAwait(true) is { } next)
                    {
                        current = next;
                        changed = true;
                        Fill();
                    }
                });
                button.Margin = new Thickness(0, 0, 10, 10);
                bar.Children.Add(button);
            }

            bar.Visibility = bar.Children.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        Fill();
        var content = new StackPanel();
        content.Children.Add(bar);
        content.Children.Add(frame);
        await context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = title,
            Content = content,
            PrimaryText = AccountingUiText.Print,
            SecondaryText = CommonText.Close,
            Width = build(current, language).IsWide ? 860 : 640,
            OnPrimary = () =>
            {
                SlipOutput.Print(page, context, build(current, language));
                return Task.FromResult(false); // stays open: the person closes it
            },
        }).ConfigureAwait(true);
        return changed;
    }
}
