using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using Noru.Core.Abstractions;
using Noru.Core.Domain;
using Noru.Metadata.Sources;

namespace Noru.Metadata.Cache;

public sealed record CachedImage(string LocalPath, string Sha256, int Width, int Height);

/// <summary>
/// Image files in NORU's cache: cache\images\{gameId}\{kind}_{sha-curto}.{ext}. Content is validated as a real image
/// (JPEG/PNG/WebP signature, size limit) before being kept; identical content is stored once per game.
/// </summary>
public sealed class ImageCache(IAppPaths paths, HttpClient http)
{
    public const long MaxBytes = 15 * 1024 * 1024;

    /// <summary>Downloads an image. Returns null on 404 (not every candidate URL exists).</summary>
    public async Task<CachedImage?> DownloadAsync(Guid gameId, ImageKind kind, string url, CancellationToken ct)
    {
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        NoruHttp.ThrowIfRateLimited(response);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.Gone) return null;
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > MaxBytes) throw new InvalidDataException("Imagem maior que o limite de 15 MB.");

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > MaxBytes) throw new InvalidDataException("Imagem maior que o limite de 15 MB.");
        }
        return await StoreAsync(gameId, kind, buffer.ToArray(), ct);
    }

    /// <summary>Copies a local file (Steam library cache or a file chosen by the user). The original is only read.</summary>
    public async Task<CachedImage> ImportFileAsync(Guid gameId, ImageKind kind, string filePath, CancellationToken ct)
    {
        var info = new FileInfo(filePath);
        if (!info.Exists) throw new FileNotFoundException("Arquivo não encontrado.", filePath);
        if (info.Length > MaxBytes) throw new InvalidDataException("Imagem maior que o limite de 15 MB.");
        var bytes = await File.ReadAllBytesAsync(filePath, ct);
        return await StoreAsync(gameId, kind, bytes, ct);
    }

    private async Task<CachedImage> StoreAsync(Guid gameId, ImageKind kind, byte[] bytes, CancellationToken ct)
    {
        var format = DetectFormat(bytes) ?? throw new InvalidDataException("O arquivo não é uma imagem JPEG, PNG ou WebP válida.");
        var sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var dir = Path.Combine(paths.ImageCacheDirectory, gameId.ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"{kind.ToString().ToLowerInvariant()}_{sha[..16]}.{format}");
        if (!File.Exists(path))
        {
            var temp = path + ".tmp";
            await File.WriteAllBytesAsync(temp, bytes, ct);
            File.Move(temp, path, overwrite: true); // atomic: no half-written images
        }
        var (w, h) = ReadDimensions(bytes, format);
        return new CachedImage(path, sha, w, h);
    }

    /// <summary>Deletes the cache folder of a game (NORU's own copies only).</summary>
    public void DeleteGameFolder(Guid gameId)
    {
        var dir = Path.Combine(paths.ImageCacheDirectory, gameId.ToString("N"));
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
    }

    public static string? DetectFormat(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "jpg";
        if (b.Length >= 8 && b[..8].SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return "png";
        if (b.Length >= 12 && b[..4].SequenceEqual("RIFF"u8) && b.Slice(8, 4).SequenceEqual("WEBP"u8)) return "webp";
        return null;
    }

    /// <summary>Reads pixel size from the header (PNG IHDR, JPEG SOFn). 0×0 when unknown.</summary>
    public static (int Width, int Height) ReadDimensions(ReadOnlySpan<byte> b, string format)
    {
        if (format == "png" && b.Length >= 24)
            return (BinaryPrimitives.ReadInt32BigEndian(b.Slice(16, 4)), BinaryPrimitives.ReadInt32BigEndian(b.Slice(20, 4)));
        if (format != "jpg") return (0, 0);
        var i = 2;
        while (i + 9 < b.Length)
        {
            if (b[i] != 0xFF) { i++; continue; }
            var marker = b[i + 1];
            if (marker is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7)) { i += 2; continue; }
            var length = BinaryPrimitives.ReadUInt16BigEndian(b.Slice(i + 2, 2));
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                return (BinaryPrimitives.ReadUInt16BigEndian(b.Slice(i + 7, 2)), BinaryPrimitives.ReadUInt16BigEndian(b.Slice(i + 5, 2)));
            i += 2 + length;
        }
        return (0, 0);
    }
}
