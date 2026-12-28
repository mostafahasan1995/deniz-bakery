using Gym.Updates;

namespace Gym.Tests.Updates;

/// <summary>A download and the check of a file leave the line and the disk to the gym's work.</summary>
public sealed class TransferPaceTests
{
    /// <summary>A line that gives <paramref name="lineSpeed"/> bytes a second: the seconds and the bytes of every piece.</summary>
    private static List<(double At, long Bytes)> Run(TransferPace pace, double lineSpeed, double seconds)
    {
        const int Piece = 65536;
        var pieces = new List<(double, long)>();
        for (var at = Piece / lineSpeed; at < seconds; at += Piece / lineSpeed)
        {
            pieces.Add((at, Piece));
            at += pace.WaitAfter(Piece, TimeSpan.FromSeconds(at)).TotalSeconds;
        }

        return pieces;
    }

    private static double Speed(List<(double At, long Bytes)> pieces, double from, double until) =>
        pieces.Where(p => p.At >= from && p.At < until).Sum(p => p.Bytes) / (until - from);

    [Theory]
    [InlineData(500_000, 250_000)]
    [InlineData(4_000_000, 2_000_000)]
    [InlineData(100_000_000, TransferPace.MaxDownload / 2)]
    [InlineData(40_000, TransferPace.MinDownload)] // not less: half of a very slow line would never end
    public void A_download_leaves_half_of_the_line_to_the_gym(double line, double expected)
    {
        var pieces = Run(new TransferPace(TransferPace.MaxDownload, shareLine: true), line, 305);
        Assert.InRange(Speed(pieces, 0, 5), 0, TransferPace.MaxDownload * 1.05);
        Assert.InRange(Speed(pieces, 5, 305), expected * 0.9, expected * 1.1);
    }

    [Fact]
    public void Checking_a_file_does_not_take_the_whole_disk()
    {
        var pieces = Run(new TransferPace(TransferPace.MaxCheck, shareLine: false), 500_000_000, 10);
        Assert.InRange(Speed(pieces, 0, 10), TransferPace.MaxCheck * 0.95, TransferPace.MaxCheck * 1.05);
    }

    [Fact]
    public void After_a_pause_of_the_line_it_does_not_catch_up_at_full_speed()
    {
        var pace = new TransferPace(1_000_000, shareLine: false);
        Assert.Equal(TimeSpan.FromSeconds(1), pace.WaitAfter(1_000_000, TimeSpan.Zero));

        // A minute of nothing makes up for two seconds, not for sixty.
        Assert.Equal(TimeSpan.Zero, pace.WaitAfter(1_000_000, TimeSpan.FromSeconds(60)));
        Assert.Equal(TimeSpan.Zero, pace.WaitAfter(1_000_000, TimeSpan.FromSeconds(60)));
        Assert.Equal(TimeSpan.FromSeconds(1), pace.WaitAfter(1_000_000, TimeSpan.FromSeconds(60)));
    }
}
