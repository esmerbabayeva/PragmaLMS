using Microsoft.AspNetCore.Identity;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Infrastructure.Identity;

namespace Pragma.Infrastructure.Services;

public class SubscriptionService : ISubscriptionService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IAuditLogService _auditLogService;

    public SubscriptionService(
        UserManager<ApplicationUser> userManager,
        IAuditLogService auditLogService)
    {
        _userManager = userManager;
        _auditLogService = auditLogService;
    }

    public async Task<Result<SubscriptionStatusDto>> GetStatusAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted)
        {
            return Result<SubscriptionStatusDto>.Failure(Error.NotFound("User.NotFound", "İstifadəçi tapılmadı."));
        }

        var isPro = user.IsProActive;
        var daysRemaining = 0;
        if (isPro)
        {
            daysRemaining = user.ProExpiresAtUtc.HasValue
                ? Math.Max(0, (int)Math.Ceiling((user.ProExpiresAtUtc.Value - DateTime.UtcNow).TotalDays))
                : 999;
        }

        return Result<SubscriptionStatusDto>.Success(new SubscriptionStatusDto(
            IsPro: isPro,
            ExpiresAtUtc: user.ProExpiresAtUtc,
            DaysRemaining: daysRemaining,
            PlanName: isPro ? "Pragma LMS Pro" : "Free"
        ));
    }

    public async Task<Result<SubscriptionStatusDto>> UpgradeToProAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted)
        {
            return Result<SubscriptionStatusDto>.Failure(Error.NotFound("User.NotFound", "İstifadəçi tapılmadı."));
        }

        const int FixedDurationDays = 30;
        var now = DateTime.UtcNow;

        user.IsPro = true;
        user.ProExpiresAtUtc = (user.ProExpiresAtUtc.HasValue && user.ProExpiresAtUtc.Value > now)
            ? user.ProExpiresAtUtc.Value.AddDays(FixedDurationDays)
            : now.AddDays(FixedDurationDays);
        user.UpdatedAtUtc = now;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            var errors = string.Join("; ", updateResult.Errors.Select(e => e.Description));
            return Result<SubscriptionStatusDto>.Failure(Error.Failure("Subscription.UpdateFailed", errors));
        }

        await _auditLogService.LogAsync(
            userId: userId,
            userEmail: user.Email,
            action: "Subscription.Upgrade",
            entityName: "ApplicationUser",
            entityId: userId.ToString(),
            details: $"İstifadəçi Pro abunəliyə yüksəldildi ({FixedDurationDays} gün)",
            cancellationToken: ct);

        var daysRemaining = (int)Math.Ceiling((user.ProExpiresAtUtc.Value - now).TotalDays);

        return Result<SubscriptionStatusDto>.Success(new SubscriptionStatusDto(
            IsPro: true,
            ExpiresAtUtc: user.ProExpiresAtUtc,
            DaysRemaining: Math.Max(0, daysRemaining),
            PlanName: "Pragma LMS Pro"
        ));
    }

    public async Task<Result<SubscriptionStatusDto>> CancelSubscriptionAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted)
        {
            return Result<SubscriptionStatusDto>.Failure(Error.NotFound("User.NotFound", "İstifadəçi tapılmadı."));
        }

        var now = DateTime.UtcNow;
        user.IsPro = false;
        user.ProExpiresAtUtc = null;
        user.UpdatedAtUtc = now;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            var errors = string.Join("; ", updateResult.Errors.Select(e => e.Description));
            return Result<SubscriptionStatusDto>.Failure(Error.Failure("Subscription.CancelFailed", errors));
        }

        await _auditLogService.LogAsync(
            userId: userId,
            userEmail: user.Email,
            action: "Subscription.Cancel",
            entityName: "ApplicationUser",
            entityId: userId.ToString(),
            details: "İstifadəçi Pro abunəliyini ləğv etdi",
            cancellationToken: ct);

        return Result<SubscriptionStatusDto>.Success(new SubscriptionStatusDto(
            IsPro: false,
            ExpiresAtUtc: null,
            DaysRemaining: 0,
            PlanName: "Free"
        ));
    }
}
