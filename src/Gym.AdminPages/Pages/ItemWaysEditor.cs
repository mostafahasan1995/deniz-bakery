using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Gym.Admin.Controls;
using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Pages;

/// <summary>
/// The ways of selling in the item form: one line per box, size, weight or order, with what it takes from the stock and its
/// prices. A saved one is switched off instead of deleted (old receipts name it).
/// </summary>
internal sealed class ItemWaysEditor : StackPanel
{
    private static readonly double[] Widths = [118, 0, 0, 74, 100, 100, 64, 40];

    private readonly AppLanguage language;
    private readonly Currency currency;
    private readonly StackPanel list = new();
    private readonly List<Row> rows = [];
    private readonly UIElement header;
    private readonly TextBlock error = new() { Margin = new Thickness(2, 6, 2, 0), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };

    public ItemWaysEditor(IReadOnlyList<ProductOptionDto> ways, Currency currency, AppLanguage language)
    {
        this.language = language;
        this.currency = currency;
        var title = new TextBlock { Text = ItemsText.Ways.For(language) };
        title.SetResourceReference(StyleProperty, "Text.Strong");
        Children.Add(title);
        Children.Add(Forms.Note(ItemsText.WaysNote.For(language)));
        header = Header();
        Children.Add(header);
        Children.Add(list);
        error.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Bad");
        Children.Add(error);
        var add = new Button { Content = ItemsText.AddWay.For(language), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        add.SetResourceReference(StyleProperty, "Button.Secondary");
        ThemeAssist.SetIcon(add, UiIcons.Plus);
        add.Click += (_, _) => Add(new WayInput(null, ProductOptionKind.Pack, "", "", "1", "", "", true));
        Children.Add(add);
        foreach (var way in ways.OrderBy(w => w.SortOrder).ThenBy(w => w.Id))
        {
            Add(WayInput.Of(way, currency));
        }

        Update();
    }

    /// <summary>A line was added, taken out or switched: the item's own price only counts without lines that are on.</summary>
    public event EventHandler? Changed;

    public bool HasWays => rows.Any(r => r.Input.IsActive);

    /// <summary>The ways to save, or null after marking what is wrong.</summary>
    public IReadOnlyList<SaveProductOptionRequest>? Read()
    {
        var (ways, errors) = ItemWays.Read(rows.Select(r => r.Input).ToList(), currency);
        for (var i = 0; i < rows.Count; i++)
        {
            rows[i].Show(errors[i]);
        }

        var first = errors.FirstOrDefault(e => e.Any);
        error.Text = first is null ? "" : (first.Name is not null ? ItemsText.WayNameMissing : first.Quantity ?? first.Price ?? first.Wholesale ?? AdminText.Required).For(language);
        error.Visibility = first is null ? Visibility.Collapsed : Visibility.Visible;
        return first is null ? ways : null;
    }

    private void Add(WayInput input)
    {
        var row = new Row(input, currency, language);
        row.Switched += (_, _) => Update();
        row.Removed += (_, _) =>
        {
            rows.Remove(row);
            list.Children.Remove(row);
            Update();
        };
        rows.Add(row);
        list.Children.Add(row);
        Update();
    }

    private void Update()
    {
        header.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private Grid Header()
    {
        var grid = Columns();
        LocalText[] names = [ItemsText.WayKind, ItemsText.NameAr, ItemsText.NameEn, ItemsText.WayQuantity, ItemsText.Price, ItemsText.WayWholesale, ItemsText.WayOn];
        for (var i = 0; i < names.Length; i++)
        {
            var text = new TextBlock { Text = names[i].For(language), Margin = new Thickness(4, 10, 4, 2), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Bottom };
            text.SetResourceReference(StyleProperty, "Text.Caption");
            Grid.SetColumn(text, i);
            grid.Children.Add(text);
        }

        return grid;
    }

    private static Grid Columns()
    {
        var grid = new Grid();
        foreach (var width in Widths)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(width) });
        }

        return grid;
    }

    private sealed class Row : ContentControl
    {
        private readonly int? id;
        private readonly ComboBox kind;
        private readonly TextBox nameAr;
        private readonly TextBox nameEn;
        private readonly TextBox quantity;
        private readonly TextBox price;
        private readonly TextBox wholesale;
        private readonly CheckBox active;

        public Row(WayInput input, Currency currency, AppLanguage language)
        {
            id = input.Id;
            Focusable = false;
            var choices = new[]
            {
                (ProductOptionKind.Pack, ItemsText.WayPack), (ProductOptionKind.Size, ItemsText.WaySize),
                (ProductOptionKind.Weight, ItemsText.WayWeight), (ProductOptionKind.Custom, ItemsText.WayCustom),
            }.Select(k => new Choice(k.Item1, k.Item2.For(language))).ToList();
            kind = new ComboBox { ItemsSource = choices, SelectedItem = choices.First(c => Equals(c.Value, input.Kind)) };
            nameAr = Box(input.NameAr, ItemsText.NameAr, FlowDirection.RightToLeft, ProductOption.NameMaxLength);
            nameEn = Box(input.NameEn, ItemsText.NameEn, FlowDirection.LeftToRight, ProductOption.NameMaxLength);
            quantity = Box(input.Quantity, ItemsText.WayQuantity, FlowDirection.LeftToRight, 9);
            price = Box(input.Price, ItemsText.Price, FlowDirection.LeftToRight, 15);
            wholesale = Box(input.Wholesale, ItemsText.WayWholesale, FlowDirection.LeftToRight, 15);
            active = new CheckBox { IsChecked = input.IsActive, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(kind, ItemsText.WayKind.For(language));
            AutomationProperties.SetName(active, ItemsText.WayOn.For(language));
            ThemeAssist.SetPlaceholder(price, currency == Currency.Syp ? "0" : "0.00");
            kind.SelectionChanged += (_, _) => Follow();
            active.Click += (_, _) => Switched?.Invoke(this, EventArgs.Empty);

            var grid = Columns();
            UIElement[] cells = [kind, nameAr, nameEn, quantity, price, wholesale, active];
            for (var i = 0; i < cells.Length; i++)
            {
                Grid.SetColumn(cells[i], i);
                ((FrameworkElement)cells[i]).Margin = new Thickness(3);
                grid.Children.Add(cells[i]);
            }

            if (id is null)
            {
                var remove = new Button { MinWidth = 0, Padding = new Thickness(0), Margin = new Thickness(3), ToolTip = ItemsText.RemoveWay.For(language) };
                remove.SetResourceReference(StyleProperty, "Button.Ghost");
                ThemeAssist.SetIcon(remove, UiIcons.Trash);
                AutomationProperties.SetName(remove, ItemsText.RemoveWay.For(language));
                remove.Click += (_, _) => Removed?.Invoke(this, EventArgs.Empty);
                Grid.SetColumn(remove, cells.Length);
                grid.Children.Add(remove);
            }

            Content = grid;
            Follow();

            TextBox Box(string text, LocalText name, FlowDirection direction, int maxLength)
            {
                var box = new TextBox { Text = text, FlowDirection = direction, MaxLength = maxLength, MinWidth = 0, Padding = new Thickness(8, 0, 8, 0) };
                AutomationProperties.SetName(box, name.For(language));
                return box;
            }
        }

        public event EventHandler? Removed;

        public event EventHandler? Switched;

        public WayInput Input => new(
            id, Forms.Selected<ProductOptionKind>(kind), nameAr.Text, nameEn.Text, quantity.Text, price.Text, wholesale.Text, active.IsChecked == true);

        public void Show(WayErrors errors)
        {
            ThemeAssist.SetHasError(nameAr, errors.Name is not null);
            ThemeAssist.SetHasError(quantity, errors.Quantity is not null);
            ThemeAssist.SetHasError(price, errors.Price is not null);
            ThemeAssist.SetHasError(wholesale, errors.Wholesale is not null);
        }

        /// <summary>By weight the stock takes what is weighed; as ordered the price is typed at the till.</summary>
        private void Follow()
        {
            var chosen = Forms.Selected<ProductOptionKind>(kind);
            quantity.IsEnabled = chosen != ProductOptionKind.Weight;
            price.IsEnabled = wholesale.IsEnabled = chosen != ProductOptionKind.Custom;
        }
    }
}

/// <summary>The item's drawing: the chosen one, and all of them to choose from when it is pressed.</summary>
internal sealed class ItemPicturePicker : StackPanel
{
    private readonly Image shown = new() { Width = 64, Height = 64, FlowDirection = FlowDirection.LeftToRight };
    private readonly WrapPanel all = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Button none;

    public ItemPicturePicker(string? key, AppLanguage language)
    {
        var open = new Button { MinHeight = 76, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 4, 16, 4) };
        open.SetResourceReference(StyleProperty, "Button.Secondary");
        var text = new TextBlock { Text = ItemsText.Picture.For(language), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        open.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { shown, text } };
        open.Click += (_, _) => all.Visibility = all.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        Children.Add(open);

        foreach (var picture in ProductPictures.All)
        {
            var button = new Button
            {
                Width = 74, Height = 74, MinWidth = 0, Margin = new Thickness(3), Padding = new Thickness(4), ToolTip = picture.Name.For(language),
                Content = new Image { Source = picture.Image, FlowDirection = FlowDirection.LeftToRight },
            };
            button.SetResourceReference(StyleProperty, "Button.Secondary");
            AutomationProperties.SetName(button, picture.Name.For(language));
            button.Click += (_, _) => Choose(picture.Key);
            all.Children.Add(button);
        }

        none = new Button { Content = ItemsText.NoPicture.For(language), Height = 74, Margin = new Thickness(3), Padding = new Thickness(10, 0, 10, 0) };
        none.SetResourceReference(StyleProperty, "Button.Ghost");
        none.Click += (_, _) => Choose(null);
        all.Children.Add(none);
        Children.Add(all);
        Choose(key);
    }

    public string? Key { get; private set; }

    /// <summary>For the smoke screenshots: every drawing on screen.</summary>
    public void OpenAll() => all.Visibility = Visibility.Visible;

    private void Choose(string? key)
    {
        Key = key;
        shown.Source = ProductPictures.Get(key);
        shown.Visibility = shown.Source is null ? Visibility.Collapsed : Visibility.Visible;
        none.Visibility = key is null ? Visibility.Collapsed : Visibility.Visible;
        all.Visibility = Visibility.Collapsed;
    }
}
