using Gym.Admin;
using Gym.Admin.Logic;
using Gym.Admin.Pages;
using Gym.Client.Sample;
using Gym.Contracts;
using Gym.Domain;
using Gym.Reception;
using Gym.Reception.Logic;
using Gym.UI;
using Gym.UI.Shell;
using Gym.UI.Station;
using static Gym.Tests.Domain.Dates;

namespace Gym.Tests.Admin;

/// <summary>"Attending without renewing" on the screens: the renewal's start day, the check-in card, the list, the day's notice.</summary>
public sealed class UnpaidVisitsScreenTests
{
    private readonly SampleGymApi api = new();

    [Fact]
    public void The_renewal_preview_starts_on_the_first_visit_or_today_when_chosen()
    {
        DateOnly end = D("2026-12-20"), today = D("2026-12-29"), visit = D("2026-12-27");

        Assert.Equal(new PeriodPreview(visit, D("2027-01-25"), false), RenewPreview.For(end, today, 30, visit, fromToday: false));
        Assert.Equal(new PeriodPreview(today, D("2027-01-27"), false), RenewPreview.For(end, today, 30, visit, fromToday: true));
        Assert.Equal(new PeriodPreview(today, today, false), RenewPreview.For(end, today, 1, visit, fromToday: false)); // that day is over
        Assert.Equal(new PeriodPreview(today, D("2027-01-27"), false), RenewPreview.For(end, today, 30, null, fromToday: false));
        Assert.Equal(new PeriodPreview(D("2027-01-05"), D("2027-02-03"), true), RenewPreview.For(D("2027-01-04"), today, 30, null, fromToday: true));
    }

    [Fact]
    public void The_check_in_card_says_the_days_attended_and_the_first_one()
    {
        var expired = Scan(CheckInResult.Expired) with { UnpaidVisits = new UnpaidVisitsDto(D("2026-12-21"), D("2026-12-24"), 3) };

        var english = CheckInCard.For(expired, "18:42", AppLanguage.English);
        Assert.Equal($"Attended without paying: 3 days · first day {DateText.ShortDate(D("2026-12-21"), AppLanguage.English)}", english.UnpaidText);
        var arabic = CheckInCard.For(expired, "18:42", AppLanguage.Arabic).UnpaidText;
        Assert.StartsWith("داوم بلا دفع: ", arabic, StringComparison.Ordinal);
        Assert.Contains("أول يوم", arabic, StringComparison.Ordinal);

        Assert.Equal("", CheckInCard.For(Scan(CheckInResult.Expired), "18:42", AppLanguage.English).UnpaidText);
        Assert.Equal("", CheckInCard.For(Scan(CheckInResult.Active) with { UnpaidVisits = expired.UnpaidVisits }, "18:42", AppLanguage.English).UnpaidText);
    }

    [Theory]
    [InlineData(1, UnpaidGroup.One)]
    [InlineData(2, UnpaidGroup.Two)]
    [InlineData(3, UnpaidGroup.ThreeOrMore)]
    [InlineData(12, UnpaidGroup.ThreeOrMore)]
    public void The_groups_go_by_the_days_attended(int days, UnpaidGroup group) => Assert.Equal(group, UnpaidGroups.Of(days));

    [Fact]
    public async Task The_sample_list_has_every_group_most_days_first_and_the_dashboard_counts_it()
    {
        var list = await api.GetUnpaidVisitsAsync();

        Assert.Equal(new[] { 5, 3, 2, 1, 1 }, list.Select(m => m.Days));
        Assert.All(list, m => Assert.True(m.EndDate < m.FirstVisit && m.FirstVisit <= m.LastVisit && m.LastVisit <= api.Today));
        Assert.Contains(list, m => m.LastVisit == api.Today);
        Assert.Equal(list.Count, (await api.GetDashboardAsync()).AttendingUnpaid);
        Assert.Equal("3 days or more: 2 members\n2 days: 1 member\n1 day: 2 members", UnpaidGroups.Summary(list, AppLanguage.English));
        Assert.Equal(3, UnpaidGroups.Summary(list, AppLanguage.Arabic).Split('\n').Length);
        foreach (var row in list)
        {
            var member = await api.GetMemberAsync(row.MemberId);
            Assert.Equal(SubscriptionStatus.Expired, member.Membership?.Status);
            Assert.Equal(new UnpaidVisitsDto(row.FirstVisit, row.LastVisit, row.Days), member.UnpaidVisits);
        }
    }

    [Fact]
    public async Task A_sample_renewal_starts_on_the_first_visit_and_today_when_chosen_is_in_the_change_log()
    {
        var plan = (await api.GetPlansAsync()).First(p => p.Days == 30);
        var list = await api.GetUnpaidVisitsAsync();
        var (byRule, chosen) = (list[0], list[1]);

        Assert.Equal(byRule.FirstVisit, (await api.RenewMemberAsync(byRule.MemberId, plan.Id)).StartDate);
        Assert.Equal(api.Today, (await api.RenewMemberAsync(chosen.MemberId, plan.Id, startDate: api.Today)).StartDate);

        Assert.DoesNotContain(await api.GetUnpaidVisitsAsync(), m => m.MemberId == byRule.MemberId || m.MemberId == chosen.MemberId);
        var entry = Assert.Single(await api.GetMemberChangesAsync(chosen.MemberId), c => c.RenewalStart?.Start == api.Today);
        Assert.Equal(new RenewalStartChangeDto(api.Today, chosen.FirstVisit, chosen.Days), entry.RenewalStart);
        var line = Assert.Single(AlertMessages.ChangedFields(entry, AppLanguage.English));
        Assert.Equal(
            $"Started on {DateText.ShortDate(api.Today, AppLanguage.English)} instead of {DateText.ShortDate(chosen.FirstVisit, AppLanguage.English)} · days attended without paying: 3",
            line);
    }

    [Fact]
    public void The_notice_is_due_once_a_day_and_the_day_starts_at_five()
    {
        var morning = new DateTime(2026, 12, 29, 9, 0, 0, DateTimeKind.Local);

        Assert.True(DailyNoticeRule.IsDue(null, morning));
        Assert.True(DailyNoticeRule.IsDue(D("2026-12-28"), morning));
        Assert.False(DailyNoticeRule.IsDue(DailyNoticeRule.DayOf(morning), morning.AddHours(12)));
        Assert.Equal(D("2026-12-29"), DailyNoticeRule.DayOf(morning.Date.AddDays(1).AddHours(1))); // 1:00 at night still counts for the 29th
        Assert.True(DailyNoticeRule.IsDue(DailyNoticeRule.DayOf(morning), morning.AddDays(1)));
    }

    [Fact]
    public void Each_app_keeps_its_own_notice_day_on_the_pc()
    {
        var folder = Path.Combine(Path.GetTempPath(), "deniz-notice-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new StationSettingsStore(Path.Combine(folder, "station.json"));
            store.Save(new StationSettings { StationName = "Reception 1" }.WithNoticeDay(GymApp.Reception, D("2026-12-29")));

            var settings = store.Load();
            Assert.Equal(D("2026-12-29"), settings.NoticeDayOf(GymApp.Reception));
            Assert.Null(settings.NoticeDayOf(GymApp.Admin));
            settings = settings.WithNoticeDay(GymApp.Admin, D("2026-12-28"));
            Assert.Equal((D("2026-12-28"), D("2026-12-29")), (settings.NoticeDayOf(GymApp.Admin), settings.NoticeDayOf(GymApp.Reception)));
            Assert.Same(settings, settings.WithNoticeDay(GymApp.Cafeteria, D("2026-12-29")));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Reception_opens_the_list_from_its_notice_and_the_shops_Admin_does_not_show_it()
    {
        Assert.Equal(UnpaidVisitsPage.Id, ReceptionApp.Definition.DailyNotice?.PageId);
        Assert.Contains(ReceptionApp.Definition.Pages, p => p.Id == UnpaidVisitsPage.Id);
        Assert.Null(AdminApp.Definition.DailyNotice);
        Assert.DoesNotContain(AdminApp.Definition.Pages, p => p.Id == UnpaidVisitsPage.Id);

        var allowed = new AccessDto(false, [PermissionNames.MembersView]);
        Assert.True(AdminAccess.CanOpen(UnpaidVisitsPage.Id, allowed));
        Assert.True(ReceptionPermissions.CanOpenPage(UnpaidVisitsPage.Id, allowed));
        Assert.False(AdminAccess.CanOpen(UnpaidVisitsPage.Id, AccessDto.None));
        Assert.False(ReceptionPermissions.CanOpenPage(UnpaidVisitsPage.Id, AccessDto.None));
    }

    private static CheckInResultDto Scan(CheckInResult result) => new(
        1, result, CheckInRules.IsAdmitted(result), new DateTime(2026, 12, 24, 15, 42, 0, DateTimeKind.Utc), "Reception 1", CheckInMethod.QrCode,
        Guid.NewGuid(), 231, "#00231", "Omar Al-Khatib", MemberType.Regular, null, D("2026-12-20"), 0, 4, null);
}
