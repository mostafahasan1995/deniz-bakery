// Temporary measurement (not part of the product): which QR codes are not read back, how often, and why.
using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using OpenCvSharp;
using QRCoder;
using ZXing;
using ZXing.Common;
using ZXing.Multi.QrCode;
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

static int Mask(bool[][] m)
{
    // Format information next to the top left finder: bits 14..10 = (8,0)..(8,4), XOR 10101
    var v = 0;
    for (var i = 2; i <= 4; i++) { v = (v << 1) | (m[8][i] ? 1 : 0); }
    return v ^ 0b101;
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
Console.WriteLine($"version: {(Modules(codes[0], Q).Length - 17) / 4}");

// 1. Is what we generate right? The exact modules, without looking for the code in a picture.
foreach (var level in new[] { QRCodeGenerator.ECCLevel.L, QRCodeGenerator.ECCLevel.M, Q, QRCodeGenerator.ECCLevel.H })
{
    Measure($"modules decoded directly, level {level}", code => new Decoder().decode(Modules(code, level), null)?.Text);
}

// 2. Found and read in a perfect picture
foreach (var harder in new[] { true, false })
{
    foreach (var scale in new[] { 2, 3, 4, 6, 7, 16 })
    {
        Measure($"perfect picture, {scale} px, quiet 4, TryHarder {harder}", code => { var (p, s) = Draw(Modules(code, Q), scale, 4); return Zx(p, s, s, harder); });
    }
}

foreach (var level in new[] { QRCodeGenerator.ECCLevel.L, QRCodeGenerator.ECCLevel.M, QRCodeGenerator.ECCLevel.H })
{
    Measure($"perfect picture, 6 px, level {level}, TryHarder False", code => { var (p, s) = Draw(Modules(code, level), 6, 4); return Zx(p, s, s, false); });
}

Measure("perfect picture, 6 px, quiet 8, TryHarder False", code => { var (p, s) = Draw(Modules(code, Q), 6, 8); return Zx(p, s, s, false); });
Measure("perfect picture, 6 px, PureBarcode", code => { var (p, s) = Draw(Modules(code, Q), 6, 4); return Zx(p, s, s, false, true); });
Measure("perfect picture, 6 px, QRCodeMultiReader", code => { var (p, s) = Draw(Modules(code, Q), 6, 4); return Multi(p, s, s, false); });
Measure("perfect picture, 6 px, QRCodeMultiReader harder", code => { var (p, s) = Draw(Modules(code, Q), 6, 4); return Multi(p, s, s, true); });
Measure("perfect picture, 6 px, OpenCV QRCodeDetector", code =>
{
    var (p, s) = Draw(Modules(code, Q), 6, 4);
    using var mat = new Mat(s, s, MatType.CV_8UC1);
    Marshal.Copy(p, 0, mat.Data, p.Length);
    using var detector = new QRCodeDetector();
    return detector.DetectAndDecode(mat, out _);
});

// 3. Why: where the reader thinks the three finder patterns are, by mask
var reasons = new ConcurrentDictionary<string, int>();
var masks = new ConcurrentDictionary<int, (int All, int Bad)>();
var samples = new ConcurrentBag<string>();
Parallel.ForEach(codes, code =>
{
    var m = Modules(code, Q);
    var (p, s) = Draw(m, 6, 4);
    var ok = Zx(p, s, s, false) == code;
    masks.AddOrUpdate(Mask(m), (1, ok ? 0 : 1), (_, v) => (v.All + 1, v.Bad + (ok ? 0 : 1)));
    if (ok) { return; }
    var found = new Detector(Bitmap(p, s, s).BlackMatrix).detect();
    string reason;
    if (found is null) { reason = "nothing detected"; }
    else
    {
        // in modules, true centres 3.5 / 21.5
        var pts = found.Points.Select(q => (X: q.X / 6 - 4, Y: q.Y / 6 - 4)).ToArray();
        bool Near((float X, float Y) q, double x, double y) => Math.Abs(q.X - x) < 1 && Math.Abs(q.Y - y) < 1;
        var three = pts.Take(3).ToArray();
        var right = new[] { (3.5, 21.5), (3.5, 3.5), (21.5, 3.5) }.Count(t => three.Any(q => Near(q, t.Item1, t.Item2)));
        var align = pts.Length > 3 ? (Near(pts[3], 18.5, 18.5) ? "alignment right" : "alignment WRONG") : "no alignment";
        reason = right == 3 ? $"3 finders right, {align}, bits {found.Bits.Width}" : $"only {right} finders right";
        if (samples.Count < 12) { samples.Add($"  {code}: {reason}; points {string.Join(' ', pts.Select(q => $"({q.X:0.0},{q.Y:0.0})"))}"); }
    }

    reasons.AddOrUpdate(reason, 1, (_, v) => v + 1);
});
foreach (var r in reasons.OrderByDescending(r => r.Value)) { Console.WriteLine($"reason: {r.Value,5}  {r.Key}"); }
foreach (var r in masks.OrderBy(r => r.Key)) { Console.WriteLine($"mask {r.Key}: {r.Value.Bad} of {r.Value.All}"); }
foreach (var line in samples) { Console.WriteLine(line); }

// 4. The camera: 1280x720 grey, the code turned, tilted, blurred, with noise; ten poses per code
(byte[] Pixels, int W, int H) Frame(string code, int pose)
{
    var random = new Random(HashCode2(code, pose));
    var (p, s) = Draw(Modules(code, Q), 8, 4);
    using var qr = new Mat(s, s, MatType.CV_8UC1);
    Marshal.Copy(p, 0, qr.Data, p.Length);
    using var frame = new Mat(720, 1280, MatType.CV_8UC1, new Scalar(90));
    var side = 33 * (5 + 5 * random.NextDouble());            // 5 to 10 px per module
    var angle = (random.NextDouble() - 0.5) * Math.PI / 4;     // up to 22 degrees
    double cx = 640 + random.Next(-200, 200), cy = 360 + random.Next(-100, 100);
    Point2f Corner(double x, double y)
    {
        var tilt = 1 + (random.NextDouble() - 0.5) * 0.12;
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

foreach (var (name, read) in new (string, Func<byte[], int, int, string?>)[]
{
    ("camera reader today", (p, w, h) => Zx(p, w, h, false)),
    ("camera, TryHarder", (p, w, h) => Zx(p, w, h, true)),
    ("camera, today then multi", (p, w, h) => Zx(p, w, h, false) ?? Multi(p, w, h, false)),
})
{
    var some = codes.Take(Math.Min(1500, n)).ToArray();
    var misses = new ConcurrentDictionary<string, int>();
    var clock = System.Diagnostics.Stopwatch.StartNew();
    Parallel.ForEach(some, code =>
    {
        misses[code] = Enumerable.Range(0, 10).Count(pose => { var (p, w, h) = Frame(code, pose); return read(p, w, h) != code; });
    });
    Console.WriteLine($"{name}: {misses.Values.Sum()} of {some.Length * 10} frames missed; codes by missed frames of 10: {string.Join(", ", misses.Values.GroupBy(v => v).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}"))}; {clock.Elapsed.TotalSeconds:0} s");
    Console.WriteLine("   never read: " + string.Join(' ', misses.Where(m => m.Value == 10).Select(m => m.Key).Take(5)));
}
