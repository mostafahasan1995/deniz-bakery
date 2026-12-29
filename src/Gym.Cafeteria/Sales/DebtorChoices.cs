using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Cafeteria.Sales;

/// <summary>Someone a sale can be written on: a staff member, a known person, or the new name typed.</summary>
public sealed record DebtorChoice(int? StaffId, int? PersonId, string Name, string? Phone, AppLanguage Language, bool IsTrader = false)
{
    public bool IsNew => StaffId is null && PersonId is null;

    public string Title => IsNew ? CafeteriaStationText.NewPerson.Format(Language, Name) : Name;

    /// <summary>"Staff", "Trader", or the person's phone.</summary>
    public string Detail => StaffId is not null ? CafeteriaStationText.StaffMember.For(Language)
        : IsTrader ? CafeteriaStationText.Trader.For(Language)
        : string.IsNullOrWhiteSpace(Phone) ? CafeteriaStationText.OtherPerson.For(Language)
        : BidiText.Ltr(Phone);

    /// <param name="phone">The phone typed for a new person.</param>
    public OnAccountRequest ToRequest(string? phone) =>
        IsNew ? new OnAccountRequest(PersonName: Name, PersonPhone: string.IsNullOrWhiteSpace(phone) ? null : phone.Trim()) : new OnAccountRequest(StaffId, PersonId);
}

/// <summary>The names to choose from for a sale on account (A1): the staff first, then the people who already bought on account.</summary>
public sealed class DebtorChoices(IReadOnlyList<StaffNameDto> staff, IReadOnlyList<PersonDto> people, AppLanguage language)
{
    private readonly List<DebtorChoice> all =
    [
        .. staff.Select(s => new DebtorChoice(s.Id, null, s.FullName, null, language)),
        .. people.Where(p => p.IsActive).Select(p => new DebtorChoice(null, p.Id, p.Name, p.Phone, language, p.IsTrader)),
    ];

    /// <summary>The names that contain the text; a name that is not there yet comes last as a new person.</summary>
    public IReadOnlyList<DebtorChoice> Filter(string? text)
    {
        var typed = (text ?? "").Trim();
        var query = SearchText.Normalize(typed);
        if (query.Length == 0)
        {
            return all;
        }

        var found = all.Where(c => SearchText.Normalize(c.Name).Contains(query, StringComparison.Ordinal) || (c.Phone ?? "").Contains(typed, StringComparison.Ordinal)).ToList();
        if (all.TrueForAll(c => SearchText.Normalize(c.Name) != query) && typed.Any(char.IsLetter))
        {
            found.Add(new DebtorChoice(null, null, typed, null, language));
        }

        return found;
    }
}
