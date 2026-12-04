using Pragma.Application.Common;

namespace Pragma.Application.Contracts;

public record SubscriptionStatusDto(
    bool IsPro,
    DateTime? ExpiresAtUtc,
    int DaysRemaining,
    string PlanName,
    bool AutoRenew = false,
    string? Message = null
);

public record ProRenewalSummaryDto(
    int ProcessedCount,
    int RenewedCount,
    int FailedCount,
    DateTime CheckedAtUtc
);

public interface ISubscriptionService
{
    Task<Result<SubscriptionStatusDto>> GetStatusAsync(Guid userId, CancellationToken ct = default);
    Task<Result<SubscriptionStatusDto>> CancelSubscriptionAsync(Guid userId, CancellationToken ct = default);
    Task<Result<SubscriptionStatusDto>> ReactivateSubscriptionAsync(Guid userId, CancellationToken ct = default);
    Task<Result<SubscriptionStatusDto>> SimulateExpiryForDevAsync(Guid userId, CancellationToken ct = default);
}

public interface IProRenewalService
{
    Task<ProRenewalSummaryDto> ProcessDueRenewalsAsync(CancellationToken ct = default);
}
