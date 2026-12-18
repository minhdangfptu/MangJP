using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MangJP.App.Services;

/// <summary>
/// Downscales and compresses oversized images before sending to Gemini AI to reduce bandwidth and token usage.
/// </summary>
public static class ImageOptimizer
{
    private const int MaxDimensionPx = 1400;
    private const int CompressByteThreshold = 350 * 1024;

    public static (byte[] Bytes, string MimeType) OptimizeForAi(byte[] rawBytes, string mimeType)
    {
        if (rawBytes is not { Length: > 0 })
            return (rawBytes, mimeType);

        try
        {
            using var input = new MemoryStream(rawBytes);
            var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0)
                return (rawBytes, mimeType);

            BitmapSource frame = decoder.Frames[0];
            int width = frame.PixelWidth;
            int height = frame.PixelHeight;
            bool needsResize = Math.Max(width, height) > MaxDimensionPx;
            bool needsSizeCompress = rawBytes.Length > CompressByteThreshold;

            if (!needsResize && !needsSizeCompress)
                return (rawBytes, mimeType);

            BitmapSource processed = frame;
            if (needsResize)
            {
                double scale = (double)MaxDimensionPx / Math.Max(width, height);
                processed = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
            }

            using var output = new MemoryStream();
            var encoder = new JpegBitmapEncoder { QualityLevel = 84 };
            encoder.Frames.Add(BitmapFrame.Create(processed));
            encoder.Save(output);

            byte[] optimized = output.ToArray();
            if (optimized.Length > 0 && (needsResize || optimized.Length < rawBytes.Length))
                return (optimized, "image/jpeg");
        }
        catch
        {
            // Fall back cleanly to original bytes if image decoding/encoding fails
        }

        return (rawBytes, mimeType);
    }
}
