using System.Security.Cryptography;
using Gym.Contracts;
using Gym.Domain;
using Gym.Infrastructure;
using Gym.Infrastructure.Persistence;
using Gym.Infrastructure.Services;
using Gym.Station;
using Microsoft.Data.Sqlite;

namespace Gym.Tests.Station;

/// <summary>The unpaid visits rule on a Reception PC's own encrypted database (SQLite), without a server.</summary>
public sealed class UnpaidVisitsStationTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 9);
    private readonly string folder = Path.Combine(Path.GetTempPath(), "titanfit-unpaid-" + Guid.NewGuid().ToString("N"));
    private StationStore? store;

    public void Dispose()
    {
        store?.Dispose();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task The_station_finds_the_first_unpaid_day_lists_it_and_renews_from_it()
    {
        await SeedAsync();
        var member = await MembersAt(Today).CreateAsync(new CreateMemberRequest("Lina", "Haddad", PlanId: 7), 1, Guid.NewGuid(), null, null);
        var end = Today.AddDays(6);
        Assert.Equal(end, member.Membership?.EndDate);
        Assert.Empty(await MembersAt(end.AddDays(3)).ListUnpaidVisitsAsync()); // ended, but never came

        // Came twice on one day and once two days later; the card counts the scan itself.
        Assert.Equal(1, (await ScanAsync(member, end.AddDays(3), 9)).UnpaidVisits?.Days);
        Assert.Equal(1, (await ScanAsync(member, end.AddDays(3), 18)).UnpaidVisits?.Days);
        var last = await ScanAsync(member, end.AddDays(5), 9);
        Assert.Equal(new UnpaidVisitsDto(end.AddDays(3), end.AddDays(5), 2), last.UnpaidVisits);

        var paidOn = end.AddDays(6);
        var row = Assert.Single(await MembersAt(paidOn).ListUnpaidVisitsAsync());
        Assert.Equal((member.Id, end, end.AddDays(3), end.AddDays(5), 2), (row.MemberId, row.EndDate, row.FirstVisit, row.LastVisit, row.Days));
        Assert.Equal(new UnpaidVisitsDto(end.AddDays(3), end.AddDays(5), 2), (await MembersAt(paidOn).GetAsync(member.Id)).UnpaidVisits);

        // The one-day plan from the first visit would be over: today. The 30 days start on the first visit.
        Assert.Equal(paidOn, await MembersAt(paidOn).RenewalStartAsync(member.Id, 8, null));
        Assert.Equal(paidOn, await MembersAt(paidOn).RenewalStartAsync(member.Id, 30, paidOn));
        Assert.Equal(end.AddDays(3), await MembersAt(paidOn).RenewalStartAsync(member.Id, 30, null));
        var renewal = await MembersAt(paidOn).RenewAsync(member.Id, 30, null, 1);
        Assert.Equal((end.AddDays(3), end.AddDays(32)), (renewal.StartDate, renewal.EndDate));

        Assert.Empty(await MembersAt(paidOn).ListUnpaidVisitsAsync());
        Assert.Null((await MembersAt(paidOn).GetAsync(member.Id)).UnpaidVisits);
    }

    private static GymClock ClockAt(DateOnly day, int hour) =>
        new(new PinnedTimeProvider(day.ToDateTime(new TimeOnly(hour, 0), DateTimeKind.Utc), TimeZoneInfo.Utc));

    private MemberService MembersAt(DateOnly day)
    {
        var db = store!.CreateContext();
        var clock = ClockAt(day, 20);
        var settings = new SettingsService(db, clock);
        return new MemberService(db, clock, settings, new ExchangeRateService(db, clock, settings));
    }

    private async Task<CheckInResultDto> ScanAsync(MemberDto member, DateOnly day, int hour)
    {
        await using var db = store!.CreateContext();
        var clock = ClockAt(day, hour);
        var result = await new CheckInService(db, clock, new SettingsService(db, clock)).CheckInAsync(new CheckInRequest("Reception 1", Code: member.QrCode), 1);
        Assert.Equal(CheckInResult.Expired, result.Result);
        return result;
    }

    private async Task SeedAsync()
    {
        store = await StationStore.OpenAsync(
            Path.Combine(folder, StationStore.FileName(ModelScope.Reception)), ModelScope.Reception, new FixedStationKey(RandomNumberGenerator.GetBytes(32)));
        await using var db = store.CreateContext();
        db.Staff.Add(new StaffMember { Id = 1, FullName = "Sara", Type = StaffType.Reception, CreatedAt = DateTime.UtcNow });
        db.Plans.AddRange(
            new Plan { Id = 7, Days = 7, Price = 12m },
            new Plan { Id = 8, Days = 1, Price = 3m },
            new Plan { Id = 30, Days = 30, Price = 20m });
        await db.SaveChangesAsync();
    }
}
