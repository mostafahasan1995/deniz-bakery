using Gym.Client.Sample;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Station;

namespace Gym.Tests.Foundation;

/// <summary>Opening, counting and handing over a cash box, for the tills and the reception (A1).</summary>
public sealed class ShiftDeskTests
{
    [Fact]
    public void The_count_is_read_per_currency()
    {
        Assert.Null(CashCount.Read("", " ").Counted);
        Assert.Equal(new CurrencyAmounts(0m, 150_000m), CashCount.Read("150,000", "").Counted);
        Assert.Equal(new CurrencyAmounts(12.5m, 0m), CashCount.Read("0", "12.50").Counted);

        var wrong = CashCount.Read("abc", "-1");
        Assert.False(wrong.IsValid);
        Assert.Null(wrong.Counted);
        Assert.Equal(ShiftText.InvalidPounds, wrong.PoundsError!.Value);
        Assert.Equal(ShiftText.InvalidDollars, wrong.DollarsError!.Value);
    }

    [Fact]
    public void The_difference_names_each_currency()
    {
        Assert.Equal("Short 5,000 SYP · Extra $2.00", ShiftDesk.DifferenceText(new CurrencyAmounts(2m, -5_000m), AppLanguage.English));
        Assert.Equal("Matches", ShiftDesk.DifferenceText(CurrencyAmounts.Zero, AppLanguage.English));
        Assert.Equal("Brush.Bad", ShiftDesk.DifferenceBrush(new CurrencyAmounts(2m, -5_000m)));
        Assert.Equal("Brush.Warning", ShiftDesk.DifferenceBrush(new CurrencyAmounts(2m)));
        Assert.Equal("Brush.Good", ShiftDesk.DifferenceBrush(CurrencyAmounts.Zero));
    }

    [Fact]
    public void The_opening_is_compared_with_what_the_system_says_only_when_it_is_known()
    {
        var box = new CashBoxDto(3, null, "Bar", "البار", CashBoxKind.Cash, 2, null, null, true, new CurrencyAmounts(20m, 100_000m),
            LastCount: new CashBoxCountDto(new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc), "Ahmad", new CurrencyAmounts(20m, 100_000m)));
        var counted = new CurrencyAmounts(20m, 95_000m);

        Assert.Equal(new CurrencyAmounts(0m, -5_000m), ShiftDesk.OpeningGap(box, counted));
        Assert.Equal(CurrencyAmounts.Zero, ShiftDesk.OpeningGap(box, box.Balance));
        Assert.Null(ShiftDesk.OpeningGap(box, null)); // nothing typed yet
        Assert.Null(ShiftDesk.OpeningGap(null, counted));
        Assert.Null(ShiftDesk.OpeningGap(box with { BalanceHidden = true, Balance = CurrencyAmounts.Zero }, counted));

        // Never counted and empty: the count is the box's first balance, not a difference.
        var fresh = box with { LastCount = null, Balance = CurrencyAmounts.Zero };
        Assert.True(ShiftDesk.IsFirstCount(fresh));
        Assert.Null(ShiftDesk.OpeningGap(fresh, counted));
        Assert.False(ShiftDesk.IsFirstCount(fresh with { Balance = new CurrencyAmounts(5m) }));
        Assert.False(ShiftDesk.IsFirstCount(box with { Balance = CurrencyAmounts.Zero })); // emptied after a count
    }

    [Fact]
    public void An_opening_difference_is_one_line_and_a_matching_opening_none()
    {
        var cash = new ShiftCashDto(new(0m, 95_000m), CurrencyAmounts.Zero, CurrencyAmounts.Zero, new(0m, 95_000m), null, null);

        Assert.Null(ShiftDesk.OpeningDifferenceLine(cash, AppLanguage.English));
        Assert.Equal("At the start: Short 5,000 SYP", ShiftDesk.OpeningDifferenceLine(cash with { OpeningDifference = new(0m, -5_000m) }, AppLanguage.English));
    }

    [Fact]
    public async Task An_open_shift_on_another_box_is_not_this_pcs_shift()
    {
        var api = new SampleGymApi();
        await api.LoginAsync("ahmad", SampleGymApi.SamplePassword);
        var bar = await api.GetWorkplaceAsync(AccountingIds.BarSection);
        var cafeteria = (await ShiftDesk.PlaceAsync(api))!;

        Assert.NotNull(await ShiftDesk.CurrentAsync(api, cafeteria));
        Assert.Null(await ShiftDesk.CurrentAsync(api, bar));
        Assert.NotNull(await ShiftDesk.CurrentAsync(api, null));
    }

    [Fact]
    public async Task The_box_is_handed_to_a_colleague_not_to_oneself()
    {
        var api = new SampleGymApi();
        var login = await api.LoginAsync("ahmad", SampleGymApi.SamplePassword);

        var receivers = await ShiftDesk.ReceiversAsync(api, login.Staff.Id);

        Assert.NotEmpty(receivers);
        Assert.DoesNotContain(receivers, r => r.Id == login.Staff.Id);
    }

    [Fact]
    public void A_pc_chooses_the_apps_own_section_or_any_active_one_and_keeps_an_unknown_one()
    {
        List<SectionDto> sections = [.. StationSections.BuiltIn, new SectionDto(9, null, "Shop", "", null, 4, true), new SectionDto(10, null, "Old", "قديم", null, 5, false)];

        var choices = StationSections.Choices(sections, null, AppLanguage.Arabic);
        Assert.Equal(new int?[] { null, 1, 2, 3, 9 }, choices.Select(c => c.Id));
        Assert.Equal("Shop", choices[^1].Name); // no Arabic name: the other one
        Assert.Contains(10, StationSections.Choices(sections, 10, AppLanguage.English).Select(c => c.Id));
        Assert.Equal(new StationSectionChoice(77, "Section 77"), StationSections.Choices(sections, 77, AppLanguage.English)[^1]);
    }
}
