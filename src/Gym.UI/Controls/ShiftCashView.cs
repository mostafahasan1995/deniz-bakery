using System.Windows;
using System.Windows.Controls;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI.Station;

namespace Gym.UI.Controls;

/// <summary>
/// The cash of a box during a shift (A1), pounds and dollars side by side: at the start (and its difference), in, out, what should be in the box,
/// and after the close what was counted and the difference.
/// </summary>
public sealed class ShiftCashView : UserControl
{
    private readonly Grid grid = new();

    public ShiftCashView()
    {
        Focusable = false;
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 96 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.8, GridUnitType.Star), MinWidth = 80 });
        Content = grid;
    }

    public void Show(ShiftCashDto cash, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(cash);
        grid.Children.Clear();
        grid.RowDefinitions.Clear();
        Header(language);
        Row(ShiftText.Opening, cash.Opening, language);
        if (cash.OpeningDifference is { IsZero: false } atOpening)
        {
            Row(ShiftText.OpeningDifference, atOpening, language, strong: true, ShiftDesk.DifferenceBrush);
        }

        Row(ShiftText.In, cash.In, language);
        Row(ShiftText.Out, cash.Out, language);
        Row(ShiftText.Expected, cash.Expected, language, strong: true);
        if (cash.Counted is { } counted)
        {
            Row(ShiftText.Counted, counted, language, strong: true);
        }

        if (cash.Difference is { } difference)
        {
            Row(ShiftText.Difference, difference, language, strong: true, ShiftDesk.DifferenceBrush);
        }
    }

    private void Header(AppLanguage language)
    {
        var row = AddRow();
        Add(row, 1, ShiftText.Pounds.For(language), "Text.Caption");
        Add(row, 2, ShiftText.Dollars.For(language), "Text.Caption");
    }

    private void Row(LocalText label, CurrencyAmounts amounts, AppLanguage language, bool strong = false, Func<CurrencyAmounts, string>? brush = null)
    {
        var row = AddRow();
        Add(row, 0, label.For(language), strong ? "Text.Strong" : "Text.Body").TextWrapping = TextWrapping.Wrap;
        foreach (var (column, currency) in new[] { (1, Currency.Syp), (2, Currency.Usd) })
        {
            var text = Add(row, column, Money.Format(currency, amounts.In(currency), language), "Text.Strong");
            text.SetResourceReference(
                TextBlock.ForegroundProperty,
                brush?.Invoke(CurrencyAmounts.Of(currency, amounts.In(currency))) ?? (strong ? "Brush.Gold" : "Brush.Text"));
        }
    }

    private int AddRow()
    {
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        return grid.RowDefinitions.Count - 1;
    }

    private TextBlock Add(int row, int column, string text, string style)
    {
        var block = new TextBlock { Text = text, Margin = new Thickness(0, 4, 8, 4), VerticalAlignment = VerticalAlignment.Center };
        block.SetResourceReference(StyleProperty, style);
        block.FontSize = 14;
        Grid.SetRow(block, row);
        Grid.SetColumn(block, column);
        grid.Children.Add(block);
        return block;
    }
}
