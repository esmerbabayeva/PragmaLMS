using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Pragma.Application.Contracts;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Services;
using Xunit;

namespace Pragma.UnitTests;

public sealed class AvatarUploadTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly LocalAvatarStorageService _storage;

    private static readonly byte[] MinimalPng =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
        0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4, 0x89
    ];

    private static readonly byte[] MinimalJpeg =
    [
        0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01,
        0xFF, 0xD9
    ];

    private static readonly byte[] MinimalWebp =
    [
        (byte)'R', (byte)'I', (byte)'F', (byte)'F',
        0x14, 0x00, 0x00, 0x00,
        (byte)'W', (byte)'E', (byte)'B', (byte)'P',
        (byte)'V', (byte)'P', (byte)'8', (byte)' ',
        0x00, 0x00, 0x00, 0x00
    ];

    private static readonly byte[] ExeHeaderBytes =
    [
        0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00
    ];

    public AvatarUploadTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"pragma-avatar-unit-{Guid.NewGuid():N}");
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Storage:AvatarsPath"] = _tempRoot
            })
            .Build();
        _storage = new LocalAvatarStorageService(config);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task SaveAvatarAsync_ValidPngJpgWebp_SavesGuidFilenameAndBytes()
    {
        foreach (var (payload, expectedExt) in new[]
        {
            (MinimalPng, ".png"),
            (MinimalJpeg, ".jpg"),
            (MinimalWebp, ".webp")
        })
        {
            await using var ms = new MemoryStream(payload);
            var res = await _storage.SaveAvatarAsync(ms);
            Assert.True(res.IsSuccess);
            Assert.EndsWith(expectedExt, res.Value!, StringComparison.Ordinal);

            var nameWithoutExt = Path.GetFileNameWithoutExtension(res.Value!);
            Assert.True(Guid.TryParseExact(nameWithoutExt, "N", out _));
            Assert.True(File.Exists(Path.Combine(_tempRoot, res.Value!)));
        }
    }

    [Fact]
    public async Task SaveAvatarAsync_ExeSvgGifEmptyTooLarge_ReturnsValidationFailure()
    {
        // .exe (MZ)
        await using (var exe = new MemoryStream(ExeHeaderBytes))
        {
            var r = await _storage.SaveAvatarAsync(exe);
            Assert.False(r.IsSuccess);
            Assert.Equal("Avatar.InvalidFormat", r.Error!.Code);
        }

        // SVG
        await using (var svg = new MemoryStream(Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'><script>1</script></svg>")))
        {
            var r = await _storage.SaveAvatarAsync(svg);
            Assert.False(r.IsSuccess);
            Assert.Equal("Avatar.InvalidFormat", r.Error!.Code);
        }

        // GIF89a
        await using (var gif = new MemoryStream("GIF89a\x01\x00\x01\x00\x00\x00\x00;"u8.ToArray()))
        {
            var r = await _storage.SaveAvatarAsync(gif);
            Assert.False(r.IsSuccess);
            Assert.Equal("Avatar.InvalidFormat", r.Error!.Code);
        }

        // Empty
        await using (var empty = new MemoryStream([]))
        {
            var r = await _storage.SaveAvatarAsync(empty);
            Assert.False(r.IsSuccess);
            Assert.Equal("Avatar.Empty", r.Error!.Code);
        }

        // > 2 MB
        var over2Mb = new byte[LocalAvatarStorageService.MaxAvatarBytes + 1];
        MinimalPng.CopyTo(over2Mb, 0);
        await using (var large = new MemoryStream(over2Mb))
        {
            var r = await _storage.SaveAvatarAsync(large);
            Assert.False(r.IsSuccess);
            Assert.Equal("Avatar.TooLarge", r.Error!.Code);
        }

        Assert.Empty(Directory.GetFiles(_tempRoot));
    }

    [Fact]
    public async Task DeleteAvatarAsync_IgnoresPathTraversal()
    {
        var outsideFile = Path.Combine(Path.GetTempPath(), $"pragma-outside-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(outsideFile, "keep");
        try
        {
            var rel = Path.GetRelativePath(_tempRoot, outsideFile);
            await _storage.DeleteAvatarAsync(rel);
            Assert.True(File.Exists(outsideFile));
        }
        finally
        {
            if (File.Exists(outsideFile))
                File.Delete(outsideFile);
        }
    }

    [Fact]
    public async Task AccountService_UploadReplaceAndDeleteAvatar_RemovesOldFilesAndUpdatesDto()
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "avatar@pragma.az",
            UserName = "avatar@pragma.az",
            FirstName = "Nigar",
            LastName = "Əliyeva",
            IsActive = true
        };

        var store = new Mock<IUserStore<ApplicationUser>>();
        var um = new Mock<UserManager<ApplicationUser>>(
            store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
        um.Setup(x => x.FindByIdAsync(user.Id.ToString())).ReturnsAsync(user);
        um.Setup(x => x.UpdateAsync(user)).ReturnsAsync(IdentityResult.Success);
        um.Setup(x => x.GetRolesAsync(user)).ReturnsAsync(["Student"]);

        var tokenService = new Mock<ITokenService>();
        var audit = new Mock<IAuditLogService>();
        var emailSender = new Mock<IEmailSender>();
        var publicSettings = new Mock<ICertificatePublicSettings>();
        var config = new ConfigurationBuilder().Build();
        var logger = new Mock<ILogger<AccountService>>();

        var svc = new AccountService(
            um.Object, tokenService.Object, audit.Object, emailSender.Object,
            publicSettings.Object, config, logger.Object, null, _storage);

        // 1. Upload PNG
        await using var pngStream = new MemoryStream(MinimalPng);
        var upload1 = await svc.UploadAvatarAsync(user.Id, pngStream);
        Assert.True(upload1.IsSuccess);
        var firstFile = user.AvatarPath!;
        Assert.StartsWith("/media/avatars/", upload1.Value!.AvatarUrl);
        Assert.True(File.Exists(Path.Combine(_tempRoot, firstFile)));

        // 2. Replace with JPEG -> old PNG must be deleted
        await using var jpgStream = new MemoryStream(MinimalJpeg);
        var upload2 = await svc.UploadAvatarAsync(user.Id, jpgStream);
        Assert.True(upload2.IsSuccess);
        var secondFile = user.AvatarPath!;
        Assert.NotEqual(firstFile, secondFile);
        Assert.False(File.Exists(Path.Combine(_tempRoot, firstFile)));
        Assert.True(File.Exists(Path.Combine(_tempRoot, secondFile)));

        // 3. GetProfile exposes AvatarUrl
        var me = await svc.GetProfileAsync(user.Id);
        Assert.True(me.IsSuccess);
        Assert.Equal($"/media/avatars/{secondFile}", me.Value!.AvatarUrl);

        // 4. Delete avatar -> clears properties and deletes file
        var del = await svc.DeleteAvatarAsync(user.Id);
        Assert.True(del.IsSuccess);
        Assert.Null(user.AvatarPath);
        Assert.Null(user.ProfilePictureUrl);
        Assert.False(File.Exists(Path.Combine(_tempRoot, secondFile)));
    }
}
