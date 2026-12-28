using System.Xml.Linq;
using Gym.Updates;

namespace Gym.Tests.Updates;

/// <summary>When the server looks, when a station may install, and the task that survives a restart.</summary>
public sealed class UpdateTimingTests
{
    private static readonly TimeOnly Six = new(6, 0);
    private static readonly DateTimeOffset Now = At(12, 0);

    private static DateTimeOffset At(int hour, int minute, int day = 28) => new(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(3));

    private static CheckState Good(DateTimeOffset at) => new() { LastTryAt = at, LastGoodAt = at };

    [Fact]
    public void The_server_looks_once_a_day_at_its_hour()
    {
        Assert.True(CheckSchedule.IsDue(Now, Six, new CheckState()));
        Assert.False(CheckSchedule.IsDue(At(5, 59), Six, Good(At(6, 0, 27))));
        Assert.True(CheckSchedule.IsDue(At(6, 0), Six, Good(At(6, 0, 27))));
        Assert.False(CheckSchedule.IsDue(At(6, 1), Six, Good(At(6, 0))));
        Assert.False(CheckSchedule.IsDue(At(23, 59), Six, Good(At(6, 0))));
    }

    [Fact]
    public void A_pc_that_was_off_at_the_hour_looks_when_it_starts()
    {
        Assert.True(CheckSchedule.IsDue(At(9, 30), Six, Good(At(6, 0, 27))));
        Assert.True(CheckSchedule.IsDue(At(2, 0), Six, Good(At(6, 0, 26))));
    }

    [Fact]
    public void A_failed_look_is_tried_again_every_half_hour()
    {
        var failed = new CheckState { LastTryAt = At(6, 0), LastGoodAt = At(6, 0, 27), Error = UpdateErrors.NoConnection };
        Assert.False(CheckSchedule.IsDue(At(6, 29), Six, failed));
        Assert.True(CheckSchedule.IsDue(At(6, 30), Six, failed));
    }

    [Fact]
    public void A_clock_that_was_wrong_does_not_stop_the_looks()
    {
        Assert.True(CheckSchedule.IsDue(Now, Six, Good(At(6, 0, 30))));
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
