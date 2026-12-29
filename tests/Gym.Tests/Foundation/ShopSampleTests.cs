using Gym.Cafeteria;
using Gym.Client.Sample;
using Gym.Contracts;
using Gym.Domain;

namespace Gym.Tests.Foundation;

/// <summary>The sample data of the Admin app and the Cashier (smoke screenshots): the shop's people and places, nothing of the gym.</summary>
public sealed class ShopSampleTests
{
    private static readonly DateOnly Today = new(2026, 11, 27);

    [Fact]
    public async Task The_shops_sample_has_no_members_and_the_shops_staff_shifts_and_places()
    {
        var api = new SampleGymApi(Today, shop: true);

        var dashboard = await api.GetDashboardAsync();
        Assert.Equal((0, 0, 0m), (dashboard.CheckInsToday, dashboard.ActiveMembers, dashboard.RevenueSubscriptions));
        Assert.True(dashboard.RevenueCafeteria > 0);
        Assert.Equal(PositionCodes.Shop, (await api.GetPositionsAsync()).Select(p => p.Code!));
        Assert.Equal(["المعمل", "الصالة – صباحي", "الصالة – مسائي"], (await api.GetWorkShiftsAsync()).Select(s => s.NameAr));
        Assert.Equal(["المعمل", "الصالة"], (await api.GetSectionsAsync()).Select(s => s.NameAr));
        Assert.Equal(["المستودع الرئيسي (مواد أولية)", "مستودع المحل"], (await api.GetWarehousesAsync()).Select(w => w.NameAr));
        Assert.DoesNotContain(await api.GetCashBoxesAsync(), b => b.NameAr.Contains("الاستقبال", StringComparison.Ordinal));
        Assert.DoesNotContain(await api.GetStaffAsync(), s => s.Type is StaffType.Reception or StaffType.ClubTrainer);
        Assert.All(await api.GetAlertsAsync(), a => Assert.StartsWith("Cashier", a.Station, StringComparison.Ordinal));
        Assert.All(await api.GetSalesAsync(Today, Today), s => Assert.StartsWith("Cashier", s.Station, StringComparison.Ordinal));
    }

    [Fact]
    public void The_cashier_app_has_no_gym_page()
    {
        Assert.All(ShopParts.GymPages, id => Assert.DoesNotContain(CafeteriaApp.Definition.Pages, p => p.Id == id));
        Assert.All(CafeteriaApp.Definition.Pages, p =>
        {
            Assert.DoesNotContain(new[] { "النادي", "مشترك", "الكافتيريا" }, w => p.Label.Ar.Contains(w, StringComparison.Ordinal));
            Assert.DoesNotContain(new[] { "gym", "member", "cafeteria" }, w => p.Label.En.Contains(w, StringComparison.OrdinalIgnoreCase));
        });
    }
}
