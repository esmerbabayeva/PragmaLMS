using Pragma.Application.Contracts;

namespace Pragma.Application.DTOs.Subscription;

public sealed record ProPlanDto(
    string Code,
    decimal Price,
    string Currency,
    int DurationDays,
    decimal MonthlyEquivalent,
    int SavingsPercent);

public sealed record CreateCheckoutRequest(string Plan);

public sealed record PayWithCardRequest(string CardNumber, int ExpMonth, int ExpYear, string Cvc, string HolderName);

public sealed record ConfirmThreeDsRequest(string Code);

public sealed record CheckoutDto(
    Guid PaymentId,
    string Plan,
    decimal Amount,
    string Currency,
    int DurationDays,
    string Status,
    DateTime ExpiresAtUtc,
    string? CardBrand,
    string? CardLast4,
    string? FailureCode,
    string? FailureMessage,
    int RemainingAttempts,
    string? ReceiptNumber,
    DateTime? PaidAtUtc,
    SubscriptionStatusDto? Subscription);

public sealed record PaymentHistoryItemDto(
    Guid PaymentId,
    string Plan,
    decimal Amount,
    string Currency,
    string Status,
    string? CardBrand,
    string? CardLast4,
    string? ReceiptNumber,
    DateTime CreatedAtUtc,
    DateTime? PaidAtUtc,
    DateTime? ProValidUntilUtc);

public sealed record ReceiptFileResult(byte[] Content, string ContentType, string FileName);
