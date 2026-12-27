using Gym.Cafeteria.Sales;
using Gym.Client.Sample;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Tests.Cafeteria;

public sealed class ShiftViewModelTests
{
    private static async Task<(SampleGymApi Api, ShiftViewModel Model)> StartAsync()
    {
        var api = new SampleGymApi();
        var login = await api.LoginAsync("ahmad", SampleGymApi.SamplePassword);
        var model = new ShiftViewModel(api, () => "Cafeteria 1", login.Staff.Id, AppLanguage.English);
        await model.LoadAsync();
        return (api, model);
    }

    [Fact]
    public async Task The_open_shift_is_shown_with_its_totals_and_the_past_shifts_are_listed()
    {
        var (_, model) = await StartAsync();

        Assert.NotNull(model.Current);
        Assert.Same(model.Current, model.Shown);
        Assert.Equal(14, model.Current.SaleCount);
        Assert.Equal(model.Current.Shift.OpeningCash + model.Current.SalesTotal - model.Current.NonCashTotal, model.Current.ExpectedCash); // A1: card sales are not cash
        Assert.NotEmpty(model.Current.Products);
        Assert.True(model.History[0].IsOpen);
        Assert.Contains(model.History, h => !h.IsOpen);
        Assert.All(model.History, h => Assert.Equal("أحمد قاسم", h.Cashier));
        Assert.Equal("14 sales", model.History[0].SalesText);
    }

    [Fact]
    public async Task Closing_the_shift_keeps_the_counted_cash_and_the_difference()
    {
        var (_, model) = await StartAsync();
        var expected = model.Current!.Cash!.Expected;

        var closed = await model.CloseAsync(new CloseShiftRequest(null, "  short by $2.50 ", expected.Minus(new CurrencyAmounts(2.50m, 5_000m))));

        Assert.NotNull(closed.Shift.ClosedAt);
        Assert.Equal(new CurrencyAmounts(-2.50m, -5_000m), closed.Cash!.Difference);
        Assert.Equal("short by $2.50", closed.Shift.Note);
        Assert.Null(model.Current);
        Assert.Same(closed, model.Shown);
        var item = model.History.First(h => h.Id == closed.Shift.Id);
        Assert.False(item.IsOpen);
        Assert.Equal("Cash short", item.StatusText);
    }

    [Fact]
    public async Task A_new_shift_can_be_opened_with_cash_in_the_drawer()
    {
        var (_, model) = await StartAsync();
        await model.CloseAsync(new CloseShiftRequest());

        var shift = await model.OpenAsync(new CurrencyAmounts(20m, 150_000m));

        Assert.Equal("Cafeteria 1", shift.Station);
        Assert.Equal(shift.Id, model.Current?.Shift.Id);
        Assert.Equal(0, model.Current!.SaleCount);
        Assert.Equal(new CurrencyAmounts(20m, 150_000m), model.Current.Cash!.Expected);
        Assert.Equal((model.Place!.CashBox.Id, AccountingIds.CafeteriaBox), (shift.CashBoxId, model.Place.CashBox.Id));
    }

    [Fact]
    public async Task The_shift_summary_splits_what_was_taken_in_dollars_and_in_pounds()
    {
        var (_, model) = await StartAsync();
        var paid = model.Current!.Paid!;

        // The sample pays every third sale in pounds; dollars + the pounds' dollar value = the sales total.
        Assert.True(paid.SypCount > 0);
        Assert.True(paid.Syp > 0);
        Assert.Equal(model.Current.SalesTotal, paid.UsdValue + paid.SypValue);
        Assert.Equal(model.Current.SaleCount, paid.UsdCount + paid.SypCount);
    }
}
