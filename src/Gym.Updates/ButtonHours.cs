namespace Gym.Updates;

/// <summary>
/// The hours of the update button in the server PC's local time: from <see cref="From"/> (included) to <see cref="Until"/>
/// (not included), also over midnight. The same time twice: always.
/// </summary>
public readonly record struct ButtonHours(TimeOnly From, TimeOnly Until)
{
    public bool IsAlways => From == Until;

    public bool Contains(TimeOnly time) => IsAlways || time.IsBetween(From, Until);

    /// <summary>The time until the button comes or goes; null when it always shows.</summary>
    public TimeSpan? UntilChange(TimeOnly time) => IsAlways ? null : (Contains(time) ? Until : From) - time;
}
