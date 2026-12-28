using System.Xml.Linq;
using Gym.Updates;

namespace Gym.Tests.Updates;

/// <summary>When the server looks, when a station may install, and the task that survives a restart.</summary>
public sealed class UpdateTimingTests
{
    private static readonly LookTimes Times = new(new TimeOnly(7, 0), new TimeOnly(8, 0));
    private static readonly DateTimeOffset Now = At(12, 0);

    private static DateTimeOffset At(int hour, int minute, int day = 28) => new(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(3));

    /// <summary>A look that began and ended at these times.</summary>
    private static CheckState Look(DateTimeOffset started, DateTimeOffset ended, bool good, DateTimeOffset? lastGood = null) => new()
    {
        StartedAt = started, LastTryAt = ended, LastGoodAt = good ? ended : lastGood, Error = good ? null : UpdateErrors.NoConnection,
    };

    private static CheckState Good(DateTimeOffset at) => Look(at, at.AddSeconds(5), good: true);

    /// <summary>The minutes of a day at which the server looks when every look ends as <paramref name="works"/> says.</summary>
    private static List<string> Looks(CheckState state, Func<DateTimeOffset, bool> works, int fromHour = 0, LookTimes? times = null)
    {
        var looks = new List<string>();
        for (var now = At(fromHour, 0).AddSeconds(20); now < At(0, 0, 29); now = now.AddMinutes(1))
        {
            if (CheckSchedule.IsDue(now, times ?? Times, state))
            {
                looks.Add(now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture));
                state = Look(now, now.AddSeconds(10), works(now), state.LastGoodAt);
            }
        }

        return looks;
    }

    [Fact]
    public void The_server_looks_once_a_day_when_the_first_look_works()
    {
        Assert.Equal(["07:00"], Looks(new CheckState(), _ => true));
        Assert.Equal(["07:00"], Looks(Good(At(7, 0, 27)), _ => true));
        Assert.False(CheckSchedule.IsDue(At(6, 59), Times, Good(At(7, 0, 27))));
        Assert.True(CheckSchedule.IsDue(At(7, 0), Times, Good(At(7, 0, 27))));
    }

    [Fact]
    public void A_look_that_failed_is_tried_once_more_and_then_the_next_day()
    {
        Assert.Equal(["07:00", "08:00"], Looks(Good(At(7, 0, 27)), _ => false));
        Assert.Equal(["07:00", "08:00"], Looks(Good(At(7, 0, 27)), now => now.Hour == 8));
        Assert.True(CheckSchedule.IsDue(At(7, 0, 29), Times, Look(At(8, 0), At(8, 1), good: false, At(7, 0, 27))));
    }

    [Theory]
    [InlineData(7, "07:00 08:00")] // on at 07:00 and 20 seconds: the first time is still now
    [InlineData(10, "")]
    [InlineData(23, "")]
    public void A_pc_that_was_off_at_both_times_waits_for_the_next_day(int startHour, string expected)
    {
        var looks = Looks(Look(At(8, 0, 27), At(8, 1, 27), good: false), _ => false, startHour);
        Assert.Equal(expected, string.Join(' ', looks));
    }

    [Fact]
    public void A_pc_that_was_off_at_the_first_time_only_looks_at_the_second()
    {
        var state = Good(At(7, 0, 27));
        Assert.False(CheckSchedule.IsDue(At(7, 20), Times, state));
        Assert.False(CheckSchedule.IsDue(At(7, 59), Times, state));
        Assert.True(CheckSchedule.IsDue(At(8, 0), Times, state));
        Assert.False(CheckSchedule.IsDue(At(8, 2), Times, state));
    }

    [Fact]
    public void A_download_that_takes_longer_than_the_second_time_is_followed_only_when_it_fails()
    {
        Assert.False(CheckSchedule.IsDue(At(8, 31), Times, Look(At(7, 0), At(8, 30), good: true)));
        Assert.True(CheckSchedule.IsDue(At(8, 31), Times, Look(At(7, 0), At(8, 30), good: false)));
        Assert.False(CheckSchedule.IsDue(At(8, 33), Times, Look(At(7, 0), At(8, 30), good: false)));

        // The second one may take as long as it wants; nothing after it.
        Assert.False(CheckSchedule.IsDue(At(9, 41), Times, Look(At(8, 0), At(9, 40), good: false)));
    }

    [Fact]
    public void A_look_of_the_manager_in_between_makes_the_second_one_needless_when_it_works()
    {
        Assert.False(CheckSchedule.IsDue(At(8, 0), Times, Good(At(7, 30))));
        Assert.True(CheckSchedule.IsDue(At(8, 0), Times, Look(At(7, 30), At(7, 31), good: false, At(7, 0, 27))));
    }

    [Fact]
    public void The_next_look_is_said_as_it_will_be()
    {
        void Expect(DateTimeOffset next, DateTimeOffset now, CheckState state, LookTimes? times = null) =>
            Assert.Equal(next, CheckSchedule.Next(now, times ?? Times, state));

        Expect(At(7, 0), At(6, 0), Good(At(7, 0, 27)));
        Expect(At(8, 0), At(7, 5), Look(At(7, 0), At(7, 4), good: false));
        Expect(At(7, 0, 29), At(7, 5), Good(At(7, 0)));
        Expect(At(7, 0, 29), At(8, 5), Look(At(8, 0), At(8, 4), good: false));
        Expect(At(7, 0, 29), At(12, 0), Look(At(11, 0), At(11, 4), good: false)); // "Check now" that failed
        Expect(At(8, 31), At(8, 31), Look(At(7, 0), At(8, 30), good: false)); // at once
        Expect(At(0, 30, 29), At(23, 40), Look(At(23, 30), At(23, 35), good: false), new(new(23, 30), new(0, 30)));
        Expect(At(7, 0, 29), At(7, 5), Look(At(7, 0), At(7, 4), good: false), new(new(7, 0), new(7, 0)));
    }

    [Fact]
    public void Times_over_midnight_and_the_same_time_twice()
    {
        Assert.Equal(["00:30", "23:30"], Looks(Look(At(23, 30, 27), At(23, 31, 27), good: false), _ => false, times: new(new(23, 30), new(0, 30))));
        Assert.Equal(["23:30"], Looks(Good(At(23, 30, 27)), _ => false, times: new(new(23, 30), new(0, 30))));
        Assert.Equal(["07:00"], Looks(new CheckState(), _ => false, times: new(new(7, 0), new(7, 0))));
    }

    [Fact]
    public void A_clock_that_was_wrong_does_not_stop_the_looks()
    {
        Assert.Equal(["07:00", "08:00"], Looks(Good(At(6, 0, 30)), _ => false));

        // The state of the earlier build has no start of the look.
        Assert.True(CheckSchedule.IsDue(At(7, 0), Times, new CheckState { LastTryAt = At(6, 0), LastGoodAt = At(6, 0) }));
    }

    [Theory]
    [InlineData("https://updates.example.com/gym", "https://updates.example.com/gym/")]
    [InlineData("  http://192.168.1.20:8080/ ", "http://192.168.1.20:8080/")]
    [InlineData("https://user:secret@example.com/", null)]
    [InlineData("https://example.com/?token=1", null)]
    [InlineData("ftp://example.com/", null)]
    [InlineData("file:///c:/updates/", null)]
    [InlineData("\\\\pc\\share", null)]
    [InlineData("", null)]
    public void An_address_is_http_without_a_secret_in_it(string text, string? expected)
    {
        Assert.Equal(expected is not null, UpdateSettings.TryNormalizeAddress(text, out var address));
        Assert.Equal(expected, expected is null ? null : address.AbsoluteUri);
    }

    // The station: two minutes, Now, Later, open work

    private static StationStatus Offer(string id = "a") => new() { Version = "1.1.0", OfferId = id, OfferedAt = Now };

    [Fact]
    public void The_notice_counts_two_minutes_and_then_lets_go()
    {
        var notice = new StationNotice();
        Assert.Null(notice.Tick(Now, null, false));
        Assert.Equal(AppAnswerKind.Counting, notice.Tick(Now, Offer(), false));
        Assert.Equal(TimeSpan.FromMinutes(2), notice.Left);
        Assert.Equal(AppAnswerKind.Counting, notice.Tick(Now.AddSeconds(119), Offer(), false));
        Assert.Equal(AppAnswerKind.Go, notice.Tick(Now.AddSeconds(120), Offer(), false));
        Assert.Equal(NoticeState.Going, notice.State);
    }

    [Fact]
    public void A_sale_that_is_not_finished_holds_the_update()
    {
        var notice = new StationNotice();
        notice.Tick(Now, Offer(), true);
        Assert.Equal(AppAnswerKind.Busy, notice.Tick(Now.AddMinutes(5), Offer(), true));
        Assert.Equal(NoticeState.WaitingForWork, notice.State);
        notice.Now(Now.AddMinutes(6));
        Assert.Equal(AppAnswerKind.Busy, notice.Tick(Now.AddMinutes(6), Offer(), true));
        Assert.Equal(AppAnswerKind.Go, notice.Tick(Now.AddMinutes(7), Offer(), false));
    }

    [Fact]
    public void Later_asks_again_after_half_an_hour_and_now_goes_at_once()
    {
        var notice = new StationNotice();
        notice.Tick(Now, Offer(), false);
        notice.Later(Now.AddSeconds(10));
        Assert.Equal(AppAnswerKind.Later, notice.Tick(Now.AddMinutes(29), Offer(), false));
        Assert.Equal(NoticeState.None, notice.State);
        Assert.Equal(AppAnswerKind.Counting, notice.Tick(Now.AddMinutes(31), Offer(), false));
        notice.Now(Now.AddMinutes(31));
        Assert.Equal(AppAnswerKind.Go, notice.Tick(Now.AddMinutes(31), Offer(), false));
    }

    [Fact]
    public void The_setup_waits_for_every_open_app()
    {
        static AppAnswer Says(int id, AppAnswerKind kind, DateTimeOffset at, string offer = "a") => new() { ProcessId = id, OfferId = offer, Answer = kind, At = at };
        var later = Now.AddMinutes(2);
        (int, DateTimeOffset)[] two = [(1, Now.AddHours(-3)), (2, Now.AddHours(-1))];

        Assert.True(StationGate.MayInstall(Now, Offer(), [], []));
        Assert.False(StationGate.MayInstall(later, Offer(), two, [Says(1, AppAnswerKind.Go, later), Says(2, AppAnswerKind.Busy, later)]));
        Assert.True(StationGate.MayInstall(later, Offer(), two, [Says(1, AppAnswerKind.Go, later), Says(2, AppAnswerKind.Go, later)]));

        // An answer to another offer or an old one counts as none; a silent app stops the update for three minutes only.
        Assert.False(StationGate.MayInstall(later, Offer("b"), [two[0]], [Says(1, AppAnswerKind.Go, later)]));
        Assert.False(StationGate.MayInstall(later, Offer(), [two[0]], [Says(1, AppAnswerKind.Go, later.AddMinutes(-1))]));
        Assert.True(StationGate.MayInstall(Now.AddMinutes(3), Offer(), [two[0]], []));
        Assert.False(StationGate.MayInstall(Now.AddMinutes(3), Offer(), [(3, Now.AddMinutes(2))], []));
    }

    [Fact]
    public void A_version_that_failed_here_waits_six_hours()
    {
        var version = new ReleaseVersion(1, 1, 0);
        var failed = new UpdateResult { From = "1.0.0", To = "1.1.0", Outcome = UpdateOutcome.RolledBack, At = Now };
        Assert.True(StationGate.MayTry(Now, version, null));
        Assert.False(StationGate.MayTry(Now.AddHours(5), version, failed));
        Assert.True(StationGate.MayTry(Now.AddHours(6), version, failed));
        Assert.True(StationGate.MayTry(Now, new ReleaseVersion(1, 1, 1), failed));
    }

    // The task

    [Fact]
    public void An_update_is_handed_to_a_system_task_that_comes_back_after_a_restart()
    {
        var app = TestRelease.NewAppFolder();
        try
        {
            var folders = new UpdateFolders(app, SetupRole.Station);
            Directory.CreateDirectory(Path.GetDirectoryName(folders.InstalledUpdater)!);
            File.WriteAllText(folders.InstalledUpdater, "updater");
            var task = new FakeTask();
            var launcher = new UpdateLauncher(TestRelease.NewProduct(), folders, task, TimeProvider.System, _ => { });

            launcher.Start(new ReleaseVersion(1, 0, 0), new ReleaseVersion(1, 1, 0));
            Assert.Equal("1.1.0", launcher.Current?.To);
            Assert.Equal(["TestGym Update (Station): run --role station"], task.Started);
            Assert.True(File.Exists(folders.RunningUpdater));

            // A second press changes nothing; a lost task comes back.
            launcher.Start(new ReleaseVersion(1, 0, 0), new ReleaseVersion(1, 2, 0));
            Assert.Equal("1.1.0", launcher.Current?.To);
            Assert.Single(task.Started);
            task.Names.Clear();
            launcher.Resume();
            Assert.Equal(2, task.Started.Count);
        }
        finally
        {
            Directory.Delete(app, recursive: true);
        }
    }

    [Fact]
    public void The_task_runs_as_system_at_every_start_and_every_five_minutes()
    {
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        var task = XDocument.Parse(WindowsUpdateTask.Definition(@"C:\Program Files\A & B\Gym.Updater.exe", "run --role server")).Root!;
        Assert.Equal("S-1-5-18", task.Descendants(ns + "UserId").Single().Value);
        Assert.Equal(@"C:\Program Files\A & B\Gym.Updater.exe", task.Descendants(ns + "Command").Single().Value);
        Assert.NotNull(task.Descendants(ns + "BootTrigger").SingleOrDefault());
        Assert.Equal("PT5M", task.Descendants(ns + "Interval").Single().Value);
        Assert.Equal("IgnoreNew", task.Descendants(ns + "MultipleInstancesPolicy").Single().Value);
        Assert.Equal("PT0S", task.Descendants(ns + "ExecutionTimeLimit").Single().Value);
    }

    private sealed class FakeTask : IUpdateTask
    {
        public HashSet<string> Names { get; } = [];

        public List<string> Started { get; } = [];

        public bool Exists(string name) => Names.Contains(name);

        public void CreateAndRun(string name, string exe, string arguments, string workFolder)
        {
            Names.Add(name);
            Started.Add($"{name}: {arguments}");
        }
    }
}
