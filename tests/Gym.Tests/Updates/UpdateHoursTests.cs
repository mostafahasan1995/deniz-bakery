using System.Net;
using Gym.Client;
using Gym.Client.Sample;
using Gym.Contracts;
using Gym.UI;
using Gym.UI.Updates;
using Gym.Updates;

namespace Gym.Tests.Updates;

/// <summary>The hours of the update button: the rule, the settings file (also the times of the looks), the open app; and the pace of a download.</summary>
public sealed class UpdateHoursTests
{
    private static readonly DateTime Now = new(2026, 12, 28, 6, 0, 0, DateTimeKind.Utc);

    private static TimeOnly At(string time) => TimeOnly.Parse(time, System.Globalization.CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("00:00", "07:00", "00:00:00", true)]
    [InlineData("00:00", "07:00", "03:30:00", true)]
    [InlineData("00:00", "07:00", "06:59:59", true)]
    [InlineData("00:00", "07:00", "07:00:00", false)]
    [InlineData("00:00", "07:00", "12:00:00", false)]
    [InlineData("00:00", "07:00", "23:59:59", false)]
    [InlineData("09:00", "17:30", "08:59:59", false)]
    [InlineData("09:00", "17:30", "09:00:00", true)]
    [InlineData("09:00", "17:30", "17:29:59", true)]
    [InlineData("09:00", "17:30", "17:30:00", false)]
    [InlineData("22:00", "06:00", "21:59:59", false)]
    [InlineData("22:00", "06:00", "22:00:00", true)]
    [InlineData("22:00", "06:00", "00:00:00", true)]
    [InlineData("22:00", "06:00", "05:59:59", true)]
    [InlineData("22:00", "06:00", "06:00:00", false)]
    [InlineData("22:00", "00:00", "23:59:59", true)]
    [InlineData("22:00", "00:00", "00:00:00", false)]
    [InlineData("00:00", "00:00", "00:00:00", true)]
    [InlineData("09:00", "09:00", "08:59:59", true)]
    [InlineData("09:00", "09:00", "09:00:00", true)]
    public void The_button_works_from_the_first_time_until_the_second(string from, string until, string time, bool expected) =>
        Assert.Equal(expected, new ButtonHours(At(from), At(until)).Contains(At(time)));

    [Theory]
    [InlineData("00:00", "07:00", "06:59:30", 30)]
    [InlineData("00:00", "07:00", "07:00:00", 17 * 3600)]
    [InlineData("00:00", "07:00", "00:00:00", 7 * 3600)]
    [InlineData("22:00", "06:00", "23:00:00", 7 * 3600)]
    [InlineData("22:00", "06:00", "21:00:00", 3600)]
    [InlineData("09:00", "09:00", "10:00:00", null)]
    public void The_apps_learn_when_the_button_comes_or_goes(string from, string until, string time, int? seconds) =>
        Assert.Equal(seconds, (int?)new ButtonHours(At(from), At(until)).UntilChange(At(time))?.TotalSeconds);

    [Theory]
    [InlineData("{}", "07:00", "08:00", "00:00", "07:00")]
    [InlineData("""{ "time": "05:15", "dailyTime": "05:15:00", "addresses": ["https://a.example.com/"] }""", "05:15", "06:15", "00:00", "07:00")]
    [InlineData("""{ "buttonFrom": "22:00", "buttonUntil": "06:30" }""", "07:00", "08:00", "22:00", "06:30")]
    [InlineData("""{ "time": "23:30", "buttonFrom": "25:00", "buttonUntil": "" }""", "23:30", "00:30", "00:00", "07:00")]
    [InlineData("""{ "time": "07:00", "secondTime": "12:30" }""", "07:00", "12:30", "00:00", "07:00")]
    public void A_settings_file_of_an_earlier_build_has_the_default_times(string json, string time, string second, string from, string until)
    {
        var folder = Directory.CreateTempSubdirectory("gym-update-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, UpdateSettings.FileName), json);
            var settings = UpdateSettings.Load(folder);
            Assert.Equal((new LookTimes(At(time), At(second)), new ButtonHours(At(from), At(until))), (settings.LookTimes, settings.ButtonHours));

            settings.Save(folder);
            var again = UpdateSettings.Load(folder);
            Assert.Equal((settings.LookTimes, settings.ButtonHours), (again.LookTimes, again.ButtonHours));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // The open app

    private static UpdateStatusDto Status(bool outside, int? seconds, string? version = "1.1.0", bool installing = false) =>
        new("1.0.0", version, true, false, installing, null, null, null, null, outside, seconds);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_button_comes_and_goes_while_the_app_is_open(bool outside)
    {
        var hours = new UpdateButtonHours();
        hours.Take(Status(outside, 90), Now);
        Assert.Equal(!outside, UpdateButtonHours.Shows(hours.Status));
        Assert.False(hours.Turn(Now.AddSeconds(89)));
        Assert.Equal(!outside, UpdateButtonHours.Shows(hours.Status));

        // Without a new answer of the server; it happens once.
        Assert.True(hours.Turn(Now.AddSeconds(90)));
        Assert.Equal(outside, UpdateButtonHours.Shows(hours.Status));
        Assert.False(hours.Turn(Now.AddHours(1)));

        // The next answer decides again.
        hours.Take(Status(!outside, 3600), Now.AddSeconds(91));
        Assert.Equal(outside, UpdateButtonHours.Shows(hours.Status));
        Assert.Equal(Now.AddSeconds(91 + 3600), hours.ChangesAt);
    }

    [Fact]
    public void Always_never_ends_and_a_running_update_stays_on_screen()
    {
        var hours = new UpdateButtonHours();
        hours.Take(Status(false, null), Now);
        Assert.False(hours.Turn(Now.AddYears(1)));
        Assert.True(UpdateButtonHours.Shows(hours.Status));

        Assert.True(UpdateButtonHours.Shows(Status(true, 60, installing: true)));
        Assert.False(UpdateButtonHours.Shows(Status(false, 60, version: null)));
        Assert.False(UpdateButtonHours.Shows(null));
        hours.Take(null, Now);
        Assert.False(hours.Turn(Now.AddYears(1)));
    }

    [Fact]
    public async Task The_sample_refuses_the_button_outside_the_hours_but_not_the_manager()
    {
        var sample = new SampleGymApi();
        sample.SimulateUpdate("0.9.0", outsideHours: true);
        var refused = await Assert.ThrowsAsync<GymApiException>(() => sample.StartUpdateAsync(new StartUpdateRequest("0.9.0")));
        Assert.Equal((HttpStatusCode.Conflict, UpdateErrors.OutsideHours), (refused.StatusCode, refused.Code));
        Assert.Equal(UpdateText.OutsideHours.For(AppLanguage.Arabic), ErrorText.Describe(refused, AppLanguage.Arabic));
        Assert.True((await sample.StartUpdateAtAnyHourAsync(new StartUpdateRequest("0.9.0"))).IsInstalling);
    }

    // The pace

    /// <summary>A line that gives <paramref name="lineSpeed"/> bytes a second: the seconds and the bytes of every piece.</summary>
    private static List<(double At, long Bytes)> Run(TransferPace pace, double lineSpeed, double seconds)
    {
        const int Piece = 65536;
        var pieces = new List<(double, long)>();
        for (var at = Piece / lineSpeed; at < seconds; at += Piece / lineSpeed)
        {
            pieces.Add((at, Piece));
            at += pace.WaitAfter(Piece, TimeSpan.FromSeconds(at)).TotalSeconds;
        }

        return pieces;
    }

    private static double Speed(List<(double At, long Bytes)> pieces, double from, double until) =>
        pieces.Where(p => p.At >= from && p.At < until).Sum(p => p.Bytes) / (until - from);

    [Theory]
    [InlineData(500_000, 250_000)]
    [InlineData(4_000_000, 2_000_000)]
    [InlineData(100_000_000, TransferPace.MaxDownload / 2)]
    [InlineData(40_000, TransferPace.MinDownload)] // not less: half of a very slow line would never end
    public void A_download_leaves_half_of_the_line_to_the_gym(double line, double expected)
    {
        var pieces = Run(new TransferPace(TransferPace.MaxDownload, shareLine: true), line, 305);
        Assert.InRange(Speed(pieces, 0, 5), 0, TransferPace.MaxDownload * 1.05);
        Assert.InRange(Speed(pieces, 5, 305), expected * 0.9, expected * 1.1);
    }

    [Fact]
    public void Checking_a_file_does_not_take_the_whole_disk()
    {
        var pieces = Run(new TransferPace(TransferPace.MaxCheck, shareLine: false), 500_000_000, 10);
        Assert.InRange(Speed(pieces, 0, 10), TransferPace.MaxCheck * 0.95, TransferPace.MaxCheck * 1.05);
    }

    [Fact]
    public void After_a_pause_of_the_line_it_does_not_catch_up_at_full_speed()
    {
        var pace = new TransferPace(1_000_000, shareLine: false);
        Assert.Equal(TimeSpan.FromSeconds(1), pace.WaitAfter(1_000_000, TimeSpan.Zero));

        // A minute of nothing makes up for two seconds, not for sixty.
        Assert.Equal(TimeSpan.Zero, pace.WaitAfter(1_000_000, TimeSpan.FromSeconds(60)));
        Assert.Equal(TimeSpan.Zero, pace.WaitAfter(1_000_000, TimeSpan.FromSeconds(60)));
        Assert.Equal(TimeSpan.FromSeconds(1), pace.WaitAfter(1_000_000, TimeSpan.FromSeconds(60)));
    }
}
