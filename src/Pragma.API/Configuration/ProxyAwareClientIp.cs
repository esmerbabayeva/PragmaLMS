using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace Pragma.API.Configuration;

public static class ProxyAwareClientIp
{
    public const string SectionName = "ForwardedHeaders";

    public static bool IsEnabled(IConfiguration configuration) =>
        configuration.GetValue<bool>($"{SectionName}:Enabled");

    public static string PartitionKey(HttpContext httpContext) =>
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    public static void Configure(ForwardedHeadersOptions options, IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = section.GetValue<int?>("ForwardLimit") ?? 1;

        foreach (var proxy in ReadList(section, "KnownProxies"))
        {
            if (IPAddress.TryParse(proxy, out var ip))
                options.KnownProxies.Add(ip);
        }

        foreach (var network in ReadList(section, "KnownNetworks"))
        {
            if (System.Net.IPNetwork.TryParse(network, out var parsed))
                options.KnownIPNetworks.Add(parsed);
        }
    }

    public static bool HasCustomProxies(IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        return ReadList(section, "KnownProxies").Any(p => IPAddress.TryParse(p, out _))
            || ReadList(section, "KnownNetworks").Any(n => System.Net.IPNetwork.TryParse(n, out _));
    }

    private static IEnumerable<string> ReadList(IConfigurationSection section, string key) =>
        (section.GetSection(key).Get<string[]>() ?? [])
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim());
}
