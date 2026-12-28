namespace Gym.Updates;

/// <summary>
/// Keeps a long transfer in the background: after each piece it says how long to wait, so that the disk and the gym's
/// internet line stay free for the work. With <c>shareLine</c> the first seconds measure what the line gives, and the rest
/// takes half of that.
/// </summary>
internal sealed class TransferPace(double maxBytesPerSecond, bool shareLine)
{
    /// <summary>Never more than this for a download: a fast line does not keep the disk busy.</summary>
    public const double MaxDownload = 8 * 1024 * 1024;

    /// <summary>Checking a file that is on the disk.</summary>
    public const double MaxCheck = 32 * 1024 * 1024;

    /// <summary>Half of a very slow line would never end.</summary>
    public const double MinDownload = 32 * 1024;

    public static readonly TimeSpan Measure = TimeSpan.FromSeconds(5);

    // What a slow moment left unused may be made up for, but not more than this.
    private static readonly TimeSpan Slack = TimeSpan.FromSeconds(2);

    private readonly double max = maxBytesPerSecond;
    private double limit = maxBytesPerSecond;
    private bool measuring = shareLine;
    private long received;
    private TimeSpan due;

    /// <param name="bytes">The piece that was just read.</param>
    /// <param name="elapsed">Since the start of the transfer.</param>
    public TimeSpan WaitAfter(int bytes, TimeSpan elapsed)
    {
        received += bytes;
        if (measuring && elapsed >= Measure)
        {
            measuring = false;
            limit = Math.Clamp(received / elapsed.TotalSeconds / 2, Math.Min(MinDownload, max), max);
        }

        var earliest = elapsed - Slack;
        due = (due > earliest ? due : earliest) + TimeSpan.FromSeconds(bytes / limit);
        return due > elapsed ? due - elapsed : TimeSpan.Zero;
    }
}
