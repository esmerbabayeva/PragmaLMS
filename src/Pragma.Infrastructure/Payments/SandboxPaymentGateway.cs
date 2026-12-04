using Pragma.Application.Common;
using Pragma.Application.Contracts;

namespace Pragma.Infrastructure.Payments;

/// <summary>
/// Real pul hərəkəti olmayan test ödəniş şlüzü. Yalnız sənədləşdirilmiş test kartlarını qəbul edir.
/// </summary>
public sealed class SandboxPaymentGateway : IPaymentGateway
{
    public const string ThreeDsCode = "123456";

    private static readonly Dictionary<string, (GatewayOutcome Outcome, string? Code, string? Message)> TestCards = new()
    {
        ["4242424242424242"] = (GatewayOutcome.Approved, null, null),
        ["5555555555554444"] = (GatewayOutcome.Approved, null, null),
        ["4000000000003220"] = (GatewayOutcome.RequiresThreeDs, null, null),
        ["4000000000000002"] = (GatewayOutcome.Declined, "card_declined", "Kart bank tərəfindən rədd edildi."),
        ["4000000000009995"] = (GatewayOutcome.Declined, "insufficient_funds", "Kartda kifayət qədər vəsait yoxdur."),
        ["4000000000000069"] = (GatewayOutcome.Declined, "expired_card", "Kartın müddəti bitib."),
        ["4000000000000127"] = (GatewayOutcome.Declined, "incorrect_cvc", "CVC kodu yanlışdır.")
    };

    public Task<GatewayChargeResult> ChargeAsync(CardDetails card, decimal amount, string currency, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var digits = CardNumber.Normalize(card.Number);
        var brand = CardNumber.DetectBrand(digits);
        var last4 = CardNumber.Last4(digits);

        if (!TestCards.TryGetValue(digits, out var behaviour))
        {
            return Task.FromResult(new GatewayChargeResult(
                GatewayOutcome.Declined, brand, last4, "test_card_required",
                "Sandbox rejimində yalnız test kartları qəbul olunur. Real kart məlumatı daxil etməyin."));
        }

        return Task.FromResult(new GatewayChargeResult(behaviour.Outcome, brand, last4, behaviour.Code, behaviour.Message));
    }

    public Task<bool> VerifyThreeDsAsync(string code, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(string.Equals(code, ThreeDsCode, StringComparison.Ordinal));
    }
}
