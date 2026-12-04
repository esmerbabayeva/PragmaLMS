using Microsoft.Extensions.Configuration;

namespace Pragma.Infrastructure.Services;

public static class GoogleClientId
{
    public const string ConfigKey = "Google:ClientId";

    public static string? Get(IConfiguration configuration)
    {
        var clientId = configuration[ConfigKey];
        return IsUsable(clientId) ? clientId : null;
    }

    public static bool IsUsable(string? clientId) =>
        !string.IsNullOrWhiteSpace(clientId)
        && clientId.EndsWith(".apps.googleusercontent.com", StringComparison.OrdinalIgnoreCase)
        && !clientId.StartsWith("your-", StringComparison.OrdinalIgnoreCase);
}
