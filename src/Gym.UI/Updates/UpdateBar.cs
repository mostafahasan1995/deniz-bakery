using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Gym.UI.Controls;

namespace Gym.UI.Updates;

/// <summary>
/// The notice above everything (login screen, pages and dialogs): this PC updates in two minutes, with Now and Later; the
/// update waits for open work; or the server restarts in a moment (no buttons).
/// </summary>
public sealed class UpdateBar : Border
{
    private readonly TextBlock text;
    private readonly Button now;
    private readonly Button later;

    public UpdateBar()
    {
        Visibility = Visibility.Collapsed;
        BorderThickness = new Thickness(0, 0, 0, 1);
        Padding = new Thickness(18, 4, 18, 4);
        MinHeight = 44;
        SetResourceReference(BackgroundProperty, "Brush.Tinted");
        SetResourceReference(BorderBrushProperty, "Brush.TintedLine");

        var icon = new Icon { Data = UiIcons.Sync, Size = 20, VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(Icon.ForegroundProperty, "Brush.Accent");
        text = new TextBlock { FontSize = 15, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        text.SetResourceReference(StyleProperty, "Text.Strong");
        now = MakeButton("Button.Secondary");
        now.Click += (_, _) => NowPressed?.Invoke(this, EventArgs.Empty);
        later = MakeButton("Button.Ghost");
        later.Click += (_, _) => LaterPressed?.Invoke(this, EventArgs.Empty);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0) };
        buttons.Children.Add(now);
        buttons.Children.Add(later);

        var row = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(buttons, Dock.Right);
        row.Children.Add(icon);
        row.Children.Add(buttons);
        row.Children.Add(text);
        Child = row;
        AutomationProperties.SetLiveSetting(text, AutomationLiveSetting.Polite);
    }

    internal event EventHandler? NowPressed;

    internal event EventHandler? LaterPressed;

    internal void Hide() => Visibility = Visibility.Collapsed;

    internal void ShowText(LocalText message, bool withButtons, params string[] values)
    {
        var language = UiLanguage.Current;
        text.Text = message.Format(language, values.Select(value => language == AppLanguage.Arabic ? BidiText.Ltr(value) : value).ToArray<object?>());
        now.Content = UpdateText.Now.For(language);
        later.Content = UpdateText.Later.For(language);
        now.Visibility = later.Visibility = withButtons ? Visibility.Visible : Visibility.Collapsed;
        Visibility = Visibility.Visible;
    }

    /// <summary>"1:45".</summary>
    internal static string Clock(TimeSpan left) => string.Create(CultureInfo.InvariantCulture, $"{(int)left.TotalMinutes}:{left.Seconds:00}");

    private static Button MakeButton(string style)
    {
        var button = new Button { MinHeight = 36, MinWidth = 88, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(8, 0, 0, 0) };
        button.SetResourceReference(StyleProperty, style);
        return button;
    }
}
