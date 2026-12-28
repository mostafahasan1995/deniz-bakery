// Temporary measurement (not part of the product): which QR codes are not read back, how often, and why.
using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using OpenCvSharp;
using QRCoder;
using ZXing;
using ZXing.Common;
using ZXing.Multi.QrCode;
using ZXing.QrCode;
using ZXing.QrCode.Internal;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
const string alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
string Code(string prefix, int seed)
{
    var random = new Random(seed);
    return prefix + new string(Enumerable.Range(0, 24).Select(_ => alphabet[random.Next(32)]).ToArray());
}

var n = int.Parse(args[0]);
var codes = Enumerable.Range(0, n).Select(i => Code(i % 2 == 0 ? "TF1-" : "TFS-", i)).ToArray();

static bool[][] Modules(string text, QRCodeGenerator.ECCLevel level)
{
    using var data = QRCodeGenerator.GenerateQrCode(text, level);
    var m = data.ModuleMatrix; // with a quiet zone of 4
    var size = m.Count - 8;
    return Enumerable.Range(0, size).Select(r => Enumerable.Range(0, size).Select(c => m[r + 4][c + 4]).ToArray()).ToArray();
}

static (byte[] Pixels, int Size) Draw(bool[][] m, int scale, int border)
{
    var size = (m.Length + 2 * border) * scale;
    var pixels = new byte[size * size];
    for (var y = 0; y < size; y++)
    {
        for (var x = 0; x < size; x++)
        {
            int r = y / scale - border, c = x / scale - border;
            pixels[y * size + x] = r >= 0 && c >= 0 && r < m.Length && c < m.Length && m[r][c] ? (byte)0 : (byte)255;
        }
    }

    return (pixels, size);
}

static string? Zx(byte[] p, int w, int h, bool harder, bool pure = false)
{
    var reader = new BarcodeReaderGeneric { AutoRotate = false, Options = new DecodingOptions { PossibleFormats = [BarcodeFormat.QR_CODE], TryHarder = harder, PureBarcode = pure } };
    return reader.Decode(p, w, h, RGBLuminanceSource.BitmapFormat.Gray8)?.Text;
}

static BinaryBitmap Bitmap(byte[] p, int w, int h, bool global = false)
{
    var source = new RGBLuminanceSource(p, w, h, RGBLuminanceSource.BitmapFormat.Gray8);
    return new BinaryBitmap(global ? new GlobalHistogramBinarizer(source) : new HybridBinarizer(source));
}

static string? Multi(byte[] p, int w, int h, bool harder)
{
    var hints = new Dictionary<DecodeHintType, object>();
    if (harder) { hints[DecodeHintType.TRY_HARDER] = true; }
    return new QRCodeMultiReader().decodeMultiple(Bitmap(p, w, h), hints)?.FirstOrDefault()?.Text;
}

void Measure(string name, Func<string, string?> read)
{
    var failed = new ConcurrentBag<string>();
    var wrong = 0;
    Parallel.ForEach(codes, code =>
    {
        string? text;
        try { text = read(code); } catch (Exception ex) { text = "EX " + ex.GetType().Name; }
        if (text != code) { failed.Add(code); if (text is not null) { Interlocked.Increment(ref wrong); } }
    });
    Console.WriteLine($"{name,-62} {failed.Count,6} of {codes.Length} ({100.0 * failed.Count / codes.Length:0.000} %), wrong text {wrong}; e.g. {string.Join(' ', failed.Order().Take(3))}");
}

const QRCodeGenerator.ECCLevel Q = QRCodeGenerator.ECCLevel.Q;

static string? Best(byte[] p, int w, int h) => Zx(p, w, h, false) ?? Multi(p, w, h, false);

Measure("modules decoded directly", code => new Decoder().decode(Modules(code, Q), null)?.Text);
foreach (var scale in new[] { 2, 3, 4, 6, 16 })
{
    Measure($"{scale} px, today", code => { var (p, s) = Draw(Modules(code, Q), scale, 4); return Zx(p, s, s, false); });
    Measure($"{scale} px, multi", code => { var (p, s) = Draw(Modules(code, Q), scale, 4); return Multi(p, s, s, false); });
    Measure($"{scale} px, today then multi", code => { var (p, s) = Draw(Modules(code, Q), scale, 4); return Best(p, s, s); });
}

// Why: the search of the three corner squares goes down the picture and stops at the first three that look alike.
var bad = new ConcurrentBag<string>();
var why = new ConcurrentDictionary<string, int>();
Parallel.ForEach(codes, code =>
{
    var (p, s) = Draw(Modules(code, Q), 4, 4);
    if (Zx(p, s, s, false) == code) { return; }
    bad.Add(code);
    var seen = new List<(double X, double Y)>();
    new QRCodeReader().decode(Bitmap(p, s, s), new Dictionary<DecodeHintType, object>
    {
        [DecodeHintType.NEED_RESULT_POINT_CALLBACK] = new ResultPointCallback(q => seen.Add((q.X / 4 - 4, q.Y / 4 - 4))),
    });
    bool Near((double X, double Y) q, double x, double y) => Math.Abs(q.X - x) < 1 && Math.Abs(q.Y - y) < 1;
    var last = seen.Any(q => Near(q, 3.5, 21.5));
    var inData = seen.Count(q => !Near(q, 3.5, 21.5) && !Near(q, 3.5, 3.5) && !Near(q, 21.5, 3.5) && !Near(q, 18.5, 18.5));
    var reason = $"bottom-left corner reached by the search: {last}; look-alikes in the data: {(inData > 0 ? "yes" : "no")}";
    why.AddOrUpdate(reason, 1, (_, v) => v + 1);
});
foreach (var r in why.OrderByDescending(r => r.Value)) { Console.WriteLine($"why: {r.Value,5}  {r.Key}"); }
var badCodes = bad.Order(StringComparer.Ordinal).ToArray();
Console.WriteLine($"bad at 4 px: {badCodes.Length}; {string.Join(' ', badCodes.Take(40))}");
foreach (var turn in new[] { 1, 2, 3 })
{
    var read = badCodes.Count(code =>
    {
        var m = Modules(code, Q);
        for (var i = 0; i < turn; i++) { var from = m; m = Enumerable.Range(0, from.Length).Select(r => Enumerable.Range(0, from.Length).Select(c => from[from.Length - 1 - c][r]).ToArray()).ToArray(); }
        var (p, s) = Draw(m, 4, 4);
        return Zx(p, s, s, false) == code;
    });
    Console.WriteLine($"the same bad codes, turned {turn * 90} degrees, today: {read} of {badCodes.Length} are read");
}

foreach (var known in new[] { "TFS-T39N97JA5JZMEJ4N0366B4D9" })
{
    foreach (var scale in new[] { 2, 3, 4, 6, 16 }) { var (p, s) = Draw(Modules(known, Q), scale, 4); Console.WriteLine($"{known} {scale} px: today {Zx(p, s, s, true) ?? "null"}, multi {Multi(p, s, s, false) ?? "null"}"); }
}

(byte[] Pixels, int W, int H) Frame(string code, int pose, double degrees, double tiltBy)
{
    var random = new Random(HashCode2(code, pose));
    var (p, s) = Draw(Modules(code, Q), 8, 4);
    using var qr = new Mat(s, s, MatType.CV_8UC1);
    Marshal.Copy(p, 0, qr.Data, p.Length);
    using var frame = new Mat(720, 1280, MatType.CV_8UC1, new Scalar(90));
    var side = 33 * (5 + 5 * random.NextDouble());            // 5 to 10 px per module
    var angle = (random.NextDouble() - 0.5) * 2 * degrees * Math.PI / 180;
    double cx = 640 + random.Next(-200, 200), cy = 360 + random.Next(-100, 100);
    Point2f Corner(double x, double y)
    {
        var tilt = 1 + (random.NextDouble() - 0.5) * tiltBy;
        return new((float)(cx + side * tilt * (x * Math.Cos(angle) - y * Math.Sin(angle))), (float)(cy + side * tilt * (x * Math.Sin(angle) + y * Math.Cos(angle))));
    }

    var to = new[] { Corner(-.5, -.5), Corner(.5, -.5), Corner(.5, .5), Corner(-.5, .5) };
    using var transform = Cv2.GetPerspectiveTransform([new(0, 0), new(s, 0), new(s, s), new(0, s)], to);
    Cv2.WarpPerspective(qr, frame, transform, frame.Size(), InterpolationFlags.Area, BorderTypes.Transparent);
    Cv2.GaussianBlur(frame, frame, new Size(0, 0), 0.8 + random.NextDouble() * 0.8);
    var pixels = new byte[1280 * 720];
    Marshal.Copy(frame.Data, pixels, 0, pixels.Length);
    for (var i = 0; i < pixels.Length; i++) { pixels[i] = (byte)Math.Clamp(pixels[i] * 0.8 + 20 + random.Next(-8, 9), 0, 255); }
    return (pixels, 1280, 720);
}

static int HashCode2(string code, int pose) => code.Aggregate(pose * 7919, (h, c) => unchecked(h * 31 + c));


void Camera(string what, string[] some, int poses, double degrees, double tilt)
{
    foreach (var (name, read) in new (string, Func<byte[], int, int, string?>)[]
    {
        ("today", (p, w, h) => Zx(p, w, h, false)),
        ("multi", (p, w, h) => Multi(p, w, h, false)),
        ("today then multi", Best),
    })
    {
        var misses = new ConcurrentDictionary<string, int>();
        Parallel.ForEach(some, code => misses[code] = Enumerable.Range(0, poses).Count(pose => { var (p, w, h) = Frame(code, pose, degrees, tilt); return read(p, w, h) != code; }));
        var never = misses.Where(m => m.Value == poses).Select(m => m.Key).ToArray();
        Console.WriteLine($"camera, {what}, {name}: {misses.Values.Sum()} of {some.Length * poses} frames missed ({100.0 * misses.Values.Sum() / (some.Length * poses):0.00} %); worst code {misses.Values.Max()} of {poses}; codes missed in at least half of the frames: {misses.Values.Count(v => v * 2 >= poses)}; never read: {never.Length} {string.Join(' ', never.Take(3))}");
    }
}

Camera("any codes, up to 22 degrees", codes.Take(1500).ToArray(), 10, 22, 0.12);
Camera("bad codes, up to 22 degrees", badCodes.Take(200).ToArray(), 40, 22, 0.12);
Camera("bad codes, held straight (up to 2 degrees)", badCodes.Take(200).ToArray(), 40, 2, 0.01);

// The time per frame without a code (the camera looks 8 times a second): grey, noise, a busy picture of squares
foreach (var kind in new[] { "plain", "noise", "squares" })
{
    var random = new Random(5);
    var pixels = new byte[1280 * 720];
    for (var y = 0; y < 720; y++)
    {
        for (var x = 0; x < 1280; x++)
        {
            int dx = Math.Abs(x % 42 - 21), dy = Math.Abs(y % 42 - 21), ring = Math.Max(dx, dy) / 3;
            pixels[y * 1280 + x] = kind switch { "plain" => 120, "noise" => (byte)random.Next(256), _ => ring is 0 or 1 or 3 ? (byte)20 : (byte)230 };
        }
    }

    foreach (var (name, read) in new (string, Func<byte[], int, int, string?>)[] { ("today", (p, w, h) => Zx(p, w, h, false)), ("today then multi", Best) })
    {
        read(pixels, 1280, 720);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        string? text = null;
        for (var i = 0; i < 5; i++) { text = read(pixels, 1280, 720); }
        Console.WriteLine($"frame without a code, {kind}, {name}: {clock.Elapsed.TotalMilliseconds / 5:0.0} ms ({text ?? "nothing"})");
    }
}
