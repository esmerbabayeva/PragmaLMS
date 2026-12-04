using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace Pragma.IntegrationTests;

public class GoogleClientConfigIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public GoogleClientConfigIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("")]
    [InlineData("your-google-client-id.apps.googleusercontent.com")]
    [InlineData("not-a-google-client-id")]
    public async Task Config_WithoutRealClientId_ReturnsNullGoogleClientId(string clientId)
    {
        var json = await GetConfigAsync(clientId);

        json.GetProperty("googleClientId").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Config_WithRealClientId_ExposesItForGoogleButton()
    {
        const string clientId = "1234567890-abc.apps.googleusercontent.com";

        var json = await GetConfigAsync(clientId);

        json.GetProperty("googleClientId").GetString().Should().Be(clientId);
    }

    private async Task<JsonElement> GetConfigAsync(string clientId)
    {
        using var client = _factory
            .WithWebHostBuilder(b => b.UseSetting("Google:ClientId", clientId))
            .CreateClient();

        return await client.GetFromJsonAsync<JsonElement>("/api/config");
    }
}
