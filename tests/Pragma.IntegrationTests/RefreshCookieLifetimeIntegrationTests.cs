using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Net.Http.Headers;
using Pragma.Application.DTOs.Auth;
using Xunit;

namespace Pragma.IntegrationTests;

public class RefreshCookieLifetimeIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public RefreshCookieLifetimeIntegrationTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient(new() { HandleCookies = false });
    }

    [Fact]
    public async Task Login_RefreshCookie_LivesAsLongAsRefreshToken()
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequestDto("admin@pragma.edu.az", CustomWebApplicationFactory.TestAdminPassword));
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var cookie = SetCookieHeaderValue.ParseList(response.Headers.GetValues(HeaderNames.SetCookie).ToList())
            .Single(c => c.Name == "pragma_rt");

        cookie.HttpOnly.Should().BeTrue();
        cookie.Expires.Should().NotBeNull();
        cookie.Expires!.Value.Should().BeAfter(DateTimeOffset.UtcNow.AddDays(13));
    }

    [Fact]
    public async Task LogoutOtherDevices_RefreshCookie_LivesAsLongAsRefreshToken()
    {
        var login = await _client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequestDto("admin@pragma.edu.az", CustomWebApplicationFactory.TestAdminPassword));
        var tokens = await login.Content.ReadFromJsonAsync<AuthResponseDto>();
        var loginCookie = SetCookieHeaderValue.ParseList(login.Headers.GetValues(HeaderNames.SetCookie).ToList())
            .Single(c => c.Name == "pragma_rt");

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/account/logout-other-devices")
        {
            Content = JsonContent.Create(new { })
        };
        request.Headers.Authorization = new("Bearer", tokens!.AccessToken);
        request.Headers.Add(HeaderNames.Cookie, $"pragma_rt={loginCookie.Value}");

        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var cookie = SetCookieHeaderValue.ParseList(response.Headers.GetValues(HeaderNames.SetCookie).ToList())
            .Single(c => c.Name == "pragma_rt");
        cookie.Path.ToString().Should().Be("/");
        cookie.Expires!.Value.Should().BeAfter(DateTimeOffset.UtcNow.AddDays(13));
    }

    [Fact]
    public async Task LoginAndRefresh_ResponseBodies_DoNotContainRefreshToken()
    {
        var login = await _client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequestDto("admin@pragma.edu.az", CustomWebApplicationFactory.TestAdminPassword));
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var refreshToken = RefreshCookie.Read(login);
        (await login.Content.ReadAsStringAsync()).Should().NotContain(refreshToken).And.NotContainEquivalentOf("\"refreshToken\"");

        var refresh = await RefreshCookie.RefreshAsync(_client, refreshToken);
        refresh.StatusCode.Should().Be(HttpStatusCode.OK);
        var rotated = RefreshCookie.Read(refresh);
        var body = await refresh.Content.ReadAsStringAsync();
        body.Should().NotContain(rotated).And.NotContainEquivalentOf("\"refreshToken\"");
        body.Should().Contain("refreshTokenExpiresUtc");
    }

    [Fact]
    public async Task Refresh_WithTokenOnlyInBody_Returns401()
    {
        var login = await _client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequestDto("admin@pragma.edu.az", CustomWebApplicationFactory.TestAdminPassword));
        var refreshToken = RefreshCookie.Read(login);

        var response = await _client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await RefreshCookie.RefreshAsync(_client, refreshToken)).StatusCode.Should().Be(HttpStatusCode.OK,
            "a body-only refresh attempt must neither rotate nor revoke the cookie token");
    }

    [Fact]
    public async Task Logout_WithTokenOnlyInBody_DoesNotRevokeIt()
    {
        var login = await _client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequestDto("admin@pragma.edu.az", CustomWebApplicationFactory.TestAdminPassword));
        var refreshToken = RefreshCookie.Read(login);

        (await _client.PostAsJsonAsync("/api/v1/auth/logout", new { refreshToken })).StatusCode.Should().Be(HttpStatusCode.OK);
        var stillValid = await RefreshCookie.RefreshAsync(_client, refreshToken);
        stillValid.StatusCode.Should().Be(HttpStatusCode.OK);

        var rotated = RefreshCookie.Read(stillValid);
        (await RefreshCookie.PostAsync(_client, "/api/v1/auth/logout", rotated)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await RefreshCookie.RefreshAsync(_client, rotated)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
