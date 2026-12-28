using ZXing;
using ZXing.Common;
using ZXing.Multi.QrCode;
using ZXing.QrCode.Internal;

namespace Gym.Camera;

/// <summary>Finds a QR code in a camera frame or an image (ZXing.Net). Not thread-safe: one per camera thread.</summary>
/// <remarks>
/// ZXing's normal reader looks for the three corner squares from the top down and stops at the first three that fit. In
/// about 6 of 1,000 of our codes a part of the data looks like such a square, so it stops before the bottom-left corner
/// and never reads the code while it is held straight, however sharp the picture is (docs/PLAN.md "Member QR"). The code itself
/// is right. When the normal reader finds nothing, the whole picture is searched and every set of three squares is tried.
/// </remarks>
public sealed class QrDecoder
{
    /// <summary>
    /// The complete search tries every three squares: with a few it takes no time, on a tiled wall it would hold the camera
    /// for most of a minute. A picture with more squares than this only gets the normal reader.
    /// </summary>
    private const int MostSquares = 40;

    private readonly BarcodeReaderGeneric reader;
    private readonly QRCodeMultiReader completeReader = new();

    /// <param name="tryHarder">Slower and more thorough; for still images. Camera frames come many per second, so off there.</param>
    public QrDecoder(bool tryHarder = false)
    {
        reader = new BarcodeReaderGeneric
        {
            AutoRotate = false,
            Options = new DecodingOptions
            {
                PossibleFormats = [BarcodeFormat.QR_CODE],
                TryHarder = tryHarder,
            },
        };
    }

    /// <summary>The text of the QR code in 8-bit grey pixels (one byte per pixel, rows without padding), or null.</summary>
    public string? DecodeGray(byte[] pixels, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        return reader.Decode(pixels, width, height, RGBLuminanceSource.BitmapFormat.Gray8)?.Text ?? SearchCompletely(pixels, width, height);
    }

    private string? SearchCompletely(byte[] pixels, int width, int height)
    {
        var squares = 0;
        var hints = new Dictionary<DecodeHintType, object>
        {
            // Called for every square as it is found, before the sets of three are tried.
            [DecodeHintType.NEED_RESULT_POINT_CALLBACK] = new ResultPointCallback(point =>
            {
                if (point is FinderPattern && ++squares > MostSquares)
                {
                    throw new OperationCanceledException();
                }
            }),
        };
        var picture = new BinaryBitmap(new HybridBinarizer(new RGBLuminanceSource(pixels, width, height, RGBLuminanceSource.BitmapFormat.Gray8)));
        try
        {
            return completeReader.decodeMultiple(picture, hints)?.FirstOrDefault()?.Text;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }
}
