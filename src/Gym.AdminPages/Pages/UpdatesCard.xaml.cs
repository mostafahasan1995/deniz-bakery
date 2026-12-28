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

    public static LocalText Checking { get; } = new("Checking and downloading…", "جارٍ التحقق والتنزيل…");

    /// <summary>{0} = the version.</summary>
    public static LocalText UpToDate { get; } = new("Version {0} is installed. No newer version is ready.", "النسخة {0} مثبّتة. لا توجد نسخة أحدث جاهزة.");

    public static LocalText Ready { get; } = new("Version {0} is ready. Press the update button in the menu.", "النسخة {0} جاهزة. اضغط زر التحديث في القائمة.");

    public static LocalText LastCheck { get; } = new("Last check: {0}", "آخر تحقّق: {0}");

    public static LocalText NeverChecked { get; } = new("Not checked yet.", "لم يتم التحقق بعد.");

    /// <summary>{0} = the date and time of the last update.</summary>
    public static LocalText LastUpdate { get; } = new("Last update, {0}:", "آخر تحديث، {0}:");

    public static LocalText Time { get; } = new("Look for a new version every day at", "البحث عن نسخة جديدة كل يوم الساعة");

    public static LocalText Addresses { get; } = new("Update addresses", "عناوين التحديث");

    public static LocalText AddressesHint { get; } = new(
        "One per line, tried in this order. Only versions approved for this system are accepted, from any address.",
        "عنوان في كل سطر، وتُجرَّب بهذا الترتيب. تُقبل فقط النسخ المعتمدة لهذا النظام، من أي عنوان.");

    public static LocalText UseDefault { get; } = new("Use the default addresses", "العناوين الافتراضية");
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
    }

    public async Task LoadAsync(PageContext page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        context = page;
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

    public void ApplyLanguage()
    {
        ShowStatus();
        AddressField.Error = null;
    }

    private void FillForm()
    {
        if (settings is not { } s)
        {
            return;
        }

        var times = BackupTimes.Choices(s.Time).Select(t => new Choice(t, BackupTimes.Format(t))).ToList();
        TimeBox.ItemsSource = times;
        TimeBox.SelectedItem = times.First(c => Equals(c.Value, new TimeOnly(s.Time.Hour, s.Time.Minute)));
        AddressBox.Text = string.Join(Environment.NewLine, s.Addresses);
        AddressField.Error = null;
    }

    private void ShowStatus()
    {
        if (status is not { } s || context is null)
        {
            return;
        }

        var language = context.Language;
        CheckButton.IsEnabled = s.IsOn && !s.IsChecking && !s.IsInstalling;
        StateText.Text = !s.IsOn ? UpdateText.NoKey.For(language)
            : s.IsInstalling ? UpdateText.Updating.For(language)
            : s.IsChecking ? UpdatesText.Checking.For(language)
            : s.AvailableVersion is { } version ? UpdateText.With(UpdatesText.Ready, version).For(language)
            : UpdateText.With(UpdatesText.UpToDate, s.CurrentVersion).For(language);
        CheckText.Text = s.LastCheckAt is { } at
            ? BidiText.FixNumbers(UpdatesText.LastCheck.Format(language, DateText.DateAndTime(at, language)), language)
              + (s.CheckError is { } error ? " · " + UpdateText.ForCode(error).For(language) : "")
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

    /// <summary>A check can download both setups: asks every 2 seconds until it is over, while the page is on screen.</summary>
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
                await Task.Delay(TimeSpan.FromSeconds(2), ct).ConfigureAwait(true);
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
        if (context is not { } page || TimeBox.SelectedItem is not Choice { Value: TimeOnly time })
        {
            return;
        }

        SaveButton.IsEnabled = false;
        AddressField.Error = null;
        try
        {
            var addresses = AddressBox.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            settings = await page.Api.SaveUpdateSettingsAsync(new SaveUpdateSettingsRequest(time, addresses)).ConfigureAwait(true);
            FillForm();
            page.Ui.Toast(CommonText.SettingsSaved);
        }
        catch (GymApiException ex) when (ex.Code == "update_address_invalid")
        {
            AddressField.Error = UpdateText.AddressInvalid.For(page.Language);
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

    private void OnDefaultClick(object sender, RoutedEventArgs e)
    {
        if (settings is { } s)
        {
            AddressBox.Text = string.Join(Environment.NewLine, s.DefaultAddresses);
        }
    }
}
