using FluentAssertions;
using Xunit;

namespace Pragma.IntegrationTests;

public class SecurityHeadersIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public SecurityHeadersIntegrationTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Portal_Csp_AllowsLiveRoomProviders_AndDoesNotBlockCameraOrMicrophone()
    {
        var response = await _client.GetAsync("/portal/index.html");

        var csp = string.Join(" ", response.Headers.GetValues("Content-Security-Policy"));
        Directive(csp, "script-src").Should().Contain("https://8x8.vc");
        Directive(csp, "frame-src").Should().Contain("https://8x8.vc").And.Contain("https://*.daily.co");
        Directive(csp, "connect-src").Should().Contain("https://8x8.vc").And.Contain("wss://8x8.vc");

        response.Headers.Contains("Permissions-Policy").Should().BeFalse();
        response.Headers.Contains("Feature-Policy").Should().BeFalse();
    }

    [Fact]
    public async Task Portal_Csp_AllowsYouTubeEmbedsAndExternalRecordingMedia()
    {
        var response = await _client.GetAsync("/portal/index.html");

        var csp = string.Join(" ", response.Headers.GetValues("Content-Security-Policy"));
        Directive(csp, "frame-src").Should().Contain("https://www.youtube.com");
        Directive(csp, "media-src").Should().Contain("'self'").And.Contain("https:");
    }

    [Fact]
    public async Task Portal_Csp_ConnectSrc_AllowsSameOriginWebSockets_WithoutWildcards()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/portal/index.html");
        request.Headers.Host = "localhost:5298";
        var response = await _client.SendAsync(request);

        var csp = string.Join(" ", response.Headers.GetValues("Content-Security-Policy"));
        var connectSrc = Directive(csp, "connect-src");
        var tokens = connectSrc.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        tokens.Should().Contain("ws://localhost:5298");
        tokens.Should().Contain("wss://localhost:5298");
        tokens.Should().NotContain("*");
        tokens.Should().NotContain("ws:");
        tokens.Should().NotContain("wss:");
    }

    private static string Directive(string csp, string name) =>
        csp.Split(';', StringSplitOptions.TrimEntries)
            .Single(d => d.StartsWith(name + " ", StringComparison.Ordinal));
}
