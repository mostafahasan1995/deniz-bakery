using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Gym.UI.Station;

/// <summary>One item on a refund form: its name, how many come back, and whether they are damaged.</summary>
public sealed class RefundLineRow
{
    private readonly RefundableLine line;
    private readonly CheckBox damaged;

    /// <param name="line">The item and how many are left to refund.</param>
    /// <param name="language">The language of the form.</param>
    /// <param name="quantity">A quantity already filled in, up to what is left.</param>
    public RefundLineRow(RefundableLine line, AppLanguage language, int quantity = 0)
    {
        ArgumentNullException.ThrowIfNull(line);
        this.line = line;
        var title = language == AppLanguage.Arabic ? line.NameAr : line.NameEn;
        title = string.IsNullOrWhiteSpace(title) ? (line.NameEn.Length > 0 ? line.NameEn : line.NameAr) : title;
        var name = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        name.SetResourceReference(FrameworkElement.StyleProperty, "Text.Strong");
        BidiText.SetText(name, title);
        var left = new TextBlock
        {
            Text = line.Left == 0 ? RefundText.AlreadyRefunded.For(language) : RefundText.Left.Format(language, NumberText.Format(line.Left)),
            TextWrapping = TextWrapping.Wrap,
        };
        left.SetResourceReference(FrameworkElement.StyleProperty, "Text.Caption");
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(name);
        texts.Children.Add(left);
        Quantity = new TextBox
        {
            Width = 84, Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight, MaxLength = 5,
            IsEnabled = line.Left > 0,
        };
        AutomationProperties.SetName(Quantity, title);
        Fill(quantity);
        damaged = new CheckBox { Content = RefundText.Damaged.For(language), IsEnabled = line.Left > 0, VerticalAlignment = VerticalAlignment.Center };
        var view = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(damaged, Dock.Right);
        DockPanel.SetDock(Quantity, Dock.Right);
        view.Children.Add(damaged);
        view.Children.Add(Quantity);
        view.Children.Add(texts);
        View = view;
    }

    public UIElement View { get; }

    public TextBox Quantity { get; }

    public RefundLineInput Input => new(line, Quantity.Text, damaged.IsChecked == true);

    /// <summary>All that is left of the item.</summary>
    public void FillAll() => Fill(line.Left);

    private void Fill(int quantity) =>
        Quantity.Text = Math.Min(quantity, line.Left) is > 0 and var value ? value.ToString(CultureInfo.InvariantCulture) : "";
}
