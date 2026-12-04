using System.Security.Claims;
using System.Threading.RateLimiting;

namespace Pragma.API.Middlewares;

public static class SessionRateLimitPolicy
{
    public const string Name = "session";
    public const int PermitLimit = 60;

    public static string PartitionKey(HttpContext httpContext)
    {
        var userId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return userId is not null
            ? $"user:{userId}"
            : $"ip:{httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";
    }

    public static RateLimitPartition<string> Create(HttpContext httpContext, bool isTesting) =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: PartitionKey(httpContext),
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = isTesting ? 10_000 : PermitLimit,
                Window = TimeSpan.FromMinutes(1)
            });
}
