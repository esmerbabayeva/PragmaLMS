using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Pragma.Application.Common;

namespace Pragma.Infrastructure.Identity;

public sealed class LockoutSettings
{
    public const string SectionName = "Auth:Lockout";
    public const int DefaultMaxFailedAccessAttempts = 5;
    public const int DefaultDurationSeconds = 300;

    public int MaxFailedAccessAttempts { get; set; } = DefaultMaxFailedAccessAttempts;
    public int DurationSeconds { get; set; } = DefaultDurationSeconds;

    public static void Apply(LockoutOptions options, LockoutSettings settings)
    {
        options.AllowedForNewUsers = true;
        options.MaxFailedAccessAttempts = settings.MaxFailedAccessAttempts > 0 ? settings.MaxFailedAccessAttempts : DefaultMaxFailedAccessAttempts;
        options.DefaultLockoutTimeSpan = TimeSpan.FromSeconds(settings.DurationSeconds > 0 ? settings.DurationSeconds : DefaultDurationSeconds);
    }
}

public sealed record PasswordAttemptResult(bool Succeeded, Error? Error);

public sealed class PasswordAttemptGuard
{
    public const string LockedOutCode = "Auth.LockedOut";
    private static readonly TimeSpan PermanentBlockThreshold = TimeSpan.FromDays(1);

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly LockoutOptions _lockout;
    private readonly TimeProvider _clock;

    public PasswordAttemptGuard(UserManager<ApplicationUser> userManager, IOptions<IdentityOptions> identityOptions, TimeProvider? clock = null)
    {
        _userManager = userManager;
        _lockout = identityOptions.Value.Lockout;
        _clock = clock ?? TimeProvider.System;
    }

    public static PasswordAttemptGuard CreateDefault(UserManager<ApplicationUser> userManager)
    {
        var options = new IdentityOptions();
        LockoutSettings.Apply(options.Lockout, new LockoutSettings());
        return new PasswordAttemptGuard(userManager, Options.Create(options));
    }

    public static Error LockedOut(int retryAfterSeconds) =>
        Error.TooManyRequests(LockedOutCode, $"Çox sayda yanlış şifrə cəhdi. {retryAfterSeconds} saniyə sonra yenidən cəhd edin.")
            .WithMetadata("retryAfterSeconds", retryAfterSeconds);

    public static Error Blocked() =>
        Error.Forbidden(LockedOutCode, "Hesab təhlükəsizlik səbəbilə bloklanıb. Administratorla əlaqə saxlayın.");

    public Error? GetLockoutError(ApplicationUser user)
    {
        var now = _clock.GetUtcNow();
        if (!user.LockoutEnd.HasValue || user.LockoutEnd.Value <= now)
            return null;

        var remaining = user.LockoutEnd.Value - now;
        return remaining > PermanentBlockThreshold
            ? Blocked()
            : LockedOut((int)Math.Ceiling(remaining.TotalSeconds));
    }

    public async Task<PasswordAttemptResult> VerifyAsync(ApplicationUser user, string password, Error wrongPasswordError)
    {
        var lockout = GetLockoutError(user);
        if (lockout != null)
            return new PasswordAttemptResult(false, lockout);

        if (await _userManager.CheckPasswordAsync(user, password))
        {
            if (user.AccessFailedCount > 0)
                await _userManager.ResetAccessFailedCountAsync(user);
            return new PasswordAttemptResult(true, null);
        }

        if (!user.LockoutEnabled)
            return new PasswordAttemptResult(false, wrongPasswordError);

        await _userManager.AccessFailedAsync(user);
        lockout = GetLockoutError(user);
        if (lockout != null)
            return new PasswordAttemptResult(false, lockout);

        var remaining = Math.Max(0, _lockout.MaxFailedAccessAttempts - user.AccessFailedCount);
        return new PasswordAttemptResult(false, wrongPasswordError.WithMetadata("remainingAttempts", remaining));
    }
}
