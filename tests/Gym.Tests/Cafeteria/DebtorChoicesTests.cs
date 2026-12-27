using Gym.Cafeteria.Sales;
using Gym.Contracts;
using Gym.UI;

namespace Gym.Tests.Cafeteria;

/// <summary>Whom a sale on account is written on (A1).</summary>
public sealed class DebtorChoicesTests
{
    private readonly DebtorChoices choices = new(
        [new StaffNameDto(4, "Ahmad Qasem"), new StaffNameDto(6, "Omar Haddad")],
        [new PersonDto(1, "Sami Trainer", "0900111222", null, true), new PersonDto(2, "Old name", null, null, false)],
        AppLanguage.English);

    [Fact]
    public void The_staff_come_first_and_people_no_longer_used_are_left_out()
    {
        Assert.Equal(["Ahmad Qasem", "Omar Haddad", "Sami Trainer"], choices.Filter("").Select(c => c.Title));
        Assert.Equal("Staff", choices.Filter(null)[0].Detail);
    }

    [Fact]
    public void A_known_name_is_found_by_a_part_of_it_or_by_the_phone()
    {
        Assert.Equal(new OnAccountRequest(StaffId: 6), choices.Filter("omar haddad").Single().ToRequest("0999"));
        Assert.Equal(new OnAccountRequest(PersonId: 1), choices.Filter("0900111").Single().ToRequest(null));
    }

    [Fact]
    public void A_name_that_is_not_there_is_offered_as_a_new_person_with_a_phone()
    {
        var added = choices.Filter(" Rami ").Single();

        Assert.Equal((true, "New person: Rami"), (added.IsNew, added.Title));
        Assert.Equal(new OnAccountRequest(PersonName: "Rami", PersonPhone: "0933"), added.ToRequest(" 0933 "));
        Assert.Equal(new OnAccountRequest(PersonName: "Rami"), added.ToRequest(" "));
        Assert.Empty(choices.Filter("12345"));
        Assert.Equal(new[] { false, true }, choices.Filter("Sam").Select(c => c.IsNew));
    }
}
