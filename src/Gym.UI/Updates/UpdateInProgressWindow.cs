using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gym.Updates;

namespace Gym.UI.Updates;

/// <summary>
/// An app that is started while a setup replaces the files of this PC says so and closes: it would hold files open, or run
/// half of the old and half of the new version.
/// </summary>
public sealed class UpdateInProgressWindow : Window
{
    private static readonly TimeSpan Shown = TimeSpan.FromSeconds(6);

    private UpdateInProgressWindow(AppLanguage language)
    {
        Title = "دينيز";
        FlowDirection = language.ToFlowDirection();
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(StyleProperty, "Window.TitanFit");
        var text = new TextBlock { Text = UpdateText.InProgress.For(language), Width = 420, Margin = new Thickness(32), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        text.SetResourceReference(StyleProperty, "Text.Strong");
        Content = text;
        var timer = new DispatcherTimer { Interval = Shown };
        timer.Tick += (_, _) => Close();
        timer.Start();
    }

    /// <summary>True when the app must not start now (the message was shown).</summary>
    internal static bool ShowIfUpdating(Application app, AppLanguage language)
    {
        if (!StationFiles.IsUpdating(AppFolder, DateTimeOffset.Now))
        {
            return false;
        }

        app.Run(new UpdateInProgressWindow(language));
        return true;
    }

    /// <summary>The program folder of the installation: the apps are in {app}\Reception, {app}\Cafeteria and {app}\Admin.</summary>
    internal static string AppFolder => System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, ".."));

    /// <summary>Everything on one PC: the server's own setup also replaces the Cashier, so its update closes this app.</summary>
    internal static bool IsServerPc => System.IO.File.Exists(System.IO.Path.Combine(AppFolder, "Server", "Gym.Api.exe"));
}
