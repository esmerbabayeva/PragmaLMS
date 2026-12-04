using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Notifications;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;

namespace Pragma.Infrastructure.Services;

/// <summary>
/// Müddəti bitmiş və AutoRenew=true olan Pro abunəliklərini sandbox ödəniş şlüzü ilə yeniləyir.
/// </summary>
public sealed class ProRenewalService : IProRenewalService
{
    private const string SandboxAutoRenewCard = "4242424242424242";
    private const string AutoRenewProvider = "PragmaPay Sandbox (AutoRenew)";

    private readonly AppDbContext _db;
    private readonly IPaymentGateway _gateway;
    private readonly IAuditLogService _audit;
    private readonly TimeProvider _time;
    private readonly ILogger<ProRenewalService> _logger;
    private readonly INotificationService? _notifications;

    public ProRenewalService(
        AppDbContext db,
        IPaymentGateway gateway,
        IAuditLogService audit,
        TimeProvider time,
        ILogger<ProRenewalService> logger,
        INotificationService? notifications = null)
    {
        _db = db;
        _gateway = gateway;
        _audit = audit;
        _time = time;
        _logger = logger;
        _notifications = notifications;
    }

    public async Task<ProRenewalSummaryDto> ProcessDueRenewalsAsync(CancellationToken ct = default)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var dueUsers = await _db.Users
            .Where(u => !u.IsDeleted && u.IsActive && u.AutoRenew && u.ProExpiresAtUtc != null && u.ProExpiresAtUtc <= now)
            .ToListAsync(ct);

        var renewed = 0;
        var failed = 0;

        foreach (var user in dueUsers)
        {
            ct.ThrowIfCancellationRequested();

            var holder = string.IsNullOrWhiteSpace(user.FullName) ? (user.Email ?? "Pragma User") : user.FullName;
            var card = new CardDetails(SandboxAutoRenewCard, 12, now.Year + 2, "123", holder);
            var charge = await _gateway.ChargeAsync(card, ProPlanCatalog.Monthly.Price, ProPlanCatalog.Currency, ct);

            var payment = new ProPayment
            {
                UserId = user.Id,
                Plan = ProPlan.Monthly,
                Amount = ProPlanCatalog.Monthly.Price,
                Currency = ProPlanCatalog.Currency,
                Provider = AutoRenewProvider,
                CardBrand = charge.CardBrand,
                CardLast4 = charge.CardLast4,
                ExpiresAtUtc = now
            };

            if (charge.Outcome == GatewayOutcome.Approved)
            {
                var newExpiry = user.ExtendProMonths(1, now, enableAutoRenew: true);
                payment.DurationDays = Math.Max(28, (int)Math.Round((newExpiry - now).TotalDays));
                payment.Status = PaymentStatus.Succeeded;
                payment.PaidAtUtc = now;
                payment.ProValidUntilUtc = newExpiry;
                payment.ReceiptNumber = $"PRG-{now:yyyyMMdd}-{payment.Id.ToString("N")[..8].ToUpperInvariant()}";

                _db.ProPayments.Add(payment);
                await _db.SaveChangesAsync(ct);

                await _audit.LogAsync(
                    userId: user.Id,
                    userEmail: user.Email,
                    action: "Subscription.AutoRenew",
                    entityName: nameof(ProPayment),
                    entityId: payment.Id.ToString(),
                    details: $"Pro avtomatik 1 ay yeniləndi. Yeni bitmə tarixi: {newExpiry:yyyy-MM-dd HH:mm} UTC, qəbz {payment.ReceiptNumber}",
                    cancellationToken: ct);

                if (_notifications != null)
                {
                    await _notifications.CreateNotificationAsync(new CreateNotificationDto(
                        UserId: user.Id,
                        Title: "Pro abunəliyiniz yeniləndi",
                        Message: "Pro üzvlüyünüz avtomatik olaraq 1 ay müddətinə uzadıldı.",
                        Type: NotificationType.System,
                        TargetUrl: ProExpiryReminder.TargetUrl), ct);
                }

                renewed++;
                _logger.LogInformation("Auto-renewed Pro subscription for user {UserId} until {ExpiresAtUtc}", user.Id, newExpiry);
            }
            else
            {
                payment.DurationDays = ProPlanCatalog.Monthly.DurationDays;
                payment.Status = PaymentStatus.Failed;
                payment.FailureCode = charge.DeclineCode ?? "auto_renew_declined";
                payment.FailureMessage = charge.DeclineMessage ?? "Avtomatik yenilənmə ödənişi uğursuz oldu.";
                user.AutoRenew = false;
                user.UpdatedAtUtc = now;

                _db.ProPayments.Add(payment);
                await _db.SaveChangesAsync(ct);

                await _audit.LogAsync(
                    userId: user.Id,
                    userEmail: user.Email,
                    action: "Subscription.AutoRenewFailed",
                    entityName: nameof(ProPayment),
                    entityId: payment.Id.ToString(),
                    details: $"Pro avtomatik yenilənmə uğursuz oldu ({payment.FailureCode}). AutoRenew söndürüldü.",
                    cancellationToken: ct);

                if (_notifications != null)
                {
                    await _notifications.CreateNotificationAsync(new CreateNotificationDto(
                        UserId: user.Id,
                        Title: "Pro abunəliyi yenilənə bilmədi",
                        Message: "Avtomatik yenilənmə ödənişi uğursuz olduğu üçün abunəlik dayandırıldı.",
                        Type: NotificationType.System,
                        TargetUrl: ProExpiryReminder.TargetUrl), ct);
                }

                failed++;
                _logger.LogWarning("Auto-renewal payment failed for user {UserId}: {Code}", user.Id, payment.FailureCode);
            }
        }

        return new ProRenewalSummaryDto(dueUsers.Count, renewed, failed, now);
    }
}
