using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Pragma.API.Configuration;
using Pragma.API.Middlewares;
using Xunit;

namespace Pragma.UnitTests;

public class ProxyAwareClientIpTests
{
    private const string ProxyIp = "172.18.0.5";

    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(v => $"ForwardedHeaders:{v.Key}", v => (string?)v.Value))
            .Build();

    private static async Task<HttpContext> SendThroughProxyAsync(IConfiguration config, string remoteIp, string forwardedFor)
    {
        var options = new ForwardedHeadersOptions();
        ProxyAwareClientIp.Configure(options, config);
        var middleware = new ForwardedHeadersMiddleware(_ => Task.CompletedTask, NullLoggerFactory.Instance, Options.Create(options));

        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(remoteIp);
        context.Request.Headers["X-Forwarded-For"] = forwardedFor;
        await middleware.Invoke(context);
        return context;
    }

    [Fact]
    public async Task TrustedProxyNetwork_UsesForwardedClientIpAsPartition()
    {
        var config = Config(("KnownNetworks:0", "172.18.0.0/16"));

        var first = await SendThroughProxyAsync(config, ProxyIp, "203.0.113.7");
        var second = await SendThroughProxyAsync(config, ProxyIp, "198.51.100.9");

        Assert.Equal("203.0.113.7", ProxyAwareClientIp.PartitionKey(first));
        Assert.Equal("198.51.100.9", ProxyAwareClientIp.PartitionKey(second));
        Assert.Equal("ip:203.0.113.7", SessionRateLimitPolicy.PartitionKey(first));
    }

    [Fact]
    public async Task TrustedProxyAddress_UsesForwardedClientIp()
    {
        var context = await SendThroughProxyAsync(Config(("KnownProxies:0", ProxyIp)), ProxyIp, "203.0.113.7");

        Assert.Equal("203.0.113.7", ProxyAwareClientIp.PartitionKey(context));
    }

    [Fact]
    public async Task UntrustedSender_KeepsSocketIp()
    {
        var context = await SendThroughProxyAsync(Config(("KnownNetworks:0", "172.18.0.0/16")), "10.9.9.9", "203.0.113.7");

        Assert.Equal("10.9.9.9", ProxyAwareClientIp.PartitionKey(context));
    }

    [Fact]
    public async Task SpoofedChain_OnlyLastHopFromTrustedProxyIsUsed()
    {
        var context = await SendThroughProxyAsync(Config(("KnownNetworks:0", "172.18.0.0/16")), ProxyIp, "1.2.3.4, 203.0.113.7");

        Assert.Equal("203.0.113.7", ProxyAwareClientIp.PartitionKey(context));
    }

    [Fact]
    public void InvalidOrEmptyEntries_AreIgnored()
    {
        var config = Config(("KnownProxies:0", ""), ("KnownNetworks:0", "not-a-network"), ("KnownNetworks:1", ""));
        var options = new ForwardedHeadersOptions();
        var defaultProxies = options.KnownProxies.Count;
        var defaultNetworks = options.KnownIPNetworks.Count;

        ProxyAwareClientIp.Configure(options, config);

        Assert.False(ProxyAwareClientIp.HasCustomProxies(config));
        Assert.Equal(defaultProxies, options.KnownProxies.Count);
        Assert.Equal(defaultNetworks, options.KnownIPNetworks.Count);
        Assert.Equal(1, options.ForwardLimit);
    }

    [Fact]
    public void MissingRemoteIp_UsesUnknownPartition()
    {
        Assert.Equal("unknown", ProxyAwareClientIp.PartitionKey(new DefaultHttpContext()));
    }
}
