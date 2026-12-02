namespace Pragma.Application.Contracts;

public sealed record CardDetails(string Number, int ExpMonth, int ExpYear, string Cvc, string HolderName);

public enum GatewayOutcome
{
    Approved = 1,
    RequiresThreeDs = 2,
    Declined = 3
}

public sealed record GatewayChargeResult(
    GatewayOutcome Outcome,
    string CardBrand,
    string CardLast4,
    string? DeclineCode = null,
    string? DeclineMessage = null);

public interface IPaymentGateway
{
    Task<GatewayChargeResult> ChargeAsync(CardDetails card, decimal amount, string currency, CancellationToken ct = default);
    Task<bool> VerifyThreeDsAsync(string code, CancellationToken ct = default);
}
