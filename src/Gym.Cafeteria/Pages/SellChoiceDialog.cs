using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Gym.Cafeteria.Receipts;
using Gym.Cafeteria.Sales;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Controls;
using Gym.UI.Shell;

namespace Gym.Cafeteria.Pages;

/// <summary>
/// How an item is sold this time (docs/PLAN.md "Selling (Deniz)"): one big button per way. A box or a size is in the cart with
/// that one tap; by weight the scale's number is typed (grams or kilos), as ordered what it is and its price.
/// </summary>
internal static class SellChoiceDialog
{
    private static readonly decimal[] QuickWeights = [0.25m, 0.5m, 1m, 2m];

    /// <param name="typed">Smoke screenshots: a weight in grams already typed.</param>
    public static async Task<SellChoice?> AskAsync(PageContext context, ProductDto product, bool trader, string? typed = null)
    {
        var language = context.Language;
        var ways = product.ActiveOptions;
        SellChoice? result = null;
        ProductOptionDto? chosen = null;
        DialogRequest? request = null;
        var content = new StackPanel();

        var weight = new WeightPanel(product, trader, language) { Visibility = Visibility.Collapsed };
        var custom = new CustomPanel(product, language) { Visibility = Visibility.Collapsed };
        weight.Accepted += (_, _) => request?.PressPrimary?.Invoke();
        custom.Accepted += (_, _) => request?.PressPrimary?.Invoke();

        var buttons = new List<Button>();
        void Choose(ProductOptionDto way)
        {
            chosen = way;
            foreach (var button in buttons)
            {
                Mark(button, ReferenceEquals(button.Tag, way));
            }

            weight.Visibility = way.Kind == ProductOptionKind.Weight ? Visibility.Visible : Visibility.Collapsed;
            custom.Visibility = way.Kind == ProductOptionKind.Custom ? Visibility.Visible : Visibility.Collapsed;
            switch (way.Kind)
            {
                case ProductOptionKind.Weight:
                    weight.Show(way);
                    break;
                case ProductOptionKind.Custom:
                    custom.Show();
                    break;
                default:
                    request?.PressPrimary?.Invoke(); // nothing more to ask
                    break;
            }
        }

        if (ways.Count > 1)
        {
            var grid = new UniformGrid { Columns = Math.Clamp(ways.Count, 2, 3), Margin = new Thickness(-5, 0, -5, 0) };
            foreach (var way in ways)
            {
                var button = WayButton(product, way, trader, language);
                button.Click += (_, _) => Choose(way);
                buttons.Add(button);
                grid.Children.Add(button);
            }

            content.Children.Add(grid);
        }

        content.Children.Add(weight);
        content.Children.Add(custom);
        request = new DialogRequest
        {
            Title = new LocalText(product.NameEn, product.NameAr),
            Message = ways.Count > 1 ? CafeteriaStationText.HowMuch : null,
            Content = content,
            PrimaryText = CafeteriaStationText.AddToOrder,
            Tone = DialogTone.Gold,
            Width = 600,
            OnPrimary = () =>
            {
                result = chosen?.Kind switch
                {
                    null => null,
                    ProductOptionKind.Weight => weight.Read() is { } value ? new SellChoice(chosen, value) : null,
                    ProductOptionKind.Custom => custom.Read() is { } made ? new SellChoice(chosen, Text: made.Text, Price: made.Price) : null,
                    _ => new SellChoice(chosen),
                };
                return Task.FromResult(result is not null);
            },
        };
        if (typed is not null && ways.FirstOrDefault(w => w.Kind == ProductOptionKind.Weight) is { } scale)
        {
            weight.Entry.Text = typed;
            Choose(scale);
        }
        else if (ways.Count == 1)
        {
            Choose(ways[0]);
        }

        await context.Ui.ShowDialogAsync(request).ConfigureAwait(true);
        return result;
    }

    /// <summary>The chosen one of a row of buttons is the bright one.</summary>
    private static void Mark(Button button, bool chosen) => button.SetResourceReference(FrameworkElement.StyleProperty, chosen ? "Button.Primary" : "Button.Secondary");

    /// <summary>The name of the way and its price, big enough for a thumb.</summary>
    private static Button WayButton(ProductDto product, ProductOptionDto way, bool trader, AppLanguage language)
    {
        var name = new TextBlock { FontSize = 17, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
        BidiText.SetText(name, ReceiptLayout.ProductName(way.NameEn, way.NameAr, language));
        var price = SellingRules.PriceFor(trader, way.Price, way.WholesalePrice);
        var detail = new TextBlock
        {
            FontSize = 15, Margin = new Thickness(0, 4, 0, 0), TextAlignment = TextAlignment.Center,
            Text = way.Kind == ProductOptionKind.Custom ? CafeteriaStationText.PriceWrong.For(language)
                : price <= 0 ? CafeteriaStationText.NoPrice.For(language)
                : way.Kind == ProductOptionKind.Weight
                    ? Money.Format(product.PriceCurrency, price, language) + " " + CafeteriaStationText.PerUnit.Format(language, UnitNames.Of(product.Unit, language == AppLanguage.Arabic))
                    : Money.Format(product.PriceCurrency, price, language),
        };
        var button = new Button
        {
            Tag = way, MinHeight = 74, Margin = new Thickness(5), Padding = new Thickness(8),
            Content = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, detail } },
        };
        Mark(button, chosen: false);
        AutomationProperties.SetName(button, ReceiptLayout.ProductName(way.NameEn, way.NameAr, language));
        return button;
    }

    /// <summary>The weight: the field, grams or kilos, quick weights and a number pad; the price follows the typing.</summary>
    private sealed class WeightPanel : Grid
    {
        private readonly ProductDto product;
        private readonly bool trader;
        private readonly AppLanguage language;
        private readonly TextBox box = new() { FlowDirection = FlowDirection.LeftToRight, FontSize = 26, FontWeight = FontWeights.Bold, MaxLength = 9, InputScope = new System.Windows.Input.InputScope { Names = { new System.Windows.Input.InputScopeName(System.Windows.Input.InputScopeNameValue.Number) } } };
        private readonly FormField field;
        private readonly TextBlock price = new() { FontSize = 26, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        private ProductOptionDto? way;

        public WeightPanel(ProductDto product, bool trader, AppLanguage language)
        {
            this.product = product;
            this.trader = trader;
            this.language = language;
            Margin = new Thickness(0, 10, 0, 0);
            Entry.InGrams = product.Unit == ProductUnit.Kilogram;
            field = new FormField { Label = CafeteriaStationText.TypeWeight.For(language), Content = box };
            AutomationProperties.SetName(box, CafeteriaStationText.TypeWeight.For(language));
            price.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Gold");
            ColumnDefinitions.Add(new ColumnDefinition());
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel();
            left.Children.Add(field);
            if (product.Unit == ProductUnit.Kilogram)
            {
                left.Children.Add(UnitRow());
                left.Children.Add(QuickRow());
            }

            left.Children.Add(price);
            Children.Add(left);
            var pad = Pad();
            SetColumn(pad, 2);
            Children.Add(pad);
            box.TextChanged += (_, _) =>
            {
                Entry.Text = box.Text;
                Update();
            };
            box.KeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter)
                {
                    e.Handled = true;
                    Accepted?.Invoke(this, EventArgs.Empty);
                }
            };
        }

        public event EventHandler? Accepted;

        public WeightEntry Entry { get; } = new();

        public void Show(ProductOptionDto chosen)
        {
            way = chosen;
            box.Text = Entry.Text;
            Update();
            _ = Dispatcher.InvokeAsync(() => box.Focus(), System.Windows.Threading.DispatcherPriority.Input);
        }

        public decimal? Read()
        {
            if (Entry.Weight is { } weight)
            {
                return weight;
            }

            field.Error = CafeteriaStationText.WeightWrong.For(language);
            return null;
        }

        private void Update()
        {
            field.Error = null;
            var each = way is null ? 0 : SellingRules.PriceFor(trader, way.Price, way.WholesalePrice);
            price.Text = Entry.Weight is not { } weight || each <= 0 ? " "
                : Money.Format(product.PriceCurrency, SellingRules.WeightPrice(each, weight, product.PriceCurrency, ExchangeRates.Current.RoundingStep), language);
        }

        private UniformGrid UnitRow()
        {
            var row = new UniformGrid { Rows = 1, Margin = new Thickness(-4, 8, -4, 0) };
            foreach (var (grams, text) in new[] { (true, CafeteriaStationText.Grams), (false, CafeteriaStationText.Kilos) })
            {
                var button = new Button { Content = text.For(language), MinHeight = 46, MinWidth = 0, Margin = new Thickness(4, 0, 4, 0) };
                Mark(button, Entry.InGrams == grams);
                button.Click += (_, _) =>
                {
                    Entry.InGrams = grams;
                    foreach (Button other in row.Children)
                    {
                        Mark(other, ReferenceEquals(other, button));
                    }

                    Update();
                    box.Focus();
                };
                row.Children.Add(button);
            }

            return row;
        }

        private UniformGrid QuickRow()
        {
            var row = new UniformGrid { Rows = 1, Margin = new Thickness(-4, 8, -4, 0) };
            foreach (var weight in QuickWeights)
            {
                var button = new Button { Content = Label(weight), MinHeight = 46, MinWidth = 0, Margin = new Thickness(4, 0, 4, 0), Padding = new Thickness(2) };
                button.Click += (_, _) =>
                {
                    Entry.Set(weight);
                    box.Text = Entry.Text;
                };
                row.Children.Add(button);
            }

            return row;
        }

        private string Label(decimal weight) => weight < 1
            ? UnitNames.Quantity(weight * 1000, ProductUnit.Gram, language == AppLanguage.Arabic)
            : UnitNames.Quantity(weight, ProductUnit.Kilogram, language == AppLanguage.Arabic);

        private UniformGrid Pad()
        {
            var pad = new UniformGrid { Columns = 3, Rows = 4, Width = 216, FlowDirection = FlowDirection.LeftToRight };
            foreach (var key in new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", ".", "0", "⌫" })
            {
                var button = new Button { Content = key, FontSize = 20, FontWeight = FontWeights.Bold, MinHeight = 50, MinWidth = 0, Margin = new Thickness(3), Padding = new Thickness(0) };
                if (key == "⌫")
                {
                    AutomationProperties.SetName(button, CafeteriaStationText.Erase.For(language));
                }

                button.Click += (_, _) =>
                {
                    Entry.Press(key);
                    box.Text = Entry.Text;
                    box.CaretIndex = box.Text.Length;
                };
                pad.Children.Add(button);
            }

            return pad;
        }
    }

    /// <summary>As ordered: what it is, and the price agreed.</summary>
    private sealed class CustomPanel : StackPanel
    {
        private readonly ProductDto product;
        private readonly AppLanguage language;
        private readonly TextBox text = new() { MaxLength = SellingRules.OptionTextMaxLength };
        private readonly TextBox price = new() { FlowDirection = FlowDirection.LeftToRight, MaxLength = 15, FontSize = 20, FontWeight = FontWeights.Bold };
        private readonly FormField priceField;

        public CustomPanel(ProductDto product, AppLanguage language)
        {
            this.product = product;
            this.language = language;
            Margin = new Thickness(0, 10, 0, 0);
            AutomationProperties.SetName(text, CafeteriaStationText.OrderedAs.For(language));
            AutomationProperties.SetName(price, CafeteriaStationText.AgreedPrice.For(language));
            Children.Add(new FormField { Label = CafeteriaStationText.OrderedAs.For(language), Content = text });
            priceField = new FormField { Label = CafeteriaStationText.AgreedPrice.For(language), Content = price, Margin = new Thickness(0, 10, 0, 0) };
            Children.Add(priceField);
            price.KeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter)
                {
                    e.Handled = true;
                    Accepted?.Invoke(this, EventArgs.Empty);
                }
            };
        }

        public event EventHandler? Accepted;

        public void Show() => _ = Dispatcher.InvokeAsync(() => text.Focus(), System.Windows.Threading.DispatcherPriority.Input);

        public (string? Text, decimal Price)? Read()
        {
            var typed = Money.Parse(product.PriceCurrency, price.Text);
            priceField.Error = typed is > 0 ? null : CafeteriaStationText.PriceWrong.For(language);
            return typed is > 0 ? (string.IsNullOrWhiteSpace(text.Text) ? null : text.Text.Trim(), typed.Value) : null;
        }
    }
}
