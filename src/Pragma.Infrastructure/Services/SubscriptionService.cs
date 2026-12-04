using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Infrastructure.Identity;

namespace Pragma.Infrastructure.Services;

public class SubscriptionService : ISubscriptionService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IAuditLogService _auditLogService;
    private readonly IProExpiryReminder? _expiryReminder;
    private readonly TimeProvider _time;

    public SubscriptionService(
        UserManager<ApplicationUser> userManager,
        IAuditLogService auditLogService,
        IProExpiryReminder? expiryReminder = null,
        TimeProvider? time = null)
    {
        _userManager = userManager;
        _auditLogService = auditLogService;
        _expiryReminder = expiryReminder;
        _time = time ?? TimeProvider.System;
    }

    public async Task<Result<SubscriptionStatusDto>> GetStatusAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await FindActiveUserAsync(userId);
        if (user == null)
        {
            return UserNotFound();
        }

        var now = _time.GetUtcNow().UtcDateTime;
        var status = BuildStatus(user, now);

        if (status.IsPro && user.ProExpiresAtUtc.HasValue && _expiryReminder != null)
        {
            await _expiryReminder.RemindIfDueAsync(userId, user.ProExpiresAtUtc.Value, ct);
        }

        return Result<SubscriptionStatusDto>.Success(status);
    }

    public async Task<Result<SubscriptionStatusDto>> CancelSubscriptionAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await FindActiveUserAsync(userId);
        if (user == null)
        {
            return UserNotFound();
        }

        var now = _time.GetUtcNow().UtcDateTime;
        if (!user.IsProActiveAt(now))
        {
            return Result<SubscriptionStatusDto>.Failure(
                Error.Conflict("Subscription.NotActive", "Aktiv Pro abunəliyiniz yoxdur."));
        }

        if (!user.AutoRenew)
        {
            return Result<SubscriptionStatusDto>.Failure(
                Error.Conflict("Subscription.AlreadyCancelled", "Pro abunəliyiniz artıq ləğv edilib. Mövcud müddətin sonuna qədər aktiv qalacaq."));
        }

        user.AutoRenew = false;
        user.UpdatedAtUtc = now;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            var errors = string.Join("; ", updateResult.Errors.Select(e => e.Description));
            return Result<SubscriptionStatusDto>.Failure(Error.Failure("Subscription.CancelFailed", errors));
        }

        var expiresUtc = user.ProExpiresAtUtc!.Value;
        var localExpiry = FormatBakuDate(expiresUtc);

        await _auditLogService.LogAsync(
            userId: userId,
            userEmail: user.Email,
            action: "Subscription.Cancel",
            entityName: "ApplicationUser",
            entityId: userId.ToString(),
            details: $"İstifadəçi avtomatik yenilənməni söndürdü. Pro bitmə tarixi: {expiresUtc:yyyy-MM-dd HH:mm} UTC",
            cancellationToken: ct);

        return Result<SubscriptionStatusDto>.Success(BuildStatus(
            user,
            now,
            message: $"Pro {localExpiry} tarixinə qədər aktivdir, avtomatik yenilənmə söndürülüb."));
    }

    public async Task<Result<SubscriptionStatusDto>> ReactivateSubscriptionAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await FindActiveUserAsync(userId);
        if (user == null)
        {
            return UserNotFound();
        }

        var now = _time.GetUtcNow().UtcDateTime;
        if (!user.IsProActiveAt(now))
        {
            return Result<SubscriptionStatusDto>.Failure(
                Error.Conflict("Subscription.NotActive", "Aktiv Pro abunəliyiniz yoxdur. Yenidən aktivləşdirmək üçün plan seçib ödəniş edin."));
        }

        if (user.AutoRenew)
        {
            return Result<SubscriptionStatusDto>.Failure(
                Error.Conflict("Subscription.AlreadyActive", "Avtomatik yenilənmə artıq aktivdir."));
        }

        user.AutoRenew = true;
        user.UpdatedAtUtc = now;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            var errors = string.Join("; ", updateResult.Errors.Select(e => e.Description));
            return Result<SubscriptionStatusDto>.Failure(Error.Failure("Subscription.ReactivateFailed", errors));
        }

        await _auditLogService.LogAsync(
            userId: userId,
            userEmail: user.Email,
            action: "Subscription.Reactivate",
            entityName: "ApplicationUser",
            entityId: userId.ToString(),
            details: $"İstifadəçi avtomatik yenilənməni yenidən aktiv etdi. Pro bitmə tarixi: {user.ProExpiresAtUtc:yyyy-MM-dd HH:mm} UTC",
            cancellationToken: ct);

        return Result<SubscriptionStatusDto>.Success(BuildStatus(
            user,
            now,
            message: "Avtomatik yenilənmə yenidən aktivləşdirildi."));
    }

    public async Task<Result<SubscriptionStatusDto>> SimulateExpiryForDevAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await FindActiveUserAsync(userId);
        if (user == null)
        {
            return UserNotFound();
        }

        var now = _time.GetUtcNow().UtcDateTime;
        user.ProExpiresAtUtc = now.AddMinutes(-1);
        user.UpdatedAtUtc = now;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            var errors = string.Join("; ", updateResult.Errors.Select(e => e.Description));
            return Result<SubscriptionStatusDto>.Failure(Error.Failure("Subscription.SimulateExpiryFailed", errors));
        }

        return Result<SubscriptionStatusDto>.Success(BuildStatus(
            user,
            now,
            message: "Pro bitmə tarixi test üçün 1 dəqiqə əvvələ çəkildi."));
    }

    private async Task<ApplicationUser?> FindActiveUserAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        return user == null || user.IsDeleted ? null : user;
    }

    private static Result<SubscriptionStatusDto> UserNotFound() =>
        Result<SubscriptionStatusDto>.Failure(Error.NotFound("User.NotFound", "İstifadəçi tapılmadı."));

    private static SubscriptionStatusDto BuildStatus(ApplicationUser user, DateTime now, string? message = null)
    {
        var isPro = user.IsProActiveAt(now);
        var daysRemaining = isPro && user.ProExpiresAtUtc.HasValue
            ? Math.Max(0, (int)Math.Ceiling((user.ProExpiresAtUtc.Value - now).TotalDays))
            : 0;

        return new SubscriptionStatusDto(
            IsPro: isPro,
            ExpiresAtUtc: user.ProExpiresAtUtc,
            DaysRemaining: daysRemaining,
            PlanName: isPro ? "Pragma LMS Pro" : "Free",
            AutoRenew: isPro && user.AutoRenew,
            Message: message
        );
    }

    private static string FormatBakuDate(DateTime utcDate)
    {
        var baku = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcDate, DateTimeKind.Utc), FinalDeadlineHelper.BakuTimeZone);
        return baku.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
    }
}
