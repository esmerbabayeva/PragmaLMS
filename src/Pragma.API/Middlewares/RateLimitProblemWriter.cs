using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;

namespace Pragma.API.Middlewares;

public static class RateLimitProblemWriter
{
    public const string Code = "RateLimit.TooManyRequests";
    public const int DefaultRetryAfterSeconds = 60;

    public static Task WriteAsync(HttpContext context, RateLimitLease lease, CancellationToken ct)
    {
        var retryAfterSeconds = lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
            ? Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
            : DefaultRetryAfterSeconds;

        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = Code,
            Detail = "Çox sayda cəhd edildi. Bir az sonra yenidən cəhd edin.",
            Instance = context.Request.Path
        };
        problem.Extensions["code"] = Code;
        problem.Extensions["retryAfterSeconds"] = retryAfterSeconds;
        problem.Extensions["traceId"] = context.TraceIdentifier;

        context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.Response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
        return context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", ct);
    }
}
