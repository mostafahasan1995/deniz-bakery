using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Gym.Client.Sample;
using Gym.Contracts;
using Gym.Tests.Cafeteria;
using Gym.UI;
using Gym.UI.Updates;

namespace Gym.Tests.Updates;

/// <summary>The small notice about a download: when it shows, what it says, and that it leaves the keyboard alone.</summary>
public sealed class DownloadNoticeTests
{
    private static readonly DateTime Morning = new(2026, 12, 28, 7, 5, 0, DateTimeKind.Utc);

    private static UpdateStatusDto Status(
        string? available = null, long? received = null, bool unfinished = false, DateTime? lastCheck = null, bool installing = false) => new(
        "1.0.0", available, true, received is not null, installing, lastCheck ?? Morning, null, unfinished ? "update_no_connection" : null, null, null,
        received is { } bytes ? new UpdateDownloadDto("1.1.0", bytes, 1000) : null, unfinished ? "1.1.0" : null, Morning.AddDays(1));

    private static DownloadNotice After(params UpdateStatusDto?[] answers)
    {
        var notice = new DownloadNotice();
        foreach (var answer in answers)
        {
            notice.Take(answer);
        }

        return notice;
    }

    [Fact]
    public void It_shows_a_download_from_its_start_or_from_the_middle_and_then_its_end()
    {
        var notice = After(Status());
        Assert.False(notice.IsVisible);
        notice.Take(100, 1000); // the live event
        Assert.Equal((true, DownloadNoticeState.Downloading, (100L, 1000L)), (notice.IsVisible, notice.State, notice.Progress));
        notice.Take(Status(received: 400));
        Assert.Equal((400L, 1000L), notice.Progress);
        notice.Take(Status("1.1.0"));
        Assert.Equal((true, DownloadNoticeState.Ready), (notice.IsVisible, notice.State));
        notice.Take(Status("1.1.0"));
        Assert.True(notice.IsVisible);

        // An app that is opened later: the present state; a release that waits already has its button.
        Assert.Equal(DownloadNoticeState.Downloading, After(Status(received: 400)).State);
        Assert.Equal(DownloadNoticeState.Unfinished, After(Status(unfinished: true)).State);
        Assert.False(After(Status("1.1.0")).IsVisible);
    }

    [Fact]
    public void A_closed_notice_comes_back_only_for_the_end()
    {
        var notice = After(Status(received: 100));
        notice.Close();
        notice.Take(300, 1000);
        notice.Take(Status(received: 500));
        Assert.False(notice.IsVisible);

        notice.Take(Status(unfinished: true));
        Assert.True(notice.IsVisible);
        notice.Close();
        notice.Take(Status(unfinished: true));
        Assert.False(notice.IsVisible);

        // The next look fails too: that is a new end. This time the release arrives.
        notice.Take(Status(unfinished: true, lastCheck: Morning.AddHours(1)));
        Assert.True(notice.IsVisible);
        notice.Close();
        notice.Take(Status("1.1.0"));
        Assert.Equal((true, DownloadNoticeState.Ready), (notice.IsVisible, notice.State));
        notice.Close();
        notice.Take(Status("1.1.0"));
        Assert.False(notice.IsVisible);
    }

    [Fact]
    public void It_can_be_small_while_it_downloads_and_goes_when_nobody_may_see_it()
    {
        var notice = After(Status(received: 100));
        notice.ChangeSize();
        notice.Take(200, 1000);
        Assert.True(notice.IsSmall);
        notice.ChangeSize();
        Assert.False(notice.IsSmall);
        notice.ChangeSize();
        notice.Take(Status("1.1.0"));
        Assert.False(notice.IsSmall);

        Assert.False(After(Status(received: 100), null).IsVisible); // signed out
        Assert.False(After(Status(received: 100), Status("1.1.0", installing: true)).IsVisible);
        Assert.False(After(Status(received: 100), Status()).IsVisible); // taken back by the switch
    }

    [Fact]
    public void The_texts_say_how_far_when_again_and_what_to_check()
    {
        Assert.Equal("0% 43% 99% 100%", string.Join(' ', new long[] { 0, 439, 999, 1000 }.Select(done => UpdateText.Percent(done, 1000))));
        Assert.Equal("0%", UpdateText.Percent(0, 0));
        Assert.Equal("187 of 421 MB", UpdateText.Megabytes(187L << 20, 421L << 20).En);
        Assert.Equal("في تحديث جديد، عم ينزل", UpdateText.Downloading.Ar);

        var now = new DateTime(2026, 12, 28, 7, 5, 0, DateTimeKind.Local);
        UpdateStatusDto Again(DateTime local, string error = "update_no_connection") => Status(unfinished: true) with { NextCheckAt = local.ToUniversalTime(), CheckError = error };
        var today = UpdateText.NotFinished(Again(now.Date.AddHours(8)), now);
        Assert.Equal("The update did not finish downloading. It tries again today at 08:00. Check the internet or the VPN.", today.En);
        Assert.Contains("اليوم", today.Ar, StringComparison.Ordinal);
        Assert.Contains(BidiText.Ltr("08:00"), today.Ar, StringComparison.Ordinal);
        var tomorrow = UpdateText.NotFinished(Again(now.Date.AddDays(1).AddHours(7)), now);
        Assert.Contains("tomorrow at 07:00", tomorrow.En, StringComparison.Ordinal);
        Assert.Contains("غدًا", tomorrow.Ar, StringComparison.Ordinal);
        Assert.DoesNotContain("VPN", UpdateText.NotFinished(Again(now, "update_disk_full"), now).En, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_sample_shows_all_three_states()
    {
        var sample = new SampleGymApi();
        var notice = new DownloadNotice();
        sample.SimulateDownload(196_000_000, 441_000_000);
        notice.Take(await sample.GetUpdateStatusAsync());
        Assert.Equal(DownloadNoticeState.Downloading, notice.State);
        sample.SimulateUnfinishedDownload();
        notice.Take(await sample.GetUpdateStatusAsync());
        Assert.Equal(DownloadNoticeState.Unfinished, notice.State);
        sample.SimulateUpdate("0.9.0");
        notice.Take(await sample.GetUpdateStatusAsync());
        Assert.Equal(DownloadNoticeState.Ready, notice.State);
    }

    [Fact]
    public void It_never_takes_the_keyboard_from_a_sale_being_typed() => Sta.Run(() =>
    {
        var amount = new TextBox { Text = "12" };
        var view = new DownloadNoticeView();
        var page = new StackPanel();
        page.Children.Add(amount);
        page.Children.Add(view);
        FocusManager.SetIsFocusScope(page, true);
        FocusManager.SetFocusedElement(page, amount);

        var notice = After(Status(received: 100));
        var pressed = new List<string>();
        view.SizePressed += (_, _) => pressed.Add("size");
        view.ClosePressed += (_, _) => pressed.Add("close");
        foreach (var status in new[] { Status(received: 400), Status("1.1.0"), Status(unfinished: true) })
        {
            notice.Take(status);
            view.Show(notice);
            Assert.Equal(Visibility.Visible, view.Visibility);
            Assert.Same(amount, FocusManager.GetFocusedElement(page));
        }

        // Nothing in it can get the keyboard, by a press or with Tab, and a press still works.
        var parts = Parts(view).ToList();
        Assert.DoesNotContain(parts.OfType<Control>(), control => control.Focusable);
        var buttons = parts.OfType<Button>().ToList();
        Assert.Equal(2, buttons.Count);
        foreach (var button in buttons)
        {
            Assert.False(button.Focus());
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }

        Assert.Equal(["size", "close"], pressed);
        Assert.Same(amount, FocusManager.GetFocusedElement(page));

        notice.Close();
        view.Refresh();
        Assert.Equal(Visibility.Collapsed, view.Visibility);
    });

    private static IEnumerable<DependencyObject> Parts(DependencyObject parent) =>
        LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>().SelectMany(child => Parts(child).Prepend(child));
}
