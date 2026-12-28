using System.Globalization;
using System.Text.Json.Serialization;

namespace Gym.Updates;

/// <summary>When and where the server looks for a new release, and when the update button shows (update-settings.json in the data folder).</summary>
public sealed record UpdateSettings
{
    public const string FileName = "update-settings.json";
    public const int MaxAddresses = 5;

    public static readonly TimeOnly DefaultTime = new(6, 0);

    public static readonly ButtonHours DefaultButtonHours = new(new TimeOnly(0, 0), new TimeOnly(7, 0));

    /// <summary>The daily time on the server PC, HH:mm. Null: 06:00.</summary>
    public string? Time { get; init; }

    /// <summary>The addresses in the order they are tried. Null: the ones this version came with.</summary>
    public IReadOnlyList<string>? Addresses { get; init; }

    /// <summary>The update button shows from this time on the server PC, HH:mm. Null (also a file of an older version): 00:00.</summary>
    public string? ButtonFrom { get; init; }

    /// <summary>...until this time. Null: 07:00. The same as <see cref="ButtonFrom"/>: always.</summary>
    public string? ButtonUntil { get; init; }

    public static UpdateSettings Load(string dataFolder) =>
        JsonFile.Read(Path.Combine(dataFolder, FileName), UpdateJson.Default.UpdateSettings) ?? new UpdateSettings();

    public void Save(string dataFolder) => JsonFile.Write(Path.Combine(dataFolder, FileName), this, UpdateJson.Default.UpdateSettings);

    public TimeOnly DailyTime => ParseTime(Time, DefaultTime);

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

/// <summary>The last look for a new release.</summary>
public sealed record CheckState
{
    /// <summary>The last try, good or not.</summary>
    public DateTimeOffset? LastTryAt { get; init; }

    /// <summary>The last try that got a signed list (and the setups, when there was something new).</summary>
    public DateTimeOffset? LastGoodAt { get; init; }

    /// <summary>Why the last try failed; null after a good one.</summary>
    public string? Error { get; init; }
}

/// <summary>When the next look is due.</summary>
public static class CheckSchedule
{
    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Due when the last daily time has passed without a good look since then: at the hour itself, or as soon as the PC is
    /// on again. After a failed look, again every 30 minutes until one works.
    /// </summary>
    public static bool IsDue(DateTimeOffset now, TimeOnly dailyTime, CheckState state)
    {
        var today = now.Date + dailyTime.ToTimeSpan();
        var last = now.DateTime >= today ? today : today.AddDays(-1);
        if (state.LastGoodAt is { } good && good.ToOffset(now.Offset).DateTime >= last && good <= now)
        {
            return false;
        }

        return state.LastTryAt is not { } tried || now - tried >= RetryAfter || tried > now || state.Error is null;
    }
}
