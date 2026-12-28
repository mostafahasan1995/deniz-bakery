using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Gym.UI.Controls;

namespace Gym.UI.Updates;

/// <summary>A thin progress bar: the part that is done in the accent colour.</summary>
public sealed class ProgressLine : Border
{
    private readonly ColumnDefinition done = new() { Width = new GridLength(0, GridUnitType.Star) };
    private readonly ColumnDefinition rest = new() { Width = new GridLength(1, GridUnitType.Star) };

    public ProgressLine()
    {
        Height = 8;
        CornerRadius = new CornerRadius(4);
        BorderThickness = new Thickness(1);
        SetResourceReference(BackgroundProperty, "Brush.Inset");
        SetResourceReference(BorderBrushProperty, "Brush.InsetLine");
        var fill = new Border { CornerRadius = new CornerRadius(3) };
        fill.SetResourceReference(BackgroundProperty, "Brush.Accent");
        var row = new Grid();
        row.ColumnDefinitions.Add(done);
        row.ColumnDefinitions.Add(rest);
        row.Children.Add(fill);
        Child = row;
    }

    /// <summary>0 to 1.</summary>
    internal double Share => done.Width.Value;

    public void Show(long received, long total)
    {
        var share = total <= 0 ? 0 : Math.Clamp((double)received / total, 0, 1);
        done.Width = new GridLength(share, GridUnitType.Star);
        rest.Width = new GridLength(1 - share, GridUnitType.Star);
    }
}

/// <summary>
/// The small notice in the sidebar, above the update button: a new release is being downloaded (bar, percent, MB), it is
/// ready, or it did not finish. In the sidebar it covers nothing and moves nothing on the page, and it never takes the
/// keyboard: a scan or an amount being typed goes on.
/// </summary>
public sealed class DownloadNoticeView : Border
{
    private readonly TextBlock percent;
    private readonly TextBlock text;
    private readonly TextBlock megabytes;
    private readonly ProgressLine line;
    private readonly Button size;
    private readonly Button close;
    private readonly Icon sizeIcon;
    private DownloadNotice? notice;

    public DownloadNoticeView()
    {
        Visibility = Visibility.Collapsed;
        Focusable = false;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(14);
        Padding = new Thickness(10, 6, 10, 10);
        SetResourceReference(BackgroundProperty, "Brush.Inset");
        SetResourceReference(BorderBrushProperty, "Brush.AccentLine");

        percent = MakeText("Text.Strong", 15);
        percent.VerticalAlignment = VerticalAlignment.Center;
        text = MakeText("Text.Strong", 13);
        text.TextWrapping = TextWrapping.Wrap;
        text.TextTrimming = TextTrimming.None;
        text.Margin = new Thickness(0, 2, 0, 0);
        AutomationProperties.SetLiveSetting(text, AutomationLiveSetting.Polite);
        megabytes = MakeText("Text.Caption", 12);
        megabytes.Margin = new Thickness(0, 6, 0, 0);
        line = new ProgressLine { Margin = new Thickness(0, 8, 0, 0) };

        (size, sizeIcon) = MakeButton();
        size.Click += (_, _) => SizePressed?.Invoke(this, EventArgs.Empty);
        (close, var closeIcon) = MakeButton();
        closeIcon.Data = UiIcons.Close;
        close.Click += (_, _) => ClosePressed?.Invoke(this, EventArgs.Empty);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(size);
        buttons.Children.Add(close);

        var icon = new Icon { Data = UiIcons.Sync, Size = 18, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        icon.SetResourceReference(Icon.ForegroundProperty, "Brush.Accent");
        var top = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Right);
        DockPanel.SetDock(icon, Dock.Left);
        top.Children.Add(buttons);
        top.Children.Add(icon);
        top.Children.Add(percent);

        var all = new StackPanel();
        all.Children.Add(top);
        all.Children.Add(text);
        all.Children.Add(line);
        all.Children.Add(megabytes);
        Child = all;
    }

    internal event EventHandler? SizePressed;

    internal event EventHandler? ClosePressed;

    /// <summary>The notice as it is now, in the language on screen.</summary>
    internal void Show(DownloadNotice? next)
    {
        notice = next;
        Refresh();
    }

    internal void Refresh()
    {
        if (notice is not { IsVisible: true } n)
        {
            Visibility = Visibility.Collapsed;
            return;
        }

        var language = UiLanguage.Current;
        var downloading = n.State == DownloadNoticeState.Downloading;
        var (received, total) = n.Progress;
        percent.Text = downloading ? UpdateText.Percent(received, total) : "";
        line.Show(received, total);
        megabytes.Text = UpdateText.Megabytes(received, total).For(language);
        text.Text = n.State switch
        {
            DownloadNoticeState.Downloading => UpdateText.Downloading.For(language),
            DownloadNoticeState.Ready => UpdateText.DownloadReady.For(language),
            _ => UpdateText.NotFinished(n.Unfinished!, DateTime.Now).For(language),
        };

        line.Visibility = When(downloading);
        size.Visibility = When(downloading);
        text.Visibility = When(!n.IsSmall);
        megabytes.Visibility = When(downloading && !n.IsSmall);
        sizeIcon.Data = n.IsSmall ? UiIcons.ChevronUp : UiIcons.ChevronDown;
        SetName(size, n.IsSmall ? UpdateText.Larger : UpdateText.Smaller);
        SetName(close, CommonText.Close);
        Visibility = Visibility.Visible;
    }

    private static Visibility When(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private static void SetName(Button button, LocalText name)
    {
        button.ToolTip = name.Current;
        AutomationProperties.SetName(button, name.Current);
    }

    private static TextBlock MakeText(string style, double fontSize)
    {
        var block = new TextBlock { FontSize = fontSize };
        block.SetResourceReference(StyleProperty, style);
        return block;
    }

    /// <summary>Works with the mouse or a finger, and never gets the keyboard.</summary>
    private static (Button Button, Icon Icon) MakeButton()
    {
        var icon = new Icon { Size = 16 };
        icon.SetResourceReference(Icon.ForegroundProperty, "Brush.TextSecondary");
        var button = new Button { Focusable = false, Content = icon, Width = 34, Height = 34, MinWidth = 34, MinHeight = 34 };
        button.SetResourceReference(StyleProperty, "Button.Clear");
        return (button, icon);
    }
}
