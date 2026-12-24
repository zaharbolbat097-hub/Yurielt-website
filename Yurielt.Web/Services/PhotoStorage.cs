namespace Yurielt.Web.Services;

public sealed class PhotoStorage(string directory)
{
    private const long MaximumBytes = 8 * 1024 * 1024;
    private static readonly byte[] PngHeader = [137, 80, 78, 71, 13, 10, 26, 10];
    private static readonly byte[] JpegHeader = [255, 216, 255];

    public async Task<string> SaveAsync(IFormFile file, CancellationToken ct)
    {
        if (file.Length is < 12 or > MaximumBytes)
            throw new InvalidDataException("Каждое фото должно весить до 8 МБ.");
        await using var source = file.OpenReadStream();
        var signature = new byte[12];
        await source.ReadExactlyAsync(signature, ct);
        var extension = signature.AsSpan().StartsWith(PngHeader) ? ".png"
            : signature.AsSpan().StartsWith(JpegHeader) ? ".jpg"
            : signature.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
              signature.AsSpan(8, 4).SequenceEqual("WEBP"u8) ? ".webp"
            : throw new InvalidDataException("Поддерживаются только фотографии JPEG, PNG и WebP.");

        Directory.CreateDirectory(directory);
        var key = Guid.NewGuid().ToString("N") + extension;
        var path = Path.Combine(directory, key);
        try
        {
            await using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await target.WriteAsync(signature, ct);
            await source.CopyToAsync(target, ct);
            return key;
        }
        catch
        {
            File.Delete(path);
            throw;
        }
    }

    public bool TryGetPath(string key, out string path, out string mime)
    {
        path = "";
        mime = "";
        if (key.Length is < 36 or > 37 || !Guid.TryParseExact(key[..32], "N", out _)) return false;
        mime = key[32..] switch
        {
            ".jpg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => ""
        };
        if (mime.Length == 0) return false;
        path = Path.Combine(directory, key);
        return true;
    }

    public void Delete(string key)
    {
        if (TryGetPath(key, out var path, out _)) File.Delete(path);
    }
}
