using FluentValidation;
using Pragma.Application.DTOs.Subscription;
using Pragma.Domain.Enums;

namespace Pragma.Application.Validators.Subscription;

public class CreateCheckoutRequestValidator : AbstractValidator<CreateCheckoutRequest>
{
    public CreateCheckoutRequestValidator()
    {
        RuleFor(x => x.Plan)
            .Must(BeKnownPlan)
            .WithMessage("Plan 'monthly' və ya 'yearly' olmalıdır.");
    }

    public static bool BeKnownPlan(string? plan) =>
        !string.IsNullOrWhiteSpace(plan)
        && !int.TryParse(plan, out _)
        && Enum.TryParse<ProPlan>(plan, ignoreCase: true, out var parsed)
        && Enum.IsDefined(parsed);
}

public class ConfirmThreeDsRequestValidator : AbstractValidator<ConfirmThreeDsRequest>
{
    public ConfirmThreeDsRequestValidator()
    {
        RuleFor(x => x.Code)
            .NotEmpty().WithMessage("Təsdiq kodu tələb olunur.")
            .Matches("^[0-9]{6}$").WithMessage("Təsdiq kodu 6 rəqəm olmalıdır.");
    }
}
