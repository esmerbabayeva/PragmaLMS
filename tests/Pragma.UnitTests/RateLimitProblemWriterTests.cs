using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Pragma.API.Middlewares;
using Xunit;

namespace Pragma.UnitTests;

public class RateLimitProblemWriterTests
{
    private sealed class RejectedLease(TimeSpan? retryAfter) : RateLimitLease
    {
        public override bool IsAcquired => false;

        public override IEnumerable<string> MetadataNames =>
            retryAfter.HasValue ? [MetadataName.RetryAfter.Name] : [];

        public override bool TryGetMetadata(string metadataName, out object? metadata)
        {
            metadata = retryAfter.HasValue && metadataName == MetadataName.RetryAfter.Name ? retryAfter.Value : null;
            return metadata != null;
        }
    }

    private static async Task<(HttpContext Context, JsonElement Body)> WriteAsync(TimeSpan? retryAfter)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/v1/auth/login";
        context.Response.Body = new MemoryStream();

        await RateLimitProblemWriter.WriteAsync(context, new RejectedLease(retryAfter), CancellationToken.None);

        context.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(context.Response.Body);
        return (context, doc.RootElement.Clone());
    }

    [Fact]
    public async Task WriteAsync_WithRetryAfter_WritesProblemDetailsWithSeconds()
    {
        var (context, body) = await WriteAsync(TimeSpan.FromSeconds(42.2));

        Assert.Equal(StatusCodes.Status429TooManyRequests, context.Response.StatusCode);
        Assert.Equal("43", context.Response.Headers.RetryAfter.ToString());
        Assert.StartsWith("application/problem+json", context.Response.ContentType);
        Assert.Equal(RateLimitProblemWriter.Code, body.GetProperty("code").GetString());
        Assert.Equal(43, body.GetProperty("retryAfterSeconds").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("detail").GetString()));
        Assert.True(body.TryGetProperty("traceId", out _));
    }

    [Fact]
    public async Task WriteAsync_WithoutRetryAfter_UsesDefaultSeconds()
    {
        var (_, body) = await WriteAsync(null);

        Assert.Equal(RateLimitProblemWriter.DefaultRetryAfterSeconds, body.GetProperty("retryAfterSeconds").GetInt32());
    }
}
