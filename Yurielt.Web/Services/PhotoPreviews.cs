using Microsoft.Extensions.Caching.Memory;
using SkiaSharp;

namespace Yurielt.Web.Services;

public sealed class PhotoPreviews : IDisposable
{
    private const long MaximumDecodedPixels = 32_000_000;
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 48 * 1024 * 1024 });
    private readonly SemaphoreSlim encoder = new(1, 1);

    public static string CardSources(string key, int baseDensity = 1) =>
        $"/photos/{key}?size=card {baseDensity}x, /photos/{key}?size=large {baseDensity + 1}x";

    public async Task<byte[]?> GetAsync(string path, string? size, CancellationToken ct)
    {
        var maximumEdge = size switch { "thumb" => 240, "card" => 720, "large" => 1440, _ => 0 };
        if (maximumEdge == 0) return null;

        var file = new FileInfo(path);
        if (!file.Exists) return null;
        var key = (path, file.LastWriteTimeUtc.Ticks, file.Length, maximumEdge);
        if (cache.TryGetValue(key, out byte[]? preview)) return preview;

        await encoder.WaitAsync(ct);
        try
        {
            if (cache.TryGetValue(key, out preview)) return preview;
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            preview = Encode(input, maximumEdge);
            cache.Set(key, preview, new MemoryCacheEntryOptions()
                .SetSize(256L + (preview?.Length ?? 0))
                .SetSlidingExpiration(TimeSpan.FromMinutes(30)));
            return preview;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        finally
        {
            encoder.Release();
        }
    }

    private static byte[]? Encode(Stream stream, int maximumEdge)
    {
        long originalBytes = stream.Length;
        using var codec = SKCodec.Create(stream);
        if (codec == null || codec.FrameCount > 1) return null;
        var width = codec.Info.Width;
        var height = codec.Info.Height;
        var largest = Math.Max(width, height);
        if (width <= 0 || height <= 0) return null;
        if (largest <= maximumEdge && (originalBytes <= 64 * 1024 || codec.EncodedFormat == SKEncodedImageFormat.Webp))
            return null;

        var scale = Math.Min(1d, (double)maximumEdge / largest);
        var sample = codec.GetScaledDimensions((float)scale);
        if (sample.Width <= 0 || sample.Height <= 0 || (long)sample.Width * sample.Height > MaximumDecodedPixels)
            return null;

        using var colorSpace = SKColorSpace.CreateSrgb();
        var decodedInfo = new SKImageInfo(sample.Width, sample.Height, SKColorType.Rgba8888, SKAlphaType.Premul, colorSpace);
        using var bitmap = new SKBitmap(decodedInfo);
        if (bitmap.GetPixels() == IntPtr.Zero || codec.GetPixels(decodedInfo, bitmap.GetPixels()) != SKCodecResult.Success)
            return null;

        var origin = codec.EncodedOrigin;
        var rotation = origin switch
        {
            SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom => 90,
            SKEncodedOrigin.BottomRight or SKEncodedOrigin.BottomLeft => 180,
            SKEncodedOrigin.LeftTop or SKEncodedOrigin.LeftBottom => 270,
            _ => 0
        };
        var mirror = origin is SKEncodedOrigin.TopRight or SKEncodedOrigin.BottomLeft
            or SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightBottom;
        var scaledWidth = Math.Max(1, (int)Math.Round(width * scale));
        var scaledHeight = Math.Max(1, (int)Math.Round(height * scale));
        var sideways = rotation is 90 or 270;
        var outputInfo = new SKImageInfo(sideways ? scaledHeight : scaledWidth, sideways ? scaledWidth : scaledHeight,
            SKColorType.Rgba8888, SKAlphaType.Premul, colorSpace);
        using var surface = SKSurface.Create(outputInfo);
        if (surface == null) return null;
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.Translate(outputInfo.Width / 2f, outputInfo.Height / 2f);
        canvas.RotateDegrees(rotation);
        if (mirror) canvas.Scale(-1, 1);
        var frame = SKRect.Create(-scaledWidth / 2f, -scaledHeight / 2f, scaledWidth, scaledHeight);
        using var photo = SKImage.FromBitmap(bitmap);
        canvas.DrawImage(photo, frame, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None));
        using var resized = surface.Snapshot();
        using var encoded = resized.Encode(SKEncodedImageFormat.Webp, 84);
        return encoded != null && encoded.Size < originalBytes ? encoded.ToArray() : null;
    }

    public void Dispose()
    {
        encoder.Dispose();
        cache.Dispose();
    }
}
