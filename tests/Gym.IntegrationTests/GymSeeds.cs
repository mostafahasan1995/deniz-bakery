using System.Runtime.CompilerServices;

namespace Gym.IntegrationTests;

/// <summary>The tests cover the hidden gym parts too: their databases start with the gym's positions and shifts.</summary>
internal static class GymSeeds
{
#pragma warning disable CA2255 // A test assembly: set before the first database is made.
    [ModuleInitializer]
    internal static void Use() => AppContext.SetSwitch(DatabaseInitializer.GymSeedsSwitch, true);
#pragma warning restore CA2255
}
