using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>The groups of "attending without renewing" (owner, 2026-12-27): 3 days or more, 2 days, 1 day; most days first.</summary>
public enum UnpaidGroup
{
    ThreeOrMore,
    Two,
    One,
}

public static class UnpaidGroups
{
    public static UnpaidGroup Of(int days) => days switch
    {
        >= 3 => UnpaidGroup.ThreeOrMore,
        2 => UnpaidGroup.Two,
        _ => UnpaidGroup.One,
    };

    public static LocalText Label(UnpaidGroup group) => group switch
    {
        UnpaidGroup.ThreeOrMore => UnpaidVisitsText.ThreeOrMore,
        UnpaidGroup.Two => UnpaidVisitsText.TwoDays,
        _ => UnpaidVisitsText.OneDay,
    };

    /// <summary>"3 days or more: 2 members".</summary>
    public static string LabelWithCount(UnpaidGroup group, int count, AppLanguage language) =>
        BidiText.FixNumbers(Label(group).For(language) + ": " + AdminText.MemberCount(count, language), language);

    /// <summary>The groups that have someone, most days first, a line each: "3 days or more: 2 members".</summary>
    public static string Summary(IEnumerable<UnpaidMemberDto> members, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(members);
        return string.Join("\n", members.GroupBy(m => Of(m.Days)).OrderBy(g => g.Key).Select(g => LabelWithCount(g.Key, g.Count(), language)));
    }
}
