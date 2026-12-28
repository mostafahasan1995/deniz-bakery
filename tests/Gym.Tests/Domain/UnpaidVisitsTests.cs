using Gym.Contracts;
using Gym.Domain;
using Gym.Infrastructure.Services;
using static Gym.Tests.Domain.Dates;

namespace Gym.Tests.Domain;

/// <summary>
/// Late payment (owner, 2026-12-27): a renewed membership starts on the first day the member came after the old one ended,
/// whatever the payment day; days away are not charged. All cases: a membership that ended on 20 Dec 2026.
/// </summary>
public sealed class UnpaidVisitsTests
{
    private static readonly DateOnly End = D("2026-12-20");

    /// <summary>The start of a renewal paid on <paramref name="paid"/>, from the refused scans of the member.</summary>
    private static DateOnly Start(string paid, int days, string? chosen, params string[] scans)
    {
        var unpaid = UnpaidVisits.Of(End, D(paid), scans.Select(D));
        return SubscriptionRules.ResolveRenewalStartDate(chosen is null ? null : D(chosen), End, D(paid), unpaid?.First, days);
    }

    [Fact]
    public void Away_then_back_and_paid_the_same_day_starts_that_day() =>
        Assert.Equal(D("2027-01-10"), Start("2027-01-10", 30, null, "2027-01-10"));

    [Fact]
    public void Away_and_paid_without_a_visit_starts_today() =>
        Assert.Equal(D("2027-01-10"), Start("2027-01-10", 30, null));

    [Fact]
    public void Came_on_day_7_and_paid_on_day_9_starts_on_day_7()
    {
        // Six days away are not charged; the two days he trained are.
        var start = Start("2026-12-29", 30, null, "2026-12-27", "2026-12-29");

        Assert.Equal(D("2026-12-27"), start);
        Assert.Equal(D("2027-01-25"), SubscriptionRules.CalculateEndDate(start, 30));
    }

    [Fact]
    public void Several_scans_in_one_day_are_one_day()
    {
        var unpaid = UnpaidVisits.Of(End, D("2026-12-24"), [D("2026-12-23"), D("2026-12-22"), D("2026-12-22"), D("2026-12-23"), D("2026-12-22")]);

        Assert.Equal(new UnpaidVisits(D("2026-12-22"), D("2026-12-23"), 2), unpaid);
    }

    [Theory]
    [InlineData("2026-12-20")] // the last valid day
    [InlineData("2026-12-10")]
    public void A_valid_membership_has_no_unpaid_days_and_is_renewed_from_the_day_after_its_end(string today)
    {
        Assert.Null(UnpaidVisits.Of(End, D(today), [D("2026-12-09")]));
        Assert.Equal(End.AddDays(1), Start(today, 30, null, "2026-12-09"));
        Assert.Equal(End.AddDays(1), Start(today, 30, today)); // a chosen day never overlaps the running period
    }

    [Fact]
    public void Only_the_days_after_the_latest_end_through_today_count()
    {
        Assert.Null(UnpaidVisits.Of(null, D("2026-12-24"), [D("2026-12-22")])); // never had a membership
        Assert.Null(UnpaidVisits.Of(End, D("2026-12-24"), []));
        Assert.Null(UnpaidVisits.Of(End, D("2026-12-24"), [D("2026-12-19"), End, D("2026-12-25")]));
        Assert.Equal(new UnpaidVisits(D("2026-12-21"), D("2026-12-24"), 2), UnpaidVisits.Of(End, D("2026-12-24"), [D("2026-12-24"), D("2026-12-21"), End]));
    }

    [Theory]
    [InlineData("2027-01-20", "2026-12-22")] // the 30 days from 22 Dec end on 20 Jan: paid on their last day, still from there
    [InlineData("2027-01-21", "2027-01-21")] // a day later that period would be over: today
    [InlineData("2027-05-01", "2027-05-01")] // one old visit months ago
    public void An_old_visit_whose_period_would_be_over_starts_today(string paid, string expected) =>
        Assert.Equal(D(expected), Start(paid, 30, null, "2026-12-22"));

    [Theory]
    [InlineData("2026-12-24", "2026-12-24", "2026-12-24")] // came today: today
    [InlineData("2026-12-24", "2026-12-23", "2026-12-24")] // came yesterday: that day is over with a one-day plan
    public void A_one_day_plan_starts_today(string paid, string visit, string expected)
    {
        var start = Start(paid, 1, null, visit);

        Assert.Equal(D(expected), start);
        Assert.Equal(start, SubscriptionRules.CalculateEndDate(start, 1));
    }

    [Fact]
    public void Today_can_be_chosen_instead_of_the_first_visit() =>
        Assert.Equal(D("2026-12-29"), Start("2026-12-29", 30, "2026-12-29", "2026-12-27"));

    [Theory]
    [InlineData("2026-12-21", "2026-12-21")] // the day after the end: allowed
    [InlineData("2026-12-20", "2026-12-27")] // the last paid day: it would overlap, so the rule decides
    [InlineData("2026-12-01", "2026-12-27")]
    [InlineData("2026-12-30", "2026-12-27")] // after today
    public void A_chosen_day_counts_only_between_the_day_after_the_end_and_today(string chosen, string expected) =>
        Assert.Equal(D(expected), Start("2026-12-29", 30, chosen, "2026-12-27"));

    [Fact]
    public void A_chosen_day_whose_period_would_be_over_is_not_used() =>
        Assert.Equal(D("2026-12-29"), Start("2026-12-29", 7, "2026-12-21"));

    [Fact]
    public void A_first_membership_starts_today_whatever_day_is_sent() =>
        Assert.Equal(D("2026-12-29"), SubscriptionRules.ResolveRenewalStartDate(D("2026-12-22"), null, D("2026-12-29"), null, 30));

    [Fact]
    public void The_subscription_keeps_the_start_it_is_given()
    {
        var now = new DateTime(2026, 12, 29, 9, 0, 0, DateTimeKind.Utc);
        var renewal = Subscription.Start(Guid.NewGuid(), SubscriptionKind.Membership, 30, 20m, End, D("2026-12-29"), 1, now, startDate: D("2026-12-27"));

        Assert.Equal((D("2026-12-27"), D("2027-01-25"), now), (renewal.StartDate, renewal.EndDate, renewal.CreatedAt));
    }

    [Fact]
    public void A_v08_station_s_operation_keeps_its_receipt_only_when_it_was_offline()
    {
        var old = new MemberRenewOp(Guid.NewGuid(), 1, ExpectedStart: D("2026-12-29"));
        var chosen = old with { StartDate = D("2026-12-27") };

        Assert.Equal(D("2026-12-29"), old.ChosenStart(offline: true));
        Assert.Null(old.ChosenStart(offline: false));
        Assert.Equal(D("2026-12-27"), chosen.ChosenStart(offline: true));
        Assert.Equal(D("2026-12-27"), chosen.ChosenStart(offline: false));
    }

    [Fact]
    public void The_change_log_detail_reads_back()
    {
        var change = new RenewalStartChangeDto(D("2026-12-29"), D("2026-12-27"), 2);

        Assert.Equal("start=2026-12-29;rule=2026-12-27;days=2", RenewalStartDetail.Write(change));
        Assert.Equal(change, RenewalStartDetail.Read(RenewalStartDetail.Write(change)));
        Assert.Null(RenewalStartDetail.Read(null));
        Assert.Null(RenewalStartDetail.Read("a note"));
        Assert.Null(RenewalStartDetail.Read("start=2026-12-29;rule=soon;days=2"));
    }
}
