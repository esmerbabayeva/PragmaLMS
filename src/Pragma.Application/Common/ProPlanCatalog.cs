using Pragma.Domain.Enums;

namespace Pragma.Application.Common;

public sealed record ProPlanDefinition(ProPlan Plan, string Code, decimal Price, string Currency, int DurationDays);

public static class ProPlanCatalog
{
    public const string Currency = "AZN";

    public static readonly ProPlanDefinition Monthly = new(ProPlan.Monthly, "monthly", 19.90m, Currency, 30);
    public static readonly ProPlanDefinition Yearly = new(ProPlan.Yearly, "yearly", 179.00m, Currency, 365);

    public static IReadOnlyList<ProPlanDefinition> All { get; } = [Monthly, Yearly];

    public static ProPlanDefinition Get(ProPlan plan) => plan == ProPlan.Yearly ? Yearly : Monthly;

    public static decimal MonthlyEquivalent(ProPlanDefinition plan) =>
        Math.Round(plan.Price / (plan.DurationDays / 30m), 2, MidpointRounding.AwayFromZero);

    public static int SavingsPercent(ProPlanDefinition plan)
    {
        if (plan.Plan == ProPlan.Monthly) return 0;
        var fullPrice = Monthly.Price * 12;
        return (int)Math.Round((fullPrice - plan.Price) / fullPrice * 100, MidpointRounding.AwayFromZero);
    }
}
