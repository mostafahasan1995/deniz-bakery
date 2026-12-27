using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Gym.Admin.Logic;
using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Controls;

namespace Gym.Admin.Controls;

/// <summary>
/// The items of a bill or a stock document, inside a dialog: search by name or barcode, press an item to add it, type the
/// quantity (and the unit price). With fixed lines (a return of a bill) nothing can be added.
/// </summary>
internal sealed class GoodsEditor
{
    private const int Suggested = 8;

    private readonly IReadOnlyList<ProductDto> products;
    private readonly AppLanguage language;
    private readonly bool withCost;
    private readonly bool canAdd;
    private readonly List<Line> lines = [];
    private readonly SearchBox search = new() { MinWidth = 200 };
    private readonly WrapPanel suggestions = new();
    private readonly StackPanel rows = new();
    private readonly TextBlock empty;
    private readonly TextBlock error;
    private readonly Grid header;

    private sealed record Line(int ProductId, ProductUnit Unit, Grid Row, TextBox Quantity, TextBox? Cost, TextBlock Total, TextBlock Info, TextBlock Error);

    public GoodsEditor(IReadOnlyList<ProductDto> products, AppLanguage language, bool withCost, bool canAdd = true)
    {
        this.products = products;
        this.language = language;
        this.withCost = withCost;
        this.canAdd = canAdd;
        empty = Forms.Note(GoodsText.NoLines.For(language));
        empty.Margin = new Thickness(0, 4, 0, 4);
        error = Forms.Note("");
        error.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Bad");
        error.Visibility = Visibility.Collapsed;
        header = Columns();
        Put(header, HeaderText(GoodsText.Item), 0);
        Put(header, HeaderText(GoodsText.Quantity), 1);
        if (withCost)
        {
            Put(header, HeaderText(GoodsText.UnitCost), 2);
            Put(header, HeaderText(GoodsText.Total), 3);
        }

        ThemeAssist.SetPlaceholder(search, GoodsText.AddItem.For(language));
        search.SearchChanged += (_, _) => OnSearch();
        View = new StackPanel();
        if (canAdd)
        {
            View.Children.Add(search);
            suggestions.Margin = new Thickness(0, 8, 0, 4);
            View.Children.Add(suggestions);
        }

        View.Children.Add(header);
        View.Children.Add(rows);
        View.Children.Add(empty);
        View.Children.Add(error);
        ShowSuggestions();
        Refresh();
    }

    /// <summary>A line was added, removed or typed in.</summary>
    public event EventHandler? Changed;

    public StackPanel View { get; }

    /// <summary>The currency the unit prices are typed in (shown in the line totals).</summary>
    public Currency Currency { get; set; } = Currency.Syp;

    /// <summary>A note under an item's name ("In stock: 5 kg"); null: none.</summary>
    public Func<int, string?>? Info { get; set; }

    public IReadOnlyList<GoodsLineInput> Lines => lines.Select(l => new GoodsLineInput(l.ProductId, l.Quantity.Text, l.Cost?.Text)).ToList();

    /// <summary>Adds an item, or goes to its line when it is there already.</summary>
    public void Add(int productId, string nameEn, string nameAr, ProductUnit unit, string? quantity = null, string? unitCost = null, bool focus = false)
    {
        if (lines.FirstOrDefault(l => l.ProductId == productId) is { } there)
        {
            there.Quantity.Focus();
            there.Quantity.SelectAll();
            return;
        }

        var row = Columns();
        row.Margin = new Thickness(0, 6, 0, 0);
        var name = new TextBlock { Text = HrFormat.Name(nameEn, nameAr, language), TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None, FontSize = 14 };
        name.SetResourceReference(FrameworkElement.StyleProperty, "Text.Strong");
        var info = FinanceUi.Caption("");
        info.FontSize = 12;
        var problem = Forms.Note("");
        problem.FontSize = 12;
        problem.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Bad");
        problem.Visibility = Visibility.Collapsed;
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(name);
        names.Children.Add(info);
        names.Children.Add(problem);
        Put(row, names, 0);

        var amount = NumberBox(quantity, 9);
        var unitText = FinanceUi.Caption(AccountingText.Unit(unit).For(language));
        unitText.VerticalAlignment = VerticalAlignment.Center;
        unitText.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(unitText, Dock.Right);
        var amountCell = new DockPanel();
        amountCell.Children.Add(unitText);
        amountCell.Children.Add(amount);
        Put(row, amountCell, 1);

        var total = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 14, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None };
        total.SetResourceReference(FrameworkElement.StyleProperty, "Text.Strong");
        TextBox? cost = null;
        if (withCost)
        {
            cost = NumberBox(unitCost, 15);
            Put(row, cost, 2);
            Put(row, total, 3);
        }

        var line = new Line(productId, unit, row, amount, cost, total, info, problem);
        amount.TextChanged += (_, _) => Refresh();
        if (cost is not null)
        {
            cost.TextChanged += (_, _) => Refresh();
        }

        if (canAdd)
        {
            var remove = new Button { ToolTip = GoodsText.Remove.For(language), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            remove.SetResourceReference(FrameworkElement.StyleProperty, "Button.Icon");
            ThemeAssist.SetIcon(remove, UiIcons.Trash);
            remove.Click += (_, _) =>
            {
                lines.Remove(line);
                rows.Children.Remove(row);
                ShowSuggestions();
                Refresh();
            };
            Put(row, remove, 4);
        }

        lines.Add(line);
        rows.Children.Add(row);
        ShowSuggestions();
        Refresh();
        if (focus)
        {
            _ = amount.Dispatcher.BeginInvoke(() => Keyboard.Focus(amount), System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    public void Add(ProductDto product, string? quantity = null, string? unitCost = null, bool focus = false) =>
        Add(product.Id, product.NameEn, product.NameAr, product.Unit, quantity, unitCost, focus);

    public void ShowErrors(IReadOnlyList<GoodsLineErrors> errors, LocalText? all)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var text = i < errors.Count ? errors[i].Quantity ?? errors[i].UnitCost : null;
            lines[i].Error.Text = text?.For(language) ?? "";
            lines[i].Error.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
        }

        error.Text = all?.For(language) ?? "";
        error.Visibility = all is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Shows the notes and totals again (another warehouse or currency was chosen).</summary>
    public void Refresh()
    {
        foreach (var line in lines)
        {
            var info = Info?.Invoke(line.ProductId);
            line.Info.Text = info ?? "";
            line.Info.Visibility = string.IsNullOrEmpty(info) ? Visibility.Collapsed : Visibility.Visible;
            line.Total.Text = GoodsForms.Quantity(line.Quantity.Text).Value is { } quantity && GoodsForms.UnitCost(line.Cost?.Text, Currency).Value is { } cost
                ? Money.Format(Currency, GoodsForms.LineTotal(quantity, cost, Currency), language)
                : "";
        }

        header.Visibility = lines.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        empty.Visibility = lines.Count == 0 && canAdd ? Visibility.Visible : Visibility.Collapsed;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnSearch()
    {
        // A scanned barcode adds the item at once.
        var code = SearchText.NormalizeDigits(search.Text.Trim());
        if (code.Length > 0 && products.FirstOrDefault(p => p.Barcode == code) is { } scanned)
        {
            search.Clear();
            Add(scanned, focus: true);
        }

        ShowSuggestions();
    }

    private void ShowSuggestions()
    {
        suggestions.Children.Clear();
        var query = search.Text.Trim();
        var found = products
            .Where(p => lines.All(l => l.ProductId != p.Id))
            .Where(p => query.Length == 0
                        || p.NameEn.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                        || p.NameAr.Contains(query, StringComparison.CurrentCultureIgnoreCase))
            .Take(Suggested);
        foreach (var product in found)
        {
            var button = new Button { Content = HrFormat.Name(product.NameEn, product.NameAr, language), Margin = new Thickness(0, 0, 6, 6) };
            button.SetResourceReference(FrameworkElement.StyleProperty, "Button.Ghost");
            button.Click += (_, _) => Add(product, focus: true);
            suggestions.Children.Add(button);
        }

        if (suggestions.Children.Count == 0 && query.Length > 0)
        {
            suggestions.Children.Add(Forms.Note(GoodsText.NoMatch.For(language)));
        }
    }

    private static TextBox NumberBox(string? text, int maxLength) =>
        new() { Text = text ?? "", MaxLength = maxLength, FlowDirection = FlowDirection.LeftToRight, VerticalAlignment = VerticalAlignment.Center };

    private TextBlock HeaderText(LocalText text) => FinanceUi.Caption(text.For(language));

    private Grid Columns()
    {
        var grid = new Grid();
        void Column(double width, GridUnitType unit) => grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, unit) });
        Column(1, GridUnitType.Star);
        Column(withCost ? 132 : 170, GridUnitType.Pixel);
        Column(withCost ? 122 : 0, GridUnitType.Pixel);
        Column(withCost ? 128 : 0, GridUnitType.Pixel);
        Column(canAdd ? 48 : 0, GridUnitType.Pixel);
        return grid;
    }

    private static void Put(Grid grid, FrameworkElement element, int column)
    {
        element.Margin = new Thickness(column == 0 ? 0 : 10, element.Margin.Top, 0, element.Margin.Bottom);
        Grid.SetColumn(element, column);
        grid.Children.Add(element);
    }
}
