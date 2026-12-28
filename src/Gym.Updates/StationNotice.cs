using System.Globalization;

namespace Gym.Updates;

/// <summary>status.json: what the station's updater service tells the apps on this PC.</summary>
public sealed record StationStatus
{
    /// <summary>A checked update waits for the apps; null: nothing to do.</summary>
    public string? Version { get; init; }

    /// <summary>One offer; an answer to an older offer does not count.</summary>
    public string? OfferId { get; init; }

    public DateTimeOffset? OfferedAt { get; init; }
}

public enum AppAnswerKind
{
    /// <summary>The two minutes run.</summary>
    Counting,

    /// <summary>The user pressed Later.</summary>
    Later,

    /// <summary>A sale or a form is not finished.</summary>
    Busy,

    /// <summary>The app may be closed now.</summary>
    Go,
}

/// <summary>
/// One app's answer, written every second into a folder the signed-in users can write (update-answers in the data
/// folder). The service only reads it, and it only decides when the checked setup runs, never what runs.
/// </summary>
public sealed record AppAnswer
{
    public required int ProcessId { get; init; }

    public required string OfferId { get; init; }

    public required AppAnswerKind Answer { get; init; }

    public required DateTimeOffset At { get; init; }
}

/// <summary>station.json, the one field the updater needs.</summary>
public sealed record StationAddress
{
    public string? ServerUrl { get; init; }
}

/// <summary>Decides when a station may run the setup.</summary>
public static class StationGate
{
    /// <summary>An app that has not answered for this long (it hangs, or is an older version) does not stop the update.</summary>
    public static readonly TimeSpan SilentApp = TimeSpan.FromMinutes(3);

    public static readonly TimeSpan AnswerAge = TimeSpan.FromSeconds(30);

    /// <summary>A version that did not work here is tried again after this time.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromHours(6);

    public static bool MayInstall(
        DateTimeOffset now, StationStatus offer, IEnumerable<(int ProcessId, DateTimeOffset StartedAt)> apps, IReadOnlyCollection<AppAnswer> answers)
    {
        foreach (var (processId, startedAt) in apps)
        {
            var answer = answers.FirstOrDefault(a => a.ProcessId == processId && a.OfferId == offer.OfferId && (now - a.At).Duration() <= AnswerAge);
            if (answer is not null)
            {
                if (answer.Answer != AppAnswerKind.Go)
                {
                    return false;
                }

                continue;
            }

            var since = offer.OfferedAt is { } offered && offered > startedAt ? offered : startedAt;
            if (now - since < SilentApp)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>False for a while after this version failed on this PC, so a station does not try all day long.</summary>
    public static bool MayTry(DateTimeOffset now, ReleaseVersion version, UpdateResult? last) =>
        last is null || last.Outcome == UpdateOutcome.Succeeded || last.To != version.ToString() || now - last.At >= RetryAfter || last.At > now;
}

public enum NoticeState
{
    None,

    /// <summary>"Update in m:ss", Now / Later.</summary>
    Counting,

    /// <summary>The time is over, but a sale or a form is open: the update waits for it.</summary>
    WaitingForWork,

    /// <summary>The app closes in a moment.</summary>
    Going,
}

/// <summary>
/// The app's side of a station update: two minutes with Now / Later, and never while work is not finished. The apps call
/// <see cref="Tick"/> once a second.
/// </summary>
public sealed class StationNotice
{
    public static readonly TimeSpan Countdown = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan LaterFor = TimeSpan.FromMinutes(30);

    private string? offerId;
    private DateTimeOffset goAt;
    private DateTimeOffset? laterUntil;

    public NoticeState State { get; private set; }

    public string? Version { get; private set; }

    public TimeSpan Left { get; private set; }

    /// <summary>The answer for the service; null when nothing waits.</summary>
    public AppAnswerKind? Tick(DateTimeOffset now, StationStatus? status, bool hasUnfinishedWork)
    {
        if (status?.OfferId is null || status.Version is null)
        {
            offerId = null;
            laterUntil = null;
            State = NoticeState.None;
            return null;
        }

        if (offerId != status.OfferId)
        {
            offerId = status.OfferId;
            laterUntil = null;
            goAt = now + Countdown;
        }

        Version = status.Version;
        if (laterUntil is { } until)
        {
            if (now < until)
            {
                State = NoticeState.None;
                return AppAnswerKind.Later;
            }

            laterUntil = null;
            goAt = now + Countdown;
        }

        Left = goAt > now ? goAt - now : TimeSpan.Zero;
        if (Left > TimeSpan.Zero)
        {
            State = NoticeState.Counting;
            return AppAnswerKind.Counting;
        }

        State = hasUnfinishedWork ? NoticeState.WaitingForWork : NoticeState.Going;
        return hasUnfinishedWork ? AppAnswerKind.Busy : AppAnswerKind.Go;
    }

    public void Now(DateTimeOffset now) => goAt = now;

    public void Later(DateTimeOffset now) => laterUntil = now + LaterFor;
}

/// <summary>The files between the service and the apps on one PC.</summary>
public sealed class StationFiles(UpdateFolders folders, string answersFolder)
{
    public const string AnswersFolderName = "update-answers";

    /// <summary>An update runs on this PC now (either setup): an app that is started then closes again.</summary>
    public static bool IsUpdating(string appFolder, DateTimeOffset now) =>
        Enum.GetValues<SetupRole>().Any(role =>
            UpdateLauncher.ReadJob(new UpdateFolders(appFolder, role)) is { Phase: UpdatePhase.Installing or UpdatePhase.RollingBack } job
            && now - job.CreatedAt < TimeSpan.FromHours(1));

    public StationStatus? ReadStatus() => JsonFile.Read(folders.Status, UpdateJson.Default.StationStatus);

    public void WriteStatus(StationStatus status)
    {
        if (ReadStatus() != status)
        {
            JsonFile.Write(folders.Status, status, UpdateJson.Default.StationStatus);
        }
    }

    public void WriteAnswer(AppAnswer answer) => JsonFile.Write(AnswerFile(answer.ProcessId), answer, UpdateJson.Default.AppAnswer);

    /// <summary>The app is ending, or nothing waits any more.</summary>
    public void DeleteAnswer(int processId)
    {
        try
        {
            File.Delete(AnswerFile(processId));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The service ignores an old answer.
        }
    }

    /// <summary>Answers of apps that did not end by themselves (the setup closed them).</summary>
    public void DeleteOldAnswers(DateTimeOffset now)
    {
        try
        {
            foreach (var file in new DirectoryInfo(answersFolder).EnumerateFiles("*.json").Where(file => now - file.LastWriteTimeUtc > TimeSpan.FromHours(1)))
            {
                file.Delete();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The service ignores an old answer.
        }
    }

    /// <summary>An update of the station was handed over and is not over yet.</summary>
    public bool HasJob => UpdateLauncher.ReadJob(folders) is { Phase: not UpdatePhase.Finished };

    public IReadOnlyCollection<AppAnswer> ReadAnswers(IEnumerable<int> processIds) =>
        processIds.Select(id => JsonFile.Read(AnswerFile(id), UpdateJson.Default.AppAnswer))
            .OfType<AppAnswer>().ToList();

    private string AnswerFile(int processId) =>
        Path.Combine(answersFolder, processId.ToString(CultureInfo.InvariantCulture) + ".json");
}
