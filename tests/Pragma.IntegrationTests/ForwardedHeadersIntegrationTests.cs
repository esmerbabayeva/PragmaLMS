using System.Collections.Concurrent;
using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Pragma.IntegrationTests;

public class ForwardedHeadersIntegrationTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
    private const string ClientIp = "203.0.113.195";

    [Fact]
    public async Task Enabled_RequestFromKnownNetworkProxy_UsesForwardedClientIpAndScheme()
    {
        var (remoteIp, scheme) = await SendThroughProxyAsync(proxyIp: "10.20.30.40");

        remoteIp.Should().Be(ClientIp);
        scheme.Should().Be("https");
    }

    [Fact]
    public async Task Enabled_RequestFromUnknownProxy_IgnoresForwardedHeaders()
    {
        var (remoteIp, scheme) = await SendThroughProxyAsync(proxyIp: "198.51.100.7");

        remoteIp.Should().Be("198.51.100.7");
        scheme.Should().Be("http");
    }

    private async Task<(string? RemoteIp, string Scheme)> SendThroughProxyAsync(string proxyIp)
    {
        var observed = new ConcurrentQueue<(string? RemoteIp, string Scheme)>();
        using var app = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ForwardedHeaders:Enabled", "true");
            builder.UseSetting("ForwardedHeaders:KnownNetworks:0", "10.0.0.0/8");
            builder.ConfigureServices(services =>
                services.AddSingleton<IStartupFilter>(new ProxyConnectionFilter(IPAddress.Parse(proxyIp), observed)));
        });

        var request = new HttpRequestMessage(HttpMethod.Get, "/api/categories");
        request.Headers.Add("X-Forwarded-For", ClientIp);
        request.Headers.Add("X-Forwarded-Proto", "https");

        var response = await app.CreateClient().SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        observed.Should().ContainSingle();
        observed.TryPeek(out var result);
        return result;
    }

    private sealed class ProxyConnectionFilter(IPAddress proxyIp, ConcurrentQueue<(string? RemoteIp, string Scheme)> observed) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = proxyIp;
                await nextMiddleware();
                observed.Enqueue((context.Connection.RemoteIpAddress?.ToString(), context.Request.Scheme));
            });
            next(app);
        };
    }
}
