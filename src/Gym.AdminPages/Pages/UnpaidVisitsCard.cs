using System.Windows;
using System.Windows.Controls;
using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.UI;
using Gym.UI.Controls;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>
/// The notice of the day's first opening (Admin and Reception): how many attend without renewing, by days, and "Show the list".
/// </summary>
internal static class UnpaidVisitsNotice
{
    public static DailyNoticeSource Source { get; } = new(UnpaidVisitsPage.Id, LoadAsync);

    /// <summary>Null when nobody attends without renewing.</summary>
    public static async Task<DailyNotice?> LoadAsync(PageContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var members = await context.Api.GetUnpaidVisitsAsync().ConfigureAwait(true);
        return members.Count == 0
            ? null
            : new DailyNotice(
                FinanceUi.Both(l => BidiText.FixNumbers(UnpaidVisitsText.TitleCount.Format(l, NumberText.Format(members.Count)), l)),
                FinanceUi.Both(l => UnpaidGroups.Summary(members, l)));
    }
}

/// <summary>The dashboard's line "Attending without renewing: 5" with "Show the list". Hidden when there is nobody.</summary>
public sealed class UnpaidVisitsCard : Border
{
    public UnpaidVisitsCard()
    {
        Visibility = Visibility.Collapsed;
        CornerRadius = new CornerRadius(18);
        BorderThickness = new Thickness(1);
        Padding = new Thickness(16, 10, 16, 10);
        Margin = new Thickness(0, 0, 0, 14);
        SetResourceReference(BackgroundProperty, "Brush.WarningSoft");
        SetResourceReference(BorderBrushProperty, "Brush.WarningLine");
    }

    /// <summary>Draws the card for <paramref name="count"/> members; the button only for a login that may open the list.</summary>
    public void Show(PageContext context, int count)
    {
        ArgumentNullException.ThrowIfNull(context);
        Child = null;
        Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (count == 0)
        {
            return;
        }

        var language = context.Language;
        var line = new DockPanel();
        var icon = new Icon { Data = UiIcons.Users, Size = 22, VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(Icon.ForegroundProperty, "Brush.Warning");
        DockPanel.SetDock(icon, Dock.Left);
        line.Children.Add(icon);
        if (ShellNavigation.Find(context, [UnpaidVisitsPage.Id]) is { } page && (context.App.CanOpenPage?.Invoke(page.Id, context.Session.Access) ?? true))
        {
            var open = new Button { Content = SyncText.ShowList.For(language), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            open.SetResourceReference(StyleProperty, "Button.Secondary");
            open.Click += (_, _) => ShellNavigation.Go(this, context, page);
            DockPanel.SetDock(open, Dock.Right);
            line.Children.Add(open);
        }

        var title = new TextBlock
        {
            Text = BidiText.FixNumbers(UnpaidVisitsText.TitleCount.Format(language, NumberText.Format(count)), language),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
        };
        title.SetResourceReference(StyleProperty, "Text.Strong");
        line.Children.Add(title);
        Child = line;
    }
}
