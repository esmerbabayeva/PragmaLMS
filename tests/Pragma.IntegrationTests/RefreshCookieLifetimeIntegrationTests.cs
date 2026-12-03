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
}
