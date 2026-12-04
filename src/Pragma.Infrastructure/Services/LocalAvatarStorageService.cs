using Microsoft.Extensions.Configuration;
using Pragma.Application.Common;
using Pragma.Application.Contracts;

namespace Pragma.Infrastructure.Services;

public sealed class LocalAvatarStorageService : IAvatarStorageService
{
    public const int MaxAvatarBytes = 2 * 1024 * 1024;
    private const int CopyBufferSize = 81920;

    private readonly string _rootPath;
    private readonly string _normalizedRootWithSep;

    public LocalAvatarStorageService(IConfiguration configuration)
    {
        var configured = configuration["Storage:AvatarsPath"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            _rootPath = Path.GetFullPath(configured.Trim());
        }
        else
        {
            var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(baseDir))
            {
                baseDir = Path.GetTempPath();
            }

            _rootPath = Path.GetFullPath(Path.Combine(baseDir, "PragmaLMS", "avatars"));
        }

        Directory.CreateDirectory(_rootPath);
        _normalizedRootWithSep = _rootPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                                 + Path.DirectorySeparatorChar;
    }

    public string RootPath => _rootPath;

    public async Task<Result<string>> SaveAvatarAsync(Stream content, CancellationToken ct = default)
    {
        if (content == null || !content.CanRead)
            return Result<string>.Failure(Error.Validation("Avatar.Empty", "Şəkil faylı boş ola bilməz."));

        using var buffer = new MemoryStream();
        var chunk = new byte[CopyBufferSize];
        long totalRead = 0;

        while (true)
        {
            var read = await content.ReadAsync(chunk.AsMemory(0, chunk.Length), ct);
            if (read == 0)
                break;

            totalRead += read;
            if (totalRead > MaxAvatarBytes)
            {
                return Result<string>.Failure(
                    Error.Validation("Avatar.TooLarge", "Şəkil ölçüsü maksimum 2 MB ola bilər."));
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), ct);
        }

        if (totalRead == 0)
            return Result<string>.Failure(Error.Validation("Avatar.Empty", "Şəkil faylı boş ola bilməz."));

        var bytes = buffer.ToArray();
        var extension = DetectImageExtension(bytes);
        if (extension == null)
        {
            return Result<string>.Failure(
                Error.Validation("Avatar.InvalidFormat", "Yalnız JPG, PNG və ya WebP formatında etibarlı şəkil faylları qəbul olunur."));
        }

        Directory.CreateDirectory(_rootPath);
        var fileName = $"{Guid.NewGuid():N}{extension}";
        var fullPath = Path.GetFullPath(Path.Combine(_rootPath, fileName));
        if (!fullPath.StartsWith(_normalizedRootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            return Result<string>.Failure(Error.Validation("Avatar.InvalidPath", "Etibarsız fayl yolu."));
        }

        await using (var fs = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, CopyBufferSize, useAsync: true))
        {
            await fs.WriteAsync(bytes, ct);
        }

        return Result<string>.Success(fileName);
    }

    public Task DeleteAvatarAsync(string? storedFileName, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(storedFileName))
            return Task.CompletedTask;

        var safeFileName = Path.GetFileName(storedFileName.Trim());
        if (!string.Equals(safeFileName, storedFileName.Trim(), StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(safeFileName) ||
            safeFileName.Contains("..", StringComparison.Ordinal))
        {
            return Task.CompletedTask;
        }

        var fullPath = Path.GetFullPath(Path.Combine(_rootPath, safeFileName));
        if (!fullPath.StartsWith(_normalizedRootWithSep, StringComparison.OrdinalIgnoreCase))
            return Task.CompletedTask;

        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    public static string? DetectImageExtension(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 8 &&
            bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47 &&
            bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
        {
            return ".png";
        }

        if (bytes.Length >= 3 &&
            bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            return ".jpg";
        }

        if (bytes.Length >= 12 &&
            bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F' &&
            bytes[8] == (byte)'W' && bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P')
        {
            return ".webp";
        }

        return null;
    }
}
