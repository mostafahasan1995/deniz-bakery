using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Gym.Client;
using Gym.IntegrationTests.Api;
using Xunit.Abstractions;

namespace Gym.IntegrationTests.Sync;

/// <summary>
/// Late payment (owner, 2026-12-27): a renewal starts on the first day the member came after his membership ended, whatever
/// the payment day; the list of who attends without renewing; the same day on the server and on a Reception PC, with scans
/// that arrive late from another PC, offline renewals, and v0.8 clients that send no start day. Own database (class
/// fixture), a period of its own per test.
/// </summary>
public sealed class UnpaidVisitsTests(ApiFactory fx, ITestOutputHelper output) : IClassFixture<ApiFactory>
{
    private static readonly DateOnly FirstDay = DateOnly.FromDateTime(TestTimeProvider.DefaultStart.UtcDateTime);

    [Fact]
    public async Task The_server_renews_from_the_first_unpaid_visit_and_lists_who_attends_without_renewing()
    {
        fx.Time.SetToday(FirstDay.AddDays(10));
        var admin = await fx.AdminAsync();
        var reception = await fx.ReceptionAsync();
        var month = await admin.PlanIdAsync(1);
        var late = await admin.NewMemberAsync(firstName: "Late");
        var fromToday = await admin.NewMemberAsync(firstName: "Today");
        var oldClient = await admin.NewMemberAsync(firstName: "Older");
        var away = await admin.NewMemberAsync(firstName: "Away");
        var end = late.Membership!.EndDate;

        // Away for a week, back on day 7 (twice that day) and on day 9.
        fx.Time.SetToday(end.AddDays(7), 9);
        Assert.Equal(new UnpaidVisitsDto(end.AddDays(7), end.AddDays(7), 1), (await ScanAsync(reception, late)).UnpaidVisits);
        await ScanAsync(reception, fromToday);
        await ScanAsync(reception, oldClient);
        fx.Time.SetToday(end.AddDays(7), 18);
        Assert.Equal(1, (await ScanAsync(reception, late)).UnpaidVisits?.Days);
        var today = end.AddDays(9);
        fx.Time.SetToday(today);
        var days = new UnpaidVisitsDto(end.AddDays(7), today, 2);
        Assert.Equal(days, (await ScanAsync(reception, late)).UnpaidVisits);

        // The list, the member and the dashboard say the same; who did not come is not on it.
        var list = await reception.GetUnpaidVisitsAsync();
        Assert.Equal(new[] { late.Id, fromToday.Id, oldClient.Id }, list.Select(m => m.MemberId));
        Assert.Equal((late.MemberNo, late.Phone, end, days.FirstDay, days.LastDay, 2), (list[0].MemberNo, list[0].Phone, list[0].EndDate, list[0].FirstVisit, list[0].LastVisit, list[0].Days));
        Assert.Equal(days, (await reception.GetMemberAsync(late.Id)).UnpaidVisits);
        Assert.Null((await reception.GetMemberAsync(away.Id)).UnpaidVisits);
        Assert.Equal(3, (await admin.GetDashboardAsync()).AttendingUnpaid);
        var cashier = await fx.CashierAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await Assert.ThrowsAsync<GymApiException>(() => cashier.GetUnpaidVisitsAsync())).StatusCode);

        // Paid on day 9: from day 7. A day that would overlap the old period is not taken either.
        var renewal = await reception.RenewMemberAsync(late.Id, month, startDate: end);
        Assert.Equal((end.AddDays(7), end.AddDays(36)), (renewal.StartDate, renewal.EndDate));
        Assert.Empty(await admin.GetMemberChangesAsync(late.Id));

        // Today chosen at the desk: from today, and the choice is in the change log.
        Assert.Equal(today, (await reception.RenewMemberAsync(fromToday.Id, month, startDate: today)).StartDate);
        var entry = Assert.Single(await admin.GetMemberChangesAsync(fromToday.Id));
        Assert.Equal(new RenewalStartChangeDto(today, end.AddDays(7), 1), entry.RenewalStart);
        Assert.False(string.IsNullOrEmpty(entry.StaffName));

        // A v0.8 client's request has no start day at all.
        using var http = fx.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", reception.AccessToken);
        using var body = new StringContent($$"""{"planId":{{month}},"payment":null}""", Encoding.UTF8, "application/json");
        using var response = await http.PostAsync(new Uri($"api/members/{oldClient.Id}/renew", UriKind.Relative), body);
        response.EnsureSuccessStatusCode();
        var answered = JsonSerializer.Deserialize<SubscriptionDto>(await response.Content.ReadAsStringAsync(), GymJson.Options)!;
        Assert.Equal(end.AddDays(7), answered.StartDate);

        // Away the whole time: from the payment day.
        Assert.Equal(today, (await reception.RenewMemberAsync(away.Id, month)).StartDate);
        Assert.Empty(await reception.GetUnpaidVisitsAsync());
        Assert.Equal(0, (await admin.GetDashboardAsync()).AttendingUnpaid);
        output.WriteLine($"Ended {end:yyyy-MM-dd}, came {days.FirstDay:yyyy-MM-dd}, paid {today:yyyy-MM-dd}: runs {renewal.StartDate:yyyy-MM-dd} to {renewal.EndDate:yyyy-MM-dd}.");
        fx.Time.Set(TestTimeProvider.DefaultStart);
    }

    [Fact]
    public async Task A_visit_months_ago_starts_the_renewal_today()
    {
        fx.Time.SetToday(FirstDay.AddDays(100));
        var admin = await fx.AdminAsync();
        var reception = await fx.ReceptionAsync();
        var member = await admin.NewMemberAsync(firstName: "Oldvisit");
        var end = member.Membership!.EndDate;
        fx.Time.SetToday(end.AddDays(2));
        await ScanAsync(reception, member);
        fx.Time.SetToday(end.AddDays(60));

        Assert.Equal(1, (await reception.GetMemberAsync(member.Id)).UnpaidVisits?.Days);
        Assert.Equal(end.AddDays(60), (await reception.RenewMemberAsync(member.Id, await admin.PlanIdAsync(1))).StartDate);
        Assert.Empty(await admin.GetMemberChangesAsync(member.Id)); // the rule itself, not a choice
        fx.Time.Set(TestTimeProvider.DefaultStart);
    }

    [Fact]
    public async Task A_scan_that_arrives_late_from_another_pc_is_the_first_day_on_the_server_and_offline_at_the_other_desk()
    {
        fx.Time.SetToday(FirstDay.AddDays(200));
        var admin = await fx.AdminAsync();
        var (_, staff) = await fx.StaffAsync(StaffRole.Reception);
        var month = await admin.PlanIdAsync(1);
        var member = await admin.NewMemberAsync(firstName: "Latescan");
        var chooser = await admin.NewMemberAsync(firstName: "Chooser");
        var end = member.Membership!.EndDate;
        fx.Time.SetToday(end.AddDays(3));
        var one = await StationHarness.OpenAsync(fx, ModelScope.Reception, "Reception L1");
        var two = await StationHarness.OpenAsync(fx, ModelScope.Reception, "Reception L2");
        try
        {
            await one.LoginAsync(staff.Username!, ApiFactory.StaffPassword);
            await two.LoginAsync(staff.Username!, ApiFactory.StaffPassword);

            // Day 3 at the first desk, offline; day 5 at the second one.
            one.Offline = true;
            Assert.Equal(1, (await ScanAsync(one.Api, member)).UnpaidVisits?.Days);
            fx.Time.SetToday(end.AddDays(5));
            await ScanAsync(two.Api, member);
            await ScanAsync(two.Api, chooser);
            Assert.True(await two.Api.Sync.SyncNowAsync());
            Assert.Equal(new UnpaidVisitsDto(end.AddDays(5), end.AddDays(5), 1), (await admin.GetMemberAsync(member.Id)).UnpaidVisits);

            // The first desk is back: its scan is the first day, on the server and at the second desk.
            one.Offline = false;
            Assert.True(await one.Api.Sync.SyncNowAsync());
            Assert.True(await two.Api.Sync.SyncNowAsync());
            var days = new UnpaidVisitsDto(end.AddDays(3), end.AddDays(5), 2);
            Assert.Equal(days, (await admin.GetMemberAsync(member.Id)).UnpaidVisits);
            Assert.Equal(days, (await two.Api.GetMemberAsync(member.Id)).UnpaidVisits);

            // The second desk goes offline: its own list, a renewal by the rule and one from today.
            two.Offline = true;
            var today = end.AddDays(6);
            fx.Time.SetToday(today);
            Assert.Equal(
                (await admin.GetUnpaidVisitsAsync()).Where(m => m.MemberId == member.Id || m.MemberId == chooser.Id),
                (await two.Api.GetUnpaidVisitsAsync()).Where(m => m.MemberId == member.Id || m.MemberId == chooser.Id));
            var byRule = await two.Api.RenewMemberAsync(member.Id, month);
            var fromToday = await two.Api.RenewMemberAsync(chooser.Id, month, startDate: today);
            Assert.Equal((end.AddDays(3), end.AddDays(32)), (byRule.StartDate, byRule.EndDate));
            Assert.Equal(today, fromToday.StartDate);
            Assert.DoesNotContain(await two.Api.GetUnpaidVisitsAsync(), m => m.MemberId == member.Id || m.MemberId == chooser.Id);

            // Sent two days later: the server keeps the days on the receipts, and the choice with its desk.
            fx.Time.SetToday(end.AddDays(8));
            two.Offline = false;
            Assert.True(await two.Api.Sync.SyncNowAsync());
            Assert.Equal(0, two.Api.Sync.PendingCount);
            Assert.Empty(two.Api.Sync.Attention);
            Assert.Equal((byRule.StartDate, byRule.EndDate), await LatestAsync(admin, member));
            Assert.Equal((fromToday.StartDate, fromToday.EndDate), await LatestAsync(admin, chooser));
            Assert.Empty(await admin.GetMemberChangesAsync(member.Id));
            var entry = Assert.Single(await admin.GetMemberChangesAsync(chooser.Id));
            Assert.Equal((new RenewalStartChangeDto(today, end.AddDays(5), 1), "Reception L2"), (entry.RenewalStart, entry.Station));
            Assert.DoesNotContain(await admin.GetAlertsAsync(), a => a.MemberId == member.Id || a.MemberId == chooser.Id);
            output.WriteLine($"{await Compare.AssertSameAsync(fx, two)} rows identical after the offline renewals.");
        }
        finally
        {
            await one.DisposeAsync();
            await two.DisposeAsync();
            one.DeleteFiles();
            two.DeleteFiles();
            fx.Time.Set(TestTimeProvider.DefaultStart);
        }
    }

    [Theory]
    [InlineData(true)] // made offline: the receipt already says today, the server keeps it
    [InlineData(false)] // made online: the server decides, from the first visit
    public async Task A_renewal_queued_by_a_v08_station_has_no_start_day_and_still_works(bool offline)
    {
        fx.Time.SetToday(FirstDay.AddDays(offline ? 300 : 400));
        var admin = await fx.AdminAsync();
        var (reception, staff) = await fx.StaffAsync(StaffRole.Reception);
        var member = await admin.NewMemberAsync(firstName: "Queued");
        var end = member.Membership!.EndDate;
        fx.Time.SetToday(end.AddDays(2));
        await ScanAsync(reception, member);
        var today = end.AddDays(4);
        fx.Time.SetToday(today);

        var payload = JsonSerializer.SerializeToElement(new { memberId = member.Id, planId = await admin.PlanIdAsync(1), expectedStart = today }, GymJson.Options);
        var operation = new SyncOperationDto(Guid.NewGuid(), SyncOpKinds.MemberRenew, fx.Time.GetUtcNow().UtcDateTime, staff.Id, offline, payload);
        var result = Assert.Single((await reception.PushSyncAsync(new SyncPushRequest("station-v08", "Reception 8", SyncScopeNames.Reception, [operation]))).Results);

        var expected = offline ? today : end.AddDays(2);
        Assert.Equal((SyncOpStatus.Applied, expected), (result.Status, result.Outcome?.StartDate));
        Assert.Equal((expected, expected.AddDays(29)), await LatestAsync(admin, member));
        Assert.DoesNotContain(await admin.GetAlertsAsync(), a => a.MemberId == member.Id);
        fx.Time.Set(TestTimeProvider.DefaultStart);
    }

    private static async Task<CheckInResultDto> ScanAsync(IGymApi api, MemberDto member)
    {
        var result = await api.CheckInAsync(new CheckInRequest("Reception 1", Code: member.QrCode));
        Assert.Equal(CheckInResult.Expired, result.Result);
        return result;
    }

    private static async Task<(DateOnly Start, DateOnly End)> LatestAsync(GymApiClient admin, MemberDto member)
    {
        var latest = (await admin.GetMemberSubscriptionsAsync(member.Id)).MaxBy(s => s.StartDate)!;
        return (latest.StartDate, latest.EndDate);
    }
}
