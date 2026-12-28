using System.Globalization;
using System.Net;
using System.Text.Json;
using Gym.Client;
using Gym.Client.Sample;
using Gym.Contracts;
using Gym.UI;
using Gym.UI.Updates;
using Gym.Updates;

namespace Gym.Tests.Updates;

/// <summary>update-settings.json of any version, or changed by hand, is read; saving the times loses nothing; no text names an address.</summary>
public sealed class UpdateSettingsTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("gym-update-").FullName;

    private string SettingsFile => Path.Combine(folder, UpdateSettings.FileName);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private static TimeOnly At(string time) => TimeOnly.Parse(time, CultureInfo.InvariantCulture);

    [Theory]
    [InlineData(null, "07:00", "08:00", "")]
    [InlineData("{}", "07:00", "08:00", "")]
    [InlineData("""{ "time": "06:00", "addresses": null }""", "06:00", "07:00", "")] // the first build with updates
    [InlineData("""{ "time": "05:15", "dailyTime": "05:15:00", "addresses": ["https://a.example.com/"] }""", "05:15", "06:15", "https://a.example.com/")]
    [InlineData("""{ "time": "23:30", "buttonFrom": "22:00", "buttonUntil": "06:30" }""", "23:30", "00:30", "")] // the build with the button's hours
    [InlineData("""{ "time": "07:00", "secondTime": "12:30", "ofALaterVersion": { "x": [1, 2] } }""", "07:00", "12:30", "")]
    [InlineData("""{ "time": 5, "secondTime": "late", "addresses": 7 }""", "07:00", "08:00", "")] // one wrong field does not take the others
    [InlineData("""{ "time": 5, "addresses": ["https://a.example.com/", 3] }""", "07:00", "08:00", "https://a.example.com/ ")]
    [InlineData("""{ "Time": "6:05", "Addresses": "https://a.example.com/", /* by hand */ }""", "06:05", "07:05", "https://a.example.com/")]
    [InlineData("\uFEFF{ \"time\": \"05:15\", \"time\": \"05:45\" }", "05:45", "06:45", "")]
    [InlineData("", "07:00", "08:00", "")]
    [InlineData("""{ "time": "05:1""", "07:00", "08:00", "")]
    [InlineData("[]", "07:00", "08:00", "")]
    public void Every_file_is_read_and_what_is_missing_has_its_default(string? json, string first, string second, string addresses)
    {
        if (json is not null)
        {
            File.WriteAllText(SettingsFile, json);
        }

        var settings = UpdateSettings.Load(folder);
        Assert.Equal(new LookTimes(At(first), At(second)), settings.LookTimes);
        Assert.Equal(addresses, string.Join(' ', settings.Addresses ?? []));
        Assert.Equal(json is "" or "[]" or """{ "time": "05:1""", settings.IsDamaged);

        UpdateSettings.SaveTimes(folder, At("04:00"), At("04:45"));
        settings = UpdateSettings.Load(folder);
        Assert.Equal((new LookTimes(At("04:00"), At("04:45")), addresses), (settings.LookTimes, string.Join(' ', settings.Addresses ?? [])));
    }

    [Fact]
    public void Saving_the_times_changes_nothing_else_in_the_file()
    {
        File.WriteAllText(SettingsFile, """
            { "Time": "05:15", "addresses": ["https://a.example.com/x", "https://b.example.com/"], "buttonFrom": "22:00", "ofALaterVersion": { "x": [1, null] } }
            """);
        UpdateSettings.SaveTimes(folder, At("06:30"), null);
        using (var json = JsonDocument.Parse(File.ReadAllText(SettingsFile)))
        {
            var root = json.RootElement;
            Assert.Equal(["Time", "addresses", "buttonFrom", "ofALaterVersion"], root.EnumerateObject().Select(f => f.Name));
            Assert.Equal("06:30", root.GetProperty("Time").GetString());
            Assert.Equal(["https://a.example.com/x", "https://b.example.com/"], root.GetProperty("addresses").EnumerateArray().Select(a => a.GetString()));
            Assert.Equal("22:00", root.GetProperty("buttonFrom").GetString());
            Assert.Equal(2, root.GetProperty("ofALaterVersion").GetProperty("x").GetArrayLength());
        }

        Assert.False(File.Exists(Path.Combine(folder, UpdateSettings.DamagedCopyName)));
    }

    [Fact]
    public void A_file_that_cannot_be_read_is_kept_next_to_the_new_one()
    {
        const string Broken = """{ "addresses": ["https://a.example.com/" """;
        File.WriteAllText(SettingsFile, Broken);
        UpdateSettings.SaveTimes(folder, At("06:30"), null);
        Assert.Equal(new LookTimes(At("06:30"), At("07:30")), UpdateSettings.Load(folder).LookTimes);
        Assert.Equal(Broken, File.ReadAllText(Path.Combine(folder, UpdateSettings.DamagedCopyName)));
    }

    [Theory]
    [InlineData("""{ "addresses": ["https://a.example.com/x", "https://b.example.com/"] }""", "https://a.example.com/x/ https://b.example.com/")]
    [InlineData("""{ "addresses": ["https://a.example.com/", "nothing", "https://b.example.com/"] }""", "https://a.example.com/ https://b.example.com/")]
    [InlineData("""{ "addresses": ["nothing", "https://b.example.com/"] }""", "https://b.example.com/")] // every address has its own switch
    [InlineData("""{ "addresses": ["", "nothing"] }""", "https://updates.example.com/")]
    [InlineData("""{ "addresses": [] }""", "https://updates.example.com/")]
    [InlineData("{}", "https://updates.example.com/")]
    public void The_usable_addresses_in_their_order_or_the_ones_the_version_came_with(string json, string expected)
    {
        using var release = new TestRelease();
        File.WriteAllText(SettingsFile, json);
        Assert.Equal(expected, string.Join(' ', UpdateSettings.Load(folder).AddressesFor(release.Product).Select(a => a.AbsoluteUri)));
    }

    [Fact]
    public void The_state_of_the_earlier_build_is_read_and_its_release_waits_for_the_approval()
    {
        var file = Path.Combine(folder, "check.json");
        File.WriteAllText(file, """{ "lastTryAt": "2026-12-28T06:00:10+00:00", "lastGoodAt": "2026-12-28T06:00:10+00:00", "error": null, "unknown": 1 }""");
        var state = JsonFile.Read(file, UpdateJson.Default.CheckState);
        Assert.NotNull(state);
        Assert.NotNull(state.LastGoodAt);
        Assert.Equal((false, (string?)null, (DateTimeOffset?)null, (string?)null), (state.DownloadAllowed, state.NotApproved, state.StartedAt, state.Unfinished));
    }

    [Fact]
    public async Task The_sample_refuses_a_release_that_is_not_approved()
    {
        var sample = new SampleGymApi();
        sample.SimulateUpdate("0.9.0", approved: false);
        var status = await sample.GetUpdateStatusAsync();
        Assert.Equal(((string?)null, "0.9.0"), (status.AvailableVersion, status.NotApprovedVersion));
        var refused = await Assert.ThrowsAsync<GymApiException>(() => sample.StartUpdateAsync(new StartUpdateRequest("0.9.0")));
        Assert.Equal((HttpStatusCode.Conflict, UpdateErrors.NotApproved), (refused.StatusCode, refused.Code));
        Assert.Equal(UpdateText.NotApproved.For(AppLanguage.Arabic), ErrorText.Describe(refused, AppLanguage.Arabic));
    }
}
