namespace Gym.UI.Updates;

/// <summary>A page that can hold work nobody saved yet (a cart, a filled-in form): an update of this PC waits for it.</summary>
public interface IUnfinishedWork
{
    bool HasUnfinishedWork { get; }
}
