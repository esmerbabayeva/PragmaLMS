using Pragma.Application.Common;

namespace Pragma.Application.Contracts;

public record SubscriptionStatusDto(
    bool IsPro,
    DateTime? ExpiresAtUtc,
    int DaysRemaining,
    string PlanName
);

public interface ISubscriptionService
{
    Task<Result<SubscriptionStatusDto>> GetStatusAsync(Guid userId, CancellationToken ct = default);
    Task<Result<SubscriptionStatusDto>> UpgradeToProAsync(Guid userId, CancellationToken ct = default);
    Task<Result<SubscriptionStatusDto>> CancelSubscriptionAsync(Guid userId, CancellationToken ct = default);
}
