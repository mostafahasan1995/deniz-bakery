using Gym.Admin;
using Gym.Admin.Logic;
using Gym.Admin.Pages;
using Gym.Client.Sample;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Tests.Admin;

/// <summary>The Admin app's "Sign in staff" page: three ways to sign in (a card's code, a name or ID number, a tapped card).</summary>
public sealed class StaffSignInTests
{
    private static readonly DateOnly Today = new(2026, 11, 26); // a Thursday: nobody's day off

    [Fact]
    public async Task The_three_ways_give_the_same_person_the_same_punch()
    {
        foreach (var way in new[] { "card", "id", "name", "tap" })
        {
            var api = new SampleGymApi(Today, shop: true);
            var chef = (await api.GetEmployeesAsync()).First(e => e.PositionNameAr == "شيف عام");
            foreach (var punch in await api.GetPunchesAsync(Today, Today, chef.Staff.Id))
            {
                await api.VoidPunchAsync(punch.Id, new VoidPunchRequest("Test"));
            }

            var days = await api.GetAttendanceDaysAsync(Today, Today);
            PunchRequest? Typed(string text) => StaffSignInLogic.RequestFor(text, StaffSignInLogic.Cards(days, text, AppLanguage.Arabic), "Admin");
            var request = way switch
            {
                "card" => Typed((await api.GetAttendanceCardAsync(chef.Staff.Id))!.Code),
                "id" => Typed(chef.NationalNo!),
                "name" => Typed(chef.Staff.FullName),
                _ => new PunchRequest("Admin", StaffId: StaffSignInLogic.Cards(days, null, AppLanguage.Arabic).Single(c => c.StaffId == chef.Staff.Id).StaffId),
            };

            Assert.NotNull(request);
            var at = Today.ToDateTime(new TimeOnly(7, 1), DateTimeKind.Local).ToUniversalTime();
            var result = await api.PunchAtAsync(request, at);
            Assert.Equal((PunchOutcome.Recorded, chef.Staff.Id, PunchDirection.In), (result.Outcome, result.StaffId, result.Punch!.Direction));
            Assert.Equal((new TimeOnly(7, 0), new TimeOnly(17, 0)), (result.ShiftStart, result.ShiftEnd)); // the workshop's shift
            var after = StaffSignInLogic.Cards(await api.GetAttendanceDaysAsync(Today, Today), null, AppLanguage.English).Single(c => c.StaffId == chef.Staff.Id);
            Assert.Equal((StaffSignInState.In, "Since 07:01"), (after.State, after.Detail));
        }
    }

    [Fact]
    public async Task The_cards_show_who_has_not_signed_in_yet_first_then_who_is_in()
    {
        var api = new SampleGymApi(Today, shop: true);
        var cards = StaffSignInLogic.Cards(await api.GetAttendanceDaysAsync(Today, Today), "", AppLanguage.English);

        Assert.Equal((await api.GetEmployeesAsync(includeInactive: false)).Count, cards.Count);
        Assert.Equal(cards.Select(c => c.State).Order(), cards.Select(c => c.State));
        Assert.Contains(cards, c => c.State == StaffSignInState.In);
        Assert.All(cards.Where(c => c.State == StaffSignInState.NotYet), c => Assert.Equal("Not yet · 15:00–23:00", c.Detail));
        Assert.Contains(cards, c => c.State == StaffSignInState.NotYet);
    }

    [Fact]
    public void Enter_signs_in_only_when_the_name_fits_one_person()
    {
        StaffSignInCard[] two = [new(1, "أحمد قاسم", StaffSignInState.In, ""), new(2, "أحمد ديب", StaffSignInState.NotYet, "")];

        Assert.Null(StaffSignInLogic.RequestFor("احمد", two, "Admin"));
        Assert.Null(StaffSignInLogic.RequestFor(" ", two[..1], "Admin"));
        Assert.Null(StaffSignInLogic.RequestFor("nobody", [], "Admin"));
        Assert.Equal(new PunchRequest("Admin", StaffId: 2), StaffSignInLogic.RequestFor("ديب", two[1..], "Admin"));
        Assert.Equal(new PunchRequest("Admin", NationalNo: "01020011223"), StaffSignInLogic.RequestFor("٠١٠٢٠٠١١٢٢٣", [], "Admin"));
    }

    [Fact]
    public void The_page_is_in_the_staff_group_for_the_sign_in_permission_only()
    {
        Assert.Contains(AdminApp.Definition.Pages, p => p.Id == StaffSignInPage.Id && p.Group == AdminNav.Staff);
        Assert.True(AdminAccess.CanOpen(StaffSignInPage.Id, new AccessDto(false, [PermissionNames.StaffAttendance])));
        Assert.False(AdminAccess.CanOpen(StaffSignInPage.Id, new AccessDto(false, [PermissionNames.Attendance])));
        Assert.DoesNotContain(StationManagement.Pages, p => p.Id == StaffSignInPage.Id); // the Reception app has its own
    }
}
