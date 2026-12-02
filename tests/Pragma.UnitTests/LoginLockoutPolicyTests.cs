using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Moq;
using Pragma.Admin.Controllers;
using Pragma.Admin.Services;
using Pragma.Application.Common;
using Pragma.Infrastructure.Identity;
using Xunit;

namespace Pragma.UnitTests;

public class LoginLockoutPolicyTests
{
    private static Mock<UserManager<ApplicationUser>> UserManagerMock() =>
        new(Mock.Of<IUserStore<ApplicationUser>>(), null!, null!, null!, null!, null!, null!, null!, null!);

    private static PasswordAttemptGuard Guard(Mock<UserManager<ApplicationUser>> um)
    {
        var options = new IdentityOptions();
        LockoutSettings.Apply(options.Lockout, new LockoutSettings());
        return new PasswordAttemptGuard(um.Object, Options.Create(options));
    }

    [Fact]
    public void LockoutSettings_Defaults_AreThreeAttemptsThirtySecondsForNewUsers()
    {
        var options = new LockoutOptions();
        LockoutSettings.Apply(options, new LockoutSettings());

        Assert.Equal(3, options.MaxFailedAccessAttempts);
        Assert.Equal(TimeSpan.FromSeconds(30), options.DefaultLockoutTimeSpan);
        Assert.True(options.AllowedForNewUsers);
    }

    [Fact]
    public void LockoutSettings_InvalidValues_FallBackToDefaults()
    {
        var options = new LockoutOptions();
        LockoutSettings.Apply(options, new LockoutSettings { MaxFailedAccessAttempts = 0, DurationSeconds = -5 });

        Assert.Equal(3, options.MaxFailedAccessAttempts);
        Assert.Equal(TimeSpan.FromSeconds(30), options.DefaultLockoutTimeSpan);
    }

    [Fact]
    public void GetLockoutError_TemporaryLock_Returns429WithRetryAfter()
    {
        var guard = Guard(UserManagerMock());
        var user = new ApplicationUser { LockoutEnd = DateTimeOffset.UtcNow.AddSeconds(20) };

        var error = guard.GetLockoutError(user)!;

        Assert.Equal(PasswordAttemptGuard.LockedOutCode, error.Code);
        Assert.Equal(ErrorType.TooManyRequests, error.Type);
        Assert.InRange((int)error.Metadata["retryAfterSeconds"]!, 19, 20);
    }

    [Fact]
    public void GetLockoutError_AdminBlock_ReturnsForbidden_AndExpiredLockReturnsNull()
    {
        var guard = Guard(UserManagerMock());

        Assert.Equal(ErrorType.Forbidden, guard.GetLockoutError(new ApplicationUser { LockoutEnd = DateTimeOffset.UtcNow.AddYears(100) })!.Type);
        Assert.Null(guard.GetLockoutError(new ApplicationUser { LockoutEnd = DateTimeOffset.UtcNow.AddSeconds(-1) }));
    }

    [Fact]
    public async Task VerifyAsync_WrongPassword_ReturnsRemainingAttempts()
    {
        var um = UserManagerMock();
        var user = new ApplicationUser { LockoutEnabled = true };
        um.Setup(m => m.CheckPasswordAsync(user, "bad")).ReturnsAsync(false);
        um.Setup(m => m.AccessFailedAsync(user)).Callback(() => user.AccessFailedCount++).ReturnsAsync(IdentityResult.Success);

        var result = await Guard(um).VerifyAsync(user, "bad", Error.Unauthorized("Auth.InvalidCredentials", "x"));

        Assert.False(result.Succeeded);
        Assert.Equal("Auth.InvalidCredentials", result.Error!.Code);
        Assert.Equal(2, result.Error.Metadata["remainingAttempts"]);
    }

    [Fact]
    public async Task VerifyAsync_CorrectPassword_ResetsFailedCounter()
    {
        var um = UserManagerMock();
        var user = new ApplicationUser { LockoutEnabled = true, AccessFailedCount = 2 };
        um.Setup(m => m.CheckPasswordAsync(user, "good")).ReturnsAsync(true);
        um.Setup(m => m.ResetAccessFailedCountAsync(user)).ReturnsAsync(IdentityResult.Success);

        var result = await Guard(um).VerifyAsync(user, "good", Error.Unauthorized("x", "y"));

        Assert.True(result.Succeeded);
        um.Verify(m => m.ResetAccessFailedCountAsync(user), Times.Once);
    }

    [Fact]
    public void Error_Equality_IgnoresMetadata()
    {
        var plain = Error.Unauthorized("Auth.InvalidCredentials", "x");
        Assert.Equal(plain, plain.WithMetadata("remainingAttempts", 1));
    }

    [Theory]
    [InlineData(429, 30, null, "30 saniyəlik")]
    [InlineData(401, null, 2, "Qalan cəhd sayı: 2")]
    [InlineData(401, null, null, "Email və ya şifrə yanlışdır.")]
    public void AdminLogin_DescribesApiOutcome(int status, int? retryAfter, int? remaining, string expected)
    {
        var message = AccountController.DescribeLoginFailure(new ApiLoginOutcome(null, status, RetryAfterSeconds: retryAfter, RemainingAttempts: remaining));

        Assert.Contains(expected, message);
    }
}
