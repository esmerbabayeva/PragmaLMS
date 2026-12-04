using Pragma.Application.Common;
using Pragma.Application.DTOs.Subscription;

namespace Pragma.Application.Contracts;

public interface IProCheckoutService
{
    IReadOnlyList<ProPlanDto> GetPlans();
    Task<Result<CheckoutDto>> CreateCheckoutAsync(Guid userId, CreateCheckoutRequest request, CancellationToken ct = default);
    Task<Result<CheckoutDto>> GetCheckoutAsync(Guid userId, Guid paymentId, CancellationToken ct = default);
    Task<Result<CheckoutDto>> PayAsync(Guid userId, Guid paymentId, PayWithCardRequest request, CancellationToken ct = default);
    Task<Result<CheckoutDto>> ConfirmThreeDsAsync(Guid userId, Guid paymentId, ConfirmThreeDsRequest request, CancellationToken ct = default);
    Task<PagedResult<PaymentHistoryItemDto>> GetHistoryAsync(Guid userId, PagedQuery query, CancellationToken ct = default);
    Task<Result<ReceiptFileResult>> GetReceiptPdfAsync(Guid userId, Guid paymentId, CancellationToken ct = default);
}
