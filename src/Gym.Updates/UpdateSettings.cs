using System.Globalization;
using System.Text.Json;

namespace Gym.Updates;

/// <summary>
/// When and where the server looks for a new release (update-settings.json in the data folder). Every file is read, also of
/// another version or changed by hand: what is missing or makes no sense gets its default, and saving the times leaves
/// everything else in the file as it is.
/// </summary>
public sealed record UpdateSettings
{
    public const string FileName = "update-settings.json";

    /// <summary>A file that could not be read at all is kept under this name when the times are saved.</summary>
    public const string DamagedCopyName = "update-settings.damaged.json";

    private const int MaxBytes = 256 * 1024;

    public static readonly TimeOnly DefaultTime = new(7, 0);

    /// <summary>The second look when none is set: 08:00 with the default first one.</summary>
    public static readonly TimeSpan DefaultSecondAfter = TimeSpan.FromHours(1);

    private static readonly string[] TimeFormats = ["HH:mm", "H:mm", "HH:mm:ss"];

    /// <summary>The daily look on the server PC, HH:mm. Null: 07:00.</summary>
    public string? Time { get; init; }

    /// <summary>The second look, only after a first one that did not work, HH:mm. Null: one hour after the first.</summary>
    public string? SecondTime { get; init; }

    /// <summary>
    /// The addresses in the order they are tried, each with its own switch (<see cref="DownloadSwitch"/>). Null: the ones this
    /// version came with. Only changed by hand in the file; no app shows them.
    /// </summary>
    public IReadOnlyList<string>? Addresses { get; init; }

    /// <summary>The file is there, but it is not JSON: everything has its default.</summary>
    public bool IsDamaged { get; init; }

    public LookTimes LookTimes
    {
        get
        {
            var first = ParseTime(Time, DefaultTime);
            return new LookTimes(first, ParseTime(SecondTime, first.Add(DefaultSecondAfter)));
        }
    }

    public static UpdateSettings Load(string dataFolder)
    {
        try
        {
            var fields = ReadFields(Path.Combine(dataFolder, FileName));
            return new UpdateSettings
            {
                Time = Text(fields.GetValueOrDefault("time")),
                SecondTime = Text(fields.GetValueOrDefault("secondTime")),
                Addresses = Texts(fields.GetValueOrDefault("addresses")),
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return new UpdateSettings { IsDamaged = ex is JsonException or InvalidOperationException }; // the second: a text with broken characters
        }
    }

    /// <summary>Changes the times in the file and nothing else. No second time: it stays as it is.</summary>
    public static void SaveTimes(string dataFolder, TimeOnly first, TimeOnly? second)
    {
        var path = Path.Combine(dataFolder, FileName);
        var fields = NewFields();
        try
        {
            fields = ReadFields(path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // The first time.
        }
        catch (JsonException)
        {
            File.Copy(path, Path.Combine(dataFolder, DamagedCopyName), overwrite: true);
        }

        fields["time"] = JsonSerializer.SerializeToElement(FormatTime(first), UpdateJson.Default.String);
        if (second is { } time)
        {
            fields["secondTime"] = JsonSerializer.SerializeToElement(FormatTime(time), UpdateJson.Default.String);
        }

        JsonFile.Write(path, fields, UpdateJson.Default.DictionaryStringJsonElement);
    }

    /// <summary>The addresses that can be used, in their order; the ones this version came with when there is none in the file.</summary>
    public IReadOnlyList<Uri> AddressesFor(ProductInfo product)
    {
        var own = Usable(Addresses ?? []);
        return own.Count > 0 ? own : Usable(product.UpdateAddresses);
    }

    private static List<Uri> Usable(IEnumerable<string> texts)
    {
        var usable = new List<Uri>();
        foreach (var text in texts)
        {
            if (TryNormalizeAddress(text, out var address) && !usable.Contains(address))
            {
                usable.Add(address);
            }
        }

        return usable;
    }

    private static string FormatTime(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static TimeOnly ParseTime(string? text, TimeOnly otherwise) =>
        TimeOnly.TryParseExact(text?.Trim(), TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : otherwise;

    private static Dictionary<string, JsonElement> NewFields() => new(StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, JsonElement> ReadFields(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length > MaxBytes)
        {
            throw new JsonException("The file is too large.");
        }

        // People change it by hand: a comment or a comma too many is no reason to lose it.
        using var json = JsonDocument.Parse(stream, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        if (json.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("The file is not a JSON object.");
        }

        var fields = NewFields();
        foreach (var field in json.RootElement.EnumerateObject())
        {
            fields[field.Name] = field.Value.Clone();
        }

        return fields;
    }

    private static string? Text(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static List<string>? Texts(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Array => [.. value.EnumerateArray().Select(item => Text(item) ?? "")],
        JsonValueKind.String => [value.GetString()!],
        _ => null,
    };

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
/// The owner's switch: <c>switch.json</c> next to the release files at each address, <c>{ "download": true }</c>. Without a
/// clear "true" nothing is downloaded from there. It is not signed and gives no trust: it can only allow a release that is
/// signed.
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

    /// <summary>A newer release at the address that answered, while its switch is off.</summary>
    public string? NotApproved { get; init; }

    /// <summary>The release whose download began and is not complete; written at its start, so a power cut does not hide it.</summary>
    public string? Unfinished { get; init; }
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

    /// <summary>The next look when nobody presses "Check now": today's second time only without a clear answer.</summary>
    public static DateTimeOffset Next(DateTimeOffset now, LookTimes times, CheckState state)
    {
        if (IsDue(now, times, state))
        {
            return now;
        }

        var first = Last(now, times.First).AddDays(1);
        var second = Last(now, times.Second).AddDays(1);
        return second < first && !(state.LastGoodAt is { } good && good >= Last(second, times.First) && good <= now) ? second : first;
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
