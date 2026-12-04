using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pragma.Application.DTOs.Auth;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.IntegrationTests;

public class LoginLockoutIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private const int ShortLockoutSeconds = 2;
    private readonly CustomWebApplicationFactory _factory;

    public LoginLockoutIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private static async Task<(string Email, string Password)> RegisterAsync(HttpClient client)
    {
        var email = $"lock_{Guid.NewGuid():N}@pragma.edu.az";
        var password = $"Lk!{Guid.NewGuid():N}1aA";
        var res = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto("Kilid", "Test", email, password, Role: UserRoles.Student));
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        return (email, password);
    }

    [Fact]
    public void IdentityLockoutOptions_DefaultToThreeAttemptsAndThirtySeconds()
    {
        var options = _factory.Services.GetRequiredService<IOptions<IdentityOptions>>().Value.Lockout;

        options.MaxFailedAccessAttempts.Should().Be(3);
        options.DefaultLockoutTimeSpan.Should().Be(TimeSpan.FromSeconds(30));
        options.AllowedForNewUsers.Should().BeTrue();
    }

    [Fact]
    public async Task ThreeWrongPasswords_LockFor429_ThenUnlockAfterDuration_AndCounterResets()
    {
        using var shortFactory = _factory.WithWebHostBuilder(b => b.UseSetting("Auth:Lockout:DurationSeconds", ShortLockoutSeconds.ToString()));
        var client = shortFactory.CreateClient();
        var (email, password) = await RegisterAsync(client);

        var first = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, "Wrong!Pass1"));
        first.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ReadJsonAsync(first)).GetProperty("remainingAttempts").GetInt32().Should().Be(2);

        var second = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, "Wrong!Pass1"));
        (await ReadJsonAsync(second)).GetProperty("remainingAttempts").GetInt32().Should().Be(1);

        var third = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, "Wrong!Pass1"));
        third.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        var locked = await ReadJsonAsync(third);
        locked.GetProperty("title").GetString().Should().Be("Auth.LockedOut");
        locked.GetProperty("retryAfterSeconds").GetInt32().Should().BeInRange(1, ShortLockoutSeconds);
        locked.TryGetProperty("traceId", out _).Should().BeTrue();
        third.Headers.Contains("Retry-After").Should().BeTrue();

        (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, password))).StatusCode
            .Should().Be(HttpStatusCode.TooManyRequests, "kilid müddətində düzgün şifrə də qəbul edilmir");

        await Task.Delay(TimeSpan.FromSeconds(ShortLockoutSeconds + 1));

        (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, password))).StatusCode.Should().Be(HttpStatusCode.OK);

        var afterSuccess = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, "Wrong!Pass1"));
        (await ReadJsonAsync(afterSuccess)).GetProperty("remainingAttempts").GetInt32().Should().Be(2, "uğurlu girişdən sonra sayğac sıfırlanır");
    }
}
