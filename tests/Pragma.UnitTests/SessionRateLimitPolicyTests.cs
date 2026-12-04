using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Pragma.API.Controllers;
using Pragma.API.Middlewares;
using Xunit;

namespace Pragma.UnitTests;

public class SessionRateLimitPolicyTests
{
    private static string? PolicyOf(Type controller, string action) =>
        controller.GetMethod(action, BindingFlags.Public | BindingFlags.Instance)!
            .GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName;

    private static HttpContext Context(string? userId, string ip = "10.0.0.1")
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        if (userId is not null)
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "Bearer"));
        return context;
    }

    [Fact]
    public void RefreshAndAvatarEndpoints_UseSessionPolicy_WhileLoginStaysStrict()
    {
        Assert.Equal(SessionRateLimitPolicy.Name, PolicyOf(typeof(AuthController), nameof(AuthController.RefreshToken)));
        Assert.Equal(SessionRateLimitPolicy.Name, PolicyOf(typeof(AccountController), nameof(AccountController.UploadAvatar)));
        Assert.Equal(SessionRateLimitPolicy.Name, PolicyOf(typeof(AccountController), nameof(AccountController.DeleteAvatar)));
        Assert.Equal("auth", PolicyOf(typeof(AuthController), nameof(AuthController.Login)));
        Assert.Equal("auth", PolicyOf(typeof(AuthController), nameof(AuthController.GoogleLogin)));
    }

    [Fact]
    public void PartitionKey_UsesUserIdWhenAuthenticated_AndIpOtherwise()
    {
        Assert.Equal("user:u-1", SessionRateLimitPolicy.PartitionKey(Context("u-1")));
        Assert.Equal("ip:10.0.0.1", SessionRateLimitPolicy.PartitionKey(Context(null)));
    }

    [Fact]
    public void Limiter_AllowsMoreThanStrictAuthLimit_AndSeparatesUsers()
    {
        using var limiter = PartitionedRateLimiter.Create<HttpContext, string>(c => SessionRateLimitPolicy.Create(c, isTesting: false));
        var first = Context("u-1");

        for (var i = 0; i < SessionRateLimitPolicy.PermitLimit; i++)
            Assert.True(limiter.AttemptAcquire(first).IsAcquired);

        Assert.True(SessionRateLimitPolicy.PermitLimit > 10);
        Assert.False(limiter.AttemptAcquire(first).IsAcquired);
        Assert.True(limiter.AttemptAcquire(Context("u-2")).IsAcquired);
    }
}
