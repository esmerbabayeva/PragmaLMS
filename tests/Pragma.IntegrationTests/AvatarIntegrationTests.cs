using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Pragma.Application.DTOs.Account;
using Pragma.Application.DTOs.Auth;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.IntegrationTests;

public sealed class AvatarIntegrationFactory : CustomWebApplicationFactory
{
    public string TempAvatarsDir { get; } = Path.Combine(
        Path.GetTempPath(),
        $"pragma-avatar-int-{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Storage:AvatarsPath"] = TempAvatarsDir
            });
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(TempAvatarsDir))
        {
            try
            {
                Directory.Delete(TempAvatarsDir, recursive: true);
            }
            catch
            {
                // best-effort cleanup
            }
        }
    }
}

public class AvatarIntegrationTests : IClassFixture<AvatarIntegrationFactory>
{
    private readonly AvatarIntegrationFactory _factory;
    private readonly HttpClient _anonClient;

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

    public AvatarIntegrationTests(AvatarIntegrationFactory factory)
    {
        _factory = factory;
        _anonClient = factory.CreateClient();
    }

    private static string NewRuntimePassword() => $"TestAv!{Guid.NewGuid():N}1a";

    private async Task<HttpClient> RegisterAuthedClientAsync()
    {
        var pw = NewRuntimePassword();
        var reg = await _anonClient.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto(
            FirstName: "Avatar",
            LastName: "Student",
            Email: $"avatar_{Guid.NewGuid():N}@pragma.az",
            Password: pw,
            ConfirmPassword: pw,
            Role: UserRoles.Student));

        reg.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = await reg.Content.ReadFromJsonAsync<AuthResponseDto>();
        auth.Should().NotBeNull();

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return client;
    }

    private static MultipartFormDataContent BuildFileContent(byte[] bytes, string fileName, string contentType)
    {
        var form = new MultipartFormDataContent();
        var payload = new ByteArrayContent(bytes);
        payload.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        form.Add(payload, "file", fileName);
        return form;
    }

    [Fact]
    public async Task AnonymousRequests_ToAvatarEndpoints_Return401()
    {
        using var form = BuildFileContent(MinimalPng, "avatar.png", "image/png");
        var postRes = await _anonClient.PostAsync("/api/v1/account/avatar", form);
        postRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var delRes = await _anonClient.DeleteAsync("/api/v1/account/avatar");
        delRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task UploadValidPng_ReplaceWithJpg_AndDeleteAvatar_WorksEndToEnd()
    {
        using var client = await RegisterAuthedClientAsync();

        // 1. Valid PNG upload -> 200 + AvatarUrl + GET /media/avatars/... with nosniff
        using var pngForm = BuildFileContent(MinimalPng, "../../evil-name.png", "image/png");
        var upload1 = await client.PostAsync("/api/v1/account/avatar", pngForm);
        upload1.StatusCode.Should().Be(HttpStatusCode.OK);
        var body1 = await upload1.Content.ReadFromJsonAsync<AvatarUpdatedDto>();
        body1.Should().NotBeNull();
        body1!.AvatarUrl.Should().StartWith("/media/avatars/").And.EndWith(".png");
        body1.AvatarUrl.Should().NotContain("evil-name");

        var me1 = await client.GetFromJsonAsync<AccountProfileDto>("/api/v1/account/me");
        me1!.AvatarUrl.Should().Be(body1.AvatarUrl);

        var mediaRes = await _anonClient.GetAsync(body1.AvatarUrl);
        mediaRes.StatusCode.Should().Be(HttpStatusCode.OK);
        mediaRes.Headers.TryGetValues("X-Content-Type-Options", out var nosniffVals).Should().BeTrue();
        nosniffVals!.Should().Contain("nosniff");
        var firstFileName = Path.GetFileName(body1.AvatarUrl);
        var firstDiskPath = Path.Combine(_factory.TempAvatarsDir, firstFileName);
        File.Exists(firstDiskPath).Should().BeTrue();

        // 2. Uploading a new JPG deletes the old PNG file from disk
        using var jpgForm = BuildFileContent(MinimalJpeg, "photo.jpg", "image/jpeg");
        var upload2 = await client.PostAsync("/api/v1/account/avatar", jpgForm);
        upload2.StatusCode.Should().Be(HttpStatusCode.OK);
        var body2 = await upload2.Content.ReadFromJsonAsync<AvatarUpdatedDto>();
        body2!.AvatarUrl.Should().EndWith(".jpg");
        body2.AvatarUrl.Should().NotBe(body1.AvatarUrl);

        File.Exists(firstDiskPath).Should().BeFalse();
        var secondDiskPath = Path.Combine(_factory.TempAvatarsDir, Path.GetFileName(body2.AvatarUrl));
        File.Exists(secondDiskPath).Should().BeTrue();

        // 3. Delete avatar -> clears AvatarUrl and removes file from disk
        var delRes = await client.DeleteAsync("/api/v1/account/avatar");
        delRes.StatusCode.Should().Be(HttpStatusCode.OK);
        File.Exists(secondDiskPath).Should().BeFalse();

        var me2 = await client.GetFromJsonAsync<AccountProfileDto>("/api/v1/account/me");
        me2!.AvatarUrl.Should().BeNull();

        var oldMediaAfterDelete = await _anonClient.GetAsync(body2.AvatarUrl);
        oldMediaAfterDelete.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UploadDisguisedExe_Svg_Gif_AndOver2Mb_AreRejected()
    {
        using var client = await RegisterAuthedClientAsync();

        // .exe renamed as .png with image/png Content-Type
        var exeBytes = new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00 };
        using var exeForm = BuildFileContent(exeBytes, "fake.png", "image/png");
        var exeRes = await client.PostAsync("/api/v1/account/avatar", exeForm);
        exeRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // SVG
        var svgBytes = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>1</script></svg>");
        using var svgForm = BuildFileContent(svgBytes, "avatar.svg", "image/svg+xml");
        var svgRes = await client.PostAsync("/api/v1/account/avatar", svgForm);
        svgRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // GIF
        var gifBytes = Encoding.ASCII.GetBytes("GIF89a\x01\x00\x01\x00\x00\x00\x00;");
        using var gifForm = BuildFileContent(gifBytes, "anim.gif", "image/gif");
        var gifRes = await client.PostAsync("/api/v1/account/avatar", gifForm);
        gifRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // > 2 MB (e.g. 2 MB + 100 KB -> 400 or 413)
        var huge = new byte[(2 * 1024 * 1024) + (100 * 1024)];
        MinimalPng.CopyTo(huge, 0);
        using var hugeForm = BuildFileContent(huge, "huge.png", "image/png");
        var hugeRes = await client.PostAsync("/api/v1/account/avatar", hugeForm);
        ((int)hugeRes.StatusCode).Should().BeOneOf(StatusCodes.Status400BadRequest, StatusCodes.Status413PayloadTooLarge);
    }

    [Fact]
    public async Task AnotherUser_CannotModifyOrDelete_FirstUsersAvatar()
    {
        using var userA = await RegisterAuthedClientAsync();
        using var userB = await RegisterAuthedClientAsync();

        using var formA = BuildFileContent(MinimalPng, "a.png", "image/png");
        var resA = await userA.PostAsync("/api/v1/account/avatar", formA);
        resA.StatusCode.Should().Be(HttpStatusCode.OK);
        var dtoA = await resA.Content.ReadFromJsonAsync<AvatarUpdatedDto>();

        using var formB = BuildFileContent(MinimalJpeg, "b.jpg", "image/jpeg");
        var resB = await userB.PostAsync("/api/v1/account/avatar", formB);
        resB.StatusCode.Should().Be(HttpStatusCode.OK);
        await userB.DeleteAsync("/api/v1/account/avatar");

        var meA = await userA.GetFromJsonAsync<AccountProfileDto>("/api/v1/account/me");
        meA!.AvatarUrl.Should().Be(dtoA!.AvatarUrl);

        var diskA = Path.Combine(_factory.TempAvatarsDir, Path.GetFileName(dtoA.AvatarUrl));
        File.Exists(diskA).Should().BeTrue();
    }
}
