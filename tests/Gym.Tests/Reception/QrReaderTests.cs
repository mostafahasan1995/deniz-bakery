using System.Diagnostics;
using Gym.Camera;
using Gym.Domain;
using Gym.Reception.Logic;

namespace Gym.Tests.Reception;

/// <summary>
/// The QR reader reads every code we make. About 6 of 1,000 codes hold data that looks like a corner square, and ZXing's
/// normal reader never read those (<see cref="QrDecoder"/>). Always the same codes here: a failure is a real one.
/// </summary>
public sealed class QrReaderTests
{
    /// <summary>Codes the normal reader does not read in a perfect picture (found by reading 100,000 codes back).</summary>
    public static TheoryData<string> LookAlikeCodes { get; } =
    [
        "TFS-T39N97JA5JZMEJ4N0366B4D9",
        "TF1-PZKYV4CJTCHGYVHZRZK2RP5V",
        "TF1-00WFSH03DCW0HHWT6SEN1D2S",
        "TF1-08E6SVEK30HX9SES1NHTF1YK",
        "TF1-0ASZMFZ7MYNGTR7QKBZ60PFA",
        "TF1-1AH4F4M44G3100XZMZ754JSJ",
        "TF1-338ZX18KV7P17B5E7A7XY4XN",
        "TF1-3DYJD4ATDMDMA2Y4HCVTR0JF",
        "TFS-W0T52P58HDHF9PEN0XZ1G5QR",
        "TFS-X0KBXYC10SVTX7E263DXVHPV",
    ];

    [Theory]
    [MemberData(nameof(LookAlikeCodes))]
    public void A_code_whose_data_looks_like_a_corner_is_read(string code)
    {
        foreach (var pixelsPerModule in new[] { 4, 6, 16 })
        {
            var (pixels, size) = MemberQr.CreateGray(code, pixelsPerModule);

            Assert.Equal(code, new QrDecoder().DecodeGray(pixels, size, size)); // the camera
            Assert.Equal(code, new QrDecoder(tryHarder: true).DecodeGray(pixels, size, size));
        }
    }

    [Fact]
    public void Every_one_of_5000_fixed_codes_is_read_with_the_camera_settings()
    {
        // On one thread: with every core busy the tests that measure a time fail.
        var decoder = new QrDecoder();
        var notRead = new List<string>();
        for (var seed = 0; seed < 5_000; seed++)
        {
            var code = FixedCode(seed);
            var (pixels, size) = MemberQr.CreateGray(code, 6);
            if (decoder.DecodeGray(pixels, size, size) != code)
            {
                notRead.Add(code);
            }
        }

        Assert.Empty(notRead);
    }

    [Fact]
    public void A_picture_full_of_squares_does_not_hold_the_camera()
    {
        const int Width = 1280;
        const int Height = 720;
        var pixels = new byte[Width * Height];
        for (var i = 0; i < pixels.Length; i++)
        {
            var ring = Math.Max(Math.Abs(i % Width % 42 - 21), Math.Abs(i / Width % 42 - 21)) / 3;
            pixels[i] = ring is 0 or 1 or 3 ? (byte)20 : (byte)230;
        }

        var clock = Stopwatch.StartNew();
        Assert.Null(new QrDecoder().DecodeGray(pixels, Width, Height));

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"{clock.Elapsed.TotalSeconds:0.0} s"); // without the limit 48 s
    }

    // A member or staff code like the generators make, the same for the same number in every run.
    private static string FixedCode(int seed)
    {
        const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
#pragma warning disable CA5394 // Not a secret: the same test codes in every run.
        var random = new Random(seed);
        var text = new string(Enumerable.Range(0, MemberQrCode.RandomLength).Select(_ => Alphabet[random.Next(Alphabet.Length)]).ToArray());
#pragma warning restore CA5394
        return (seed % 2 == 0 ? MemberQrCode.Prefix : StaffCardCode.Prefix) + text;
    }
}
