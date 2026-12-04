using FluentValidation;
using Pragma.Application.Common;
using Pragma.Application.DTOs.Subscription;

namespace Pragma.Application.Validators.Subscription;

public class PayWithCardRequestValidator : AbstractValidator<PayWithCardRequest>
{
    public PayWithCardRequestValidator(TimeProvider timeProvider)
    {
        RuleFor(x => x.HolderName)
            .NotEmpty().WithMessage("Kart sahibinin adı tələb olunur.")
            .Length(2, 100).WithMessage("Kart sahibinin adı 2–100 simvol olmalıdır.");

        RuleFor(x => x.CardNumber)
            .Must(n => CardNumber.PassesLuhn(CardNumber.Normalize(n)))
            .WithMessage("Kart nömrəsi yanlışdır.");

        RuleFor(x => x.ExpMonth)
            .InclusiveBetween(1, 12).WithMessage("Bitmə ayı 1–12 arasında olmalıdır.");

        RuleFor(x => x.ExpYear)
            .InclusiveBetween(2000, 2100).WithMessage("Bitmə ili yanlışdır.");

        RuleFor(x => x)
            .Must(x => IsNotExpired(x.ExpMonth, x.ExpYear, timeProvider.GetUtcNow().UtcDateTime))
            .When(x => x.ExpMonth is >= 1 and <= 12 && x.ExpYear is >= 2000 and <= 2100)
            .WithName("Expiry")
            .WithMessage("Kartın müddəti bitib.");

        RuleFor(x => x.Cvc)
            .NotEmpty().WithMessage("CVC tələb olunur.")
            .Matches("^[0-9]{3,4}$").WithMessage("CVC 3 və ya 4 rəqəm olmalıdır.");
    }

    private static bool IsNotExpired(int month, int year, DateTime nowUtc) =>
        new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1) > nowUtc;
}
