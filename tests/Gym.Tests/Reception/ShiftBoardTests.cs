using Gym.Client.Sample;
using Gym.Contracts;
using Gym.Domain;
using Gym.Reception.Logic;
using Gym.UI.Station;

namespace Gym.Tests.Reception;

/// <summary>The reception's cash box (A1): open with a count, take payments, count and hand over.</summary>
public sealed class ShiftBoardTests
{
    [Fact]
    public async Task The_reception_box_is_opened_takes_a_renewal_and_is_counted_and_handed_over()
    {
        var api = new SampleGymApi();
        var login = await api.LoginAsync("sara", SampleGymApi.SamplePassword);
        var board = new ShiftBoard(api, () => "Reception 1", login.Staff.Id);
        await board.LoadAsync();
        Assert.Null(board.Current);
        Assert.Equal(AccountingIds.ReceptionBox, board.Place!.CashBox.Id);

        await board.OpenAsync(new CurrencyAmounts(50m, 400_000m));
        var member = (await api.SearchMembersAsync(pageSize: 1)).Items[0];
        var plan = (await api.GetPlansAsync())[0];
        await api.RenewMemberAsync(member.Id, plan.Id);
        await board.LoadAsync();

        var expected = new CurrencyAmounts(50m + plan.Price, 400_000m);
        Assert.Equal(expected, board.Current!.Cash!.Expected);
        Assert.Equal((CashMovementType.Subscription, plan.Price), (board.Current.CashLines!.Single().Type, board.Current.CashLines!.Single().Amount));

        var closed = await board.CloseAsync(new CloseShiftRequest(Counted: expected.Minus(new CurrencyAmounts(0m, 10_000m)), HandToStaffId: 4));

        Assert.Equal(new CurrencyAmounts(0m, -10_000m), closed.Cash!.Difference);
        Assert.Equal(4, closed.Shift.HandedToId);
        Assert.Null(board.Current);
        Assert.Same(closed, board.Shown);
        Assert.Equal(closed.Shift.Id, Assert.Single(board.History).Shift.Id);
    }

    [Fact]
    public async Task An_opening_that_differs_from_the_system_is_accepted_and_stays_on_the_shift()
    {
        var api = new SampleGymApi();
        var login = await api.LoginAsync("sara", SampleGymApi.SamplePassword);
        var board = new ShiftBoard(api, () => "Reception 1", login.Staff.Id);
        await board.LoadAsync();
        var box = board.Place!.CashBox;
        var counted = box.Balance.Minus(new CurrencyAmounts(0m, 5_000m));

        Assert.Equal(new CurrencyAmounts(0m, -5_000m), ShiftDesk.OpeningGap(board.Place, counted));
        await board.OpenAsync(counted);

        Assert.Equal(new CurrencyAmounts(0m, -5_000m), board.Current!.Cash!.OpeningDifference);
        Assert.Equal(counted, board.Current.Cash.Expected);
    }
}
