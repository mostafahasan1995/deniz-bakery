using System.Windows;
using System.Windows.Controls;
using Gym.Admin.Controls;
using Gym.Admin.Logic;
using Gym.Client;
using Gym.Contracts;
using Gym.UI;
using Gym.UI.Shell;
using Gym.UI.Updates;

namespace Gym.Admin.Pages;

public static class UpdatesText
{
    public static LocalText Title { get; } = new("Updates", "التحديثات");

    public static LocalText CheckNow { get; } = new("Check now", "تحقّق الآن");

    public static LocalText Checking { get; } = new("Checking…", "جارٍ التحقق…");

    /// <summary>{0} = the version, here and below.</summary>
    public static LocalText Installed { get; } = new("Installed version: {0}", "النسخة المثبّتة: {0}");

    public static LocalText UpToDate { get; } = new("No newer version is ready.", "لا توجد نسخة أحدث جاهزة.");

    public static LocalText Ready { get; } = new("Version {0} is ready. Press the update button in the menu.", "النسخة {0} جاهزة. اضغط زر التحديث في القائمة.");

    /// <summary>A newer release is out, but the owner's switch is off.</summary>
    public static LocalText NotApproved { get; } = new(
        "Version {0} is out, but not approved yet. It cannot be installed now.",
        "صدرت النسخة {0}، لكن لم تتم الموافقة عليها بعد. لا يمكن تثبيتها الآن.");

    public static LocalText LastCheck { get; } = new("Last check: {0}", "آخر تحقّق: {0}");

    public static LocalText CheckWorked { get; } = new("It worked.", "تم بنجاح.");

    public static LocalText NeverChecked { get; } = new("Not checked yet.", "لم يتم التحقق بعد.");

    /// <summary>{0} = the date and time of the last update.</summary>
    public static LocalText LastUpdate { get; } = new("Last update, {0}:", "آخر تحديث، {0}:");

    public static LocalText Time { get; } = new("Look for a new version at", "البحث عن نسخة جديدة الساعة");

    public static LocalText SecondTime { get; } = new("If that fails, again at", "عند الفشل مرة أخرى الساعة");

    public static LocalText TimeHint { get; } = new(
        "Every day, the server PC's time. Nothing is installed without a press.",
        "كل يوم، بتوقيت جهاز الخادم. لا يُثبَّت شيء بدون ضغط الزر.");
}

/// <summary>The "Updates" card of the settings (permission <c>settings</c>, like the page).</summary>
public partial class UpdatesCard : UserControl
{
    private PageContext? context;
    private UpdateStatusDto? status;
    private UpdateSettingsDto? settings;
    private bool following;

    public UpdatesCard()
    {
        InitializeComponent();
        Loaded += (_, _) => Follow(true);
        Unloaded += (_, _) => Follow(false);
    }

    /// <summary>The live events of a download, while the card is on screen.</summary>
    private void Follow(bool on)
    {
        if (context is not { } page)
        {
            return;
        }

        page.Live.UpdateDownload -= OnUpdateDownload;
        if (on)
        {
            page.Live.UpdateDownload += OnUpdateDownload;
        }
    }

    /// <summary>A download that the server began by itself: the card follows it like one after "Check now".</summary>
    private void OnUpdateDownload(UpdateDownloadEvent update) =>
        _ = Dispatcher.InvokeAsync(async () =>
        {
            if (following || update.IsOver || !IsVisible || context is not { } page)
            {
                return;
            }

            try
            {
                status = await page.Api.GetUpdateStatusAsync().ConfigureAwait(true);
                ShowStatus();
                await FollowCheckAsync(CancellationToken.None).ConfigureAwait(true);
            }
            catch (Exception ex) when (ex is GymApiException or System.Net.Http.HttpRequestException or TaskCanceledException)
            {
                // The next event asks again.
            }
        });

    public async Task LoadAsync(PageContext page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        context = page;
        Follow(IsLoaded);
        try
        {
            settings = await page.Api.GetUpdateSettingsAsync(ct).ConfigureAwait(true);
            status = await page.Api.GetUpdateStatusAsync(ct).ConfigureAwait(true);
        }
        catch (GymApiException)
        {
            // An older server, or no answer: the rest of the page stays usable.
            Visibility = Visibility.Collapsed;
            return;
        }

        Visibility = Visibility.Visible;
        FillForm();
        ShowStatus();
        if (status.IsChecking)
        {
            await FollowCheckAsync(ct).ConfigureAwait(true);
        }
    }

    public void ApplyLanguage() => ShowStatus();

    private void FillForm()
    {
        if (settings is not { } s)
        {
            return;
        }

        FillTimes(TimeBox, s.Time);
        FillTimes(SecondBox, s.SecondTime);
    }

    private static void FillTimes(ComboBox box, TimeOnly time)
    {
        var times = BackupTimes.Choices(time).Select(t => new Choice(t, BackupTimes.Format(t))).ToList();
        box.ItemsSource = times;
        box.SelectedItem = times.First(c => Equals(c.Value, new TimeOnly(time.Hour, time.Minute)));
    }

    private void ShowStatus()
    {
        if (status is not { } s || context is null)
        {
            return;
        }

        var language = context.Language;
        CheckButton.IsEnabled = s.IsOn && !s.IsChecking && !s.IsInstalling;
        VersionText.Text = UpdateText.With(UpdatesText.Installed, s.CurrentVersion).For(language);
        StateText.Text = !s.IsOn ? UpdateText.NoKey.For(language)
            : s.IsInstalling ? UpdateText.Updating.For(language)
            : s.Download is not null ? UpdateText.Downloading.For(language)
            : s.IsChecking ? UpdatesText.Checking.For(language)
            : s.UnfinishedVersion is not null ? UpdateText.NotFinished(s, DateTime.Now).For(language)
            : s.NotApprovedVersion is { } waiting ? UpdateText.With(UpdatesText.NotApproved, waiting).For(language)
            : s.AvailableVersion is { } version ? UpdateText.With(UpdatesText.Ready, version).For(language)
            : UpdatesText.UpToDate.For(language);
        DownloadPanel.Visibility = s.Download is not null ? Visibility.Visible : Visibility.Collapsed;
        if (s.Download is { } download)
        {
            DownloadLine.Show(download.Received, download.Total);
            DownloadText.Text = UpdateText.Percent(download.Received, download.Total) + " · " + UpdateText.Megabytes(download.Received, download.Total).For(language);
        }

        CheckText.Text = s.LastCheckAt is { } at
            ? BidiText.FixNumbers(UpdatesText.LastCheck.Format(language, DateText.DateAndTime(at, language)), language)
              + (s.UnfinishedVersion is not null ? "" // said above
                  : " · " + (s.CheckError is { } error ? UpdateText.ForCode(error) : UpdatesText.CheckWorked).For(language))
            : UpdatesText.NeverChecked.For(language);
        ResultText.Text = s.LastResult is { } last
            ? BidiText.FixNumbers(UpdatesText.LastUpdate.Format(language, DateText.DateAndTime(last.At, language)), language)
              + " " + UpdateText.With(UpdateText.ForOutcome(last.Outcome), last.To).For(language)
              + (last.ErrorCode is "update_disk_full" ? " " + UpdateText.DiskFull.For(language) : "")
            : "";
        ResultText.Visibility = ResultText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnCheckClick(object sender, RoutedEventArgs e)
    {
        if (context is not { } page)
        {
            return;
        }

        CheckButton.IsEnabled = false;
        try
        {
            status = await page.Api.CheckForUpdateAsync().ConfigureAwait(true);
            ShowStatus();
            await FollowCheckAsync(CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is GymApiException or System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            page.Ui.ShowError(ex);
            ShowStatus();
        }
    }

    /// <summary>A check can download both setups: asks every second until it is over, while the page is on screen.</summary>
    private async Task FollowCheckAsync(CancellationToken ct)
    {
        if (following || context is not { } page)
        {
            return;
        }

        following = true;
        try
        {
            while (status is { IsChecking: true } && !page.IsSample && IsVisible)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), ct).ConfigureAwait(true);
                status = await page.Api.GetUpdateStatusAsync(ct).ConfigureAwait(true);
                ShowStatus();
            }
        }
        finally
        {
            following = false;
        }
    }

    private async void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (context is not { } page || TimeBox.SelectedItem is not Choice { Value: TimeOnly time }
            || SecondBox.SelectedItem is not Choice { Value: TimeOnly second })
        {
            return;
        }

        SaveButton.IsEnabled = false;
        try
        {
            settings = await page.Api.SaveUpdateSettingsAsync(new SaveUpdateSettingsRequest(time, second)).ConfigureAwait(true);
            FillForm();
            page.Ui.Toast(CommonText.SettingsSaved);
        }
        catch (Exception ex) when (ex is GymApiException or System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            page.Ui.ShowError(ex);
        }
        finally
        {
            SaveButton.IsEnabled = true;
        }
    }
}
