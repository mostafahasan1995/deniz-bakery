using System.Runtime.ExceptionServices;

namespace Gym.Tests.Cafeteria;

/// <summary>
/// Runs WPF code on its own STA thread (WPF elements need one; xUnit threads are MTA), one at a time: test classes run in
/// parallel, and WPF building its static parts on several threads at once can wait for itself forever.
/// </summary>
internal static class Sta
{
    /// <summary>Held by the one test that runs WPF code now.</summary>
    public static readonly Lock Gate = new();

    public static void Run(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
#pragma warning disable CA1031 // Rethrown on the test thread below.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        lock (Gate)
        {
            thread.Start();
            thread.Join();
        }

        if (error is not null)
        {
            ExceptionDispatchInfo.Capture(error).Throw();
        }
    }
}
