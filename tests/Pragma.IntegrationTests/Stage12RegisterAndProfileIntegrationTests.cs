using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Pragma.Application.Common;
using Pragma.Application.DTOs.Account;
using Pragma.Application.DTOs.Auth;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.IntegrationTests;

public class Stage12RegisterAndProfileIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly HttpClient _noRedirectClient;

    public Stage12RegisterAndProfileIntegrationTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient(new() { HandleCookies = false });
        _noRedirectClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
    }

    private static string RuntimePassword() => $"RegStg12!{Guid.NewGuid():N}1a";

    [Fact]
    public async Task RegisterRoute_RedirectsToRegisterHtml_AndServesPage()
    {
        var redirectRes = await _noRedirectClient.GetAsync("/register");
        redirectRes.StatusCode.Should().Be(HttpStatusCode.Redirect);
        redirectRes.Headers.Location?.ToString().Should().Be("/portal/register.html");

        var pageRes = await _client.GetAsync("/portal/register.html");
        pageRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await pageRes.Content.ReadAsStringAsync();
        html.Should().Contain("/api/v1/auth/register");
        html.Should().Contain("/portal/login.html");
    }

    [Fact]
    public async Task Register_ValidStudent_ReturnsTokens_AndAccountMeReturnsCreatedDateAndOwnerContact()
    {
        var password = RuntimePassword();
        var email = $"stg12_{Guid.NewGuid():N}@pragma.edu.az";

        var regRes = await _client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto(
            FirstName: "Nigar",
            LastName: "Aliyeva",
            Email: email,
            Password: password,
            ConfirmPassword: password));

        regRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = await regRes.Content.ReadFromJsonAsync<AuthResponseDto>();
        auth.Should().NotBeNull();
        auth!.AccessToken.Should().NotBeNullOrWhiteSpace();
        RefreshCookie.TryRead(regRes).Should().NotBeNullOrWhiteSpace();
        auth.User.Roles.Should().Contain(UserRoles.Student);

        using var req = new HttpRequestMessage(HttpMethod.Get, "/api/v1/account/me");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var meRes = await _client.SendAsync(req);

        meRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var profile = await meRes.Content.ReadFromJsonAsync<AccountProfileDto>();
        profile.Should().NotBeNull();
        profile!.Email.Should().Be(email);
        profile.FullName.Should().Be("Nigar Aliyeva");
        profile.CreatedAtUtc.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task Register_DuplicateEmail_WeakPassword_AndMismatch_ReturnProblemDetails()
    {
        var password = RuntimePassword();
        var email = $"dup12_{Guid.NewGuid():N}@pragma.edu.az";

        var firstRes = await _client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto(
            FirstName: "Elvin",
            LastName: "Mammadov",
            Email: email,
            Password: password,
            ConfirmPassword: password));
        firstRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var dupRes = await _client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto(
            FirstName: "Elvin",
            LastName: "Mammadov",
            Email: email,
            Password: password,
            ConfirmPassword: password));
        dupRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var dupJson = JsonDocument.Parse(await dupRes.Content.ReadAsStringAsync());
        dupJson.RootElement.GetProperty("title").GetString().Should().Be("Auth.EmailExists");
        dupJson.RootElement.TryGetProperty("traceId", out _).Should().BeTrue();

        var weakRes = await _client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto(
            FirstName: "Elvin",
            LastName: "Mammadov",
            Email: $"weak_{Guid.NewGuid():N}@pragma.edu.az",
            Password: "123",
            ConfirmPassword: "123"));
        weakRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var weakJson = JsonDocument.Parse(await weakRes.Content.ReadAsStringAsync());
        weakJson.RootElement.GetProperty("errors").TryGetProperty("Password", out _).Should().BeTrue();

        var mismatchRes = await _client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto(
            FirstName: "Elvin",
            LastName: "Mammadov",
            Email: $"mm_{Guid.NewGuid():N}@pragma.edu.az",
            Password: password,
            ConfirmPassword: RuntimePassword()));
        mismatchRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var mmJson = JsonDocument.Parse(await mismatchRes.Content.ReadAsStringAsync());
        mmJson.RootElement.GetProperty("errors").TryGetProperty("ConfirmPassword", out _).Should().BeTrue();
    }

    [Fact]
    public async Task AccountMe_RequiresAuthentication_AndReflectsProfileBioAndPhoneUpdates()
    {
        var unauthRes = await _client.GetAsync("/api/v1/account/me");
        unauthRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var password = RuntimePassword();
        var email = $"prof12_{Guid.NewGuid():N}@pragma.edu.az";
        var regRes = await _client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto(
            FirstName: "Aysel",
            LastName: "Huseynova",
            Email: email,
            Password: password,
            ConfirmPassword: password));
        var auth = (await regRes.Content.ReadFromJsonAsync<AuthResponseDto>())!;

        using var updateReq = new HttpRequestMessage(HttpMethod.Put, "/api/v1/account/profile");
        updateReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        updateReq.Content = JsonContent.Create(new UpdateProfileRequest(
            FirstName: "Aysel",
            LastName: "Huseynova",
            PhoneNumber: "+994501112233",
            Bio: "Backend .NET Developer"));
        var updateRes = await _client.SendAsync(updateReq);
        updateRes.StatusCode.Should().Be(HttpStatusCode.OK);

        using var meReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/account/me");
        meReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var meRes = await _client.SendAsync(meReq);
        meRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var profile = await meRes.Content.ReadFromJsonAsync<AccountProfileDto>();
        profile.Should().NotBeNull();
        profile!.Bio.Should().Be("Backend .NET Developer");
        profile.PhoneNumber.Should().Be("+994501112233");
        profile.Email.Should().Be(email);
    }
}
