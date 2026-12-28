using System.Globalization;
using System.Text.Json.Serialization;

namespace Gym.Updates;

/// <summary>When and where the server looks for a new release, and when the update button shows (update-settings.json in the data folder).</summary>
public sealed record UpdateSettings
{
    public const string FileName = "update-settings.json";
    public const int MaxAddresses = 5;

    public static readonly TimeOnly DefaultTime = new(7, 0);

    /// <summary>The second look when none is set: 08:00 with the default first one.</summary>
    public static readonly TimeSpan DefaultSecondAfter = TimeSpan.FromHours(1);

    public static readonly ButtonHours DefaultButtonHours = new(new TimeOnly(0, 0), new TimeOnly(7, 0));

    /// <summary>The daily look on the server PC, HH:mm. Null: 07:00.</summary>
    public string? Time { get; init; }

    /// <summary>The second look, only after a first one that did not work, HH:mm. Null: one hour after the first.</summary>
    public string? SecondTime { get; init; }

    /// <summary>
    /// The addresses in the order they are tried; the first one also has the switch (<see cref="DownloadSwitch"/>). Null: the
    /// ones this version came with.
    /// </summary>
    public IReadOnlyList<string>? Addresses { get; init; }

    /// <summary>The update button shows from this time on the server PC, HH:mm. Null (also a file of an older version): 00:00.</summary>
    public string? ButtonFrom { get; init; }

    /// <summary>...until this time. Null: 07:00. The same as <see cref="ButtonFrom"/>: always.</summary>
    public string? ButtonUntil { get; init; }

    public static UpdateSettings Load(string dataFolder) =>
        JsonFile.Read(Path.Combine(dataFolder, FileName), UpdateJson.Default.UpdateSettings) ?? new UpdateSettings();

    public void Save(string dataFolder) => JsonFile.Write(Path.Combine(dataFolder, FileName), this, UpdateJson.Default.UpdateSettings);

    [JsonIgnore]
    public LookTimes LookTimes
    {
        get
        {
            var first = ParseTime(Time, DefaultTime);
            return new LookTimes(first, ParseTime(SecondTime, first.Add(DefaultSecondAfter)));
        }
    }

    [JsonIgnore]
    public ButtonHours ButtonHours => new(ParseTime(ButtonFrom, DefaultButtonHours.From), ParseTime(ButtonUntil, DefaultButtonHours.Until));

    public static string FormatTime(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    public IReadOnlyList<Uri> AddressesFor(ProductInfo product)
    {
        var valid = new List<Uri>();
        foreach (var text in Addresses is { Count: > 0 } ? Addresses : product.UpdateAddresses)
        {
            if (TryNormalizeAddress(text, out var address) && !valid.Contains(address))
            {
                valid.Add(address);
            }
        }

        return valid;
    }

    private static TimeOnly ParseTime(string? text, TimeOnly otherwise) =>
        TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : otherwise;

    /// <summary>An http or https folder address; no login in it (no secret belongs in the settings) and no query.</summary>
    public static bool TryNormalizeAddress(string? text, out Uri address)
    {
        address = null!;
        var trimmed = (text ?? "").Trim();
        if (trimmed.Length is 0 or > 500
            || !Uri.TryCreate(trimmed.EndsWith('/') ? trimmed : trimmed + "/", UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || uri.Host.Length == 0 || uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
        {
            return false;
        }

        address = uri;
        return true;
    }
}

/// <summary>
/// The owner's switch: <c>switch.json</c> next to the release files at the first address, <c>{ "download": true }</c>.
/// Without a clear "true" nothing is downloaded from any address. It is not signed and gives no trust: it can only allow a
/// release that is signed.
/// </summary>
internal sealed record DownloadSwitch
{
    public const string FileName = "switch.json";
    public const int MaxBytes = 4096;

    public bool? Download { get; init; }
}

/// <summary>The last look for a new release.</summary>
public sealed record CheckState
{
    /// <summary>The start of the last try (null in the file of an earlier version).</summary>
    public DateTimeOffset? StartedAt { get; init; }

    /// <summary>The end of the last try, good or not.</summary>
    public DateTimeOffset? LastTryAt { get; init; }

    /// <summary>The last try with a clear answer: the switch is off, there is nothing new, or the new release is here.</summary>
    public DateTimeOffset? LastGoodAt { get; init; }

    /// <summary>Why the last try failed; null after a good one.</summary>
    public string? Error { get; init; }

    /// <summary>What the switch said when it was last asked. Not true: a release that is here already is not offered.</summary>
    public bool DownloadAllowed { get; init; }

    /// <summary>A newer release at the first address while the switch is off.</summary>
    public string? NotApproved { get; init; }
}

/// <summary>The daily look, and the second one of the day when the first did not work.</summary>
public readonly record struct LookTimes(TimeOnly First, TimeOnly Second);

/// <summary>When the next look is due.</summary>
public static class CheckSchedule
{
    /// <summary>The server asks every minute. A PC that starts later than this after a time does not look any more.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Due at the first time every day; at the second one only without a clear answer since the first (it failed, or the PC
    /// was off). Nothing else: no look at the start of the PC, no tries in between. A look that is still going at the second
    /// time and then fails is followed by the second one.
    /// </summary>
    public static bool IsDue(DateTimeOffset now, LookTimes times, CheckState state)
    {
        var first = Last(now, times.First);
        if (IsNow(now, first, state))
        {
            return true;
        }

        var second = Last(now, times.Second);
        return IsNow(now, second, state) && !(state.LastGoodAt is { } good && good >= Last(second, times.First) && good <= now);
    }

    /// <summary>The last time the clock showed this time.</summary>
    private static DateTimeOffset Last(DateTimeOffset now, TimeOnly time)
    {
        var today = new DateTimeOffset(now.Date + time.ToTimeSpan(), now.Offset);
        return today <= now ? today : today.AddDays(-1);
    }

    private static bool IsNow(DateTimeOffset now, DateTimeOffset due, CheckState state)
    {
        var ended = state.LastTryAt is { } end && end <= now ? end : DateTimeOffset.MinValue;
        var started = state.StartedAt is { } start && start <= ended ? start : ended;
        return started < due && now - (ended > due ? ended : due) < Window;
    }
}
