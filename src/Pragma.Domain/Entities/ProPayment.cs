using Pragma.Domain.Common;
using Pragma.Domain.Enums;

namespace Pragma.Domain.Entities;

public class ProPayment : BaseEntity
{
    public const int MaxCardAttempts = 5;
    public const int MaxThreeDsAttempts = 3;

    public Guid UserId { get; set; }
    public ProPlan Plan { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "AZN";
    public int DurationDays { get; set; }
    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;
    public string Provider { get; set; } = "PragmaPay Sandbox";
    public string? CardBrand { get; set; }
    public string? CardLast4 { get; set; }
    public string? FailureCode { get; set; }
    public string? FailureMessage { get; set; }
    public int CardAttempts { get; set; }
    public int ThreeDsAttempts { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? PaidAtUtc { get; set; }
    public string? ReceiptNumber { get; set; }
    public DateTime? ProValidUntilUtc { get; set; }

    public bool IsOpen => Status is PaymentStatus.Pending or PaymentStatus.RequiresAction or PaymentStatus.Failed;
}
