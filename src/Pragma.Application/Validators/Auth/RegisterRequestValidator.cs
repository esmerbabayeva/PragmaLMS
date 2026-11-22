using FluentValidation;
using Pragma.Application.Common;
using Pragma.Application.DTOs.Auth;
using Pragma.Domain.Enums;

namespace Pragma.Application.Validators.Auth;

/// <summary>
/// Qeydiyyat sorğusu üçün FluentValidation qaydaları.
/// Vahid PasswordPolicy siyasətinə əsaslanır.
/// </summary>
public class RegisterRequestValidator : AbstractValidator<RegisterRequestDto>
{
    public RegisterRequestValidator()
    {
        RuleFor(x => x.FirstName)
            .NotEmpty().WithErrorCode("FirstName.Required").WithMessage("Ad mütləq daxil edilməlidir.")
            .MaximumLength(50).WithMessage("Ad 50 simvoldan çox ola bilməz.");

        RuleFor(x => x.LastName)
            .NotEmpty().WithErrorCode("LastName.Required").WithMessage("Soyad mütləq daxil edilməlidir.")
            .MaximumLength(50).WithMessage("Soyad 50 simvoldan çox ola bilməz.");

        RuleFor(x => x.Email)
            .NotEmpty().WithErrorCode("Email.Required").WithMessage("Email ünvanı mütləq daxil edilməlidir.")
            .EmailAddress().WithErrorCode("Email.Invalid").WithMessage("Düzgün email formatı daxil edin.");

        RuleFor(x => x.Password)
            .NotEmpty().WithErrorCode(PasswordPolicy.CodeRequired).WithMessage(PasswordPolicy.MessageRequired)
            .MinimumLength(PasswordPolicy.RequiredLength).WithErrorCode(PasswordPolicy.CodeMinLength).WithMessage(PasswordPolicy.MessageMinLength)
            .Matches(@"[A-Z]").WithErrorCode(PasswordPolicy.CodeUppercase).WithMessage(PasswordPolicy.MessageUppercase)
            .Matches(@"[a-z]").WithErrorCode(PasswordPolicy.CodeLowercase).WithMessage(PasswordPolicy.MessageLowercase)
            .Matches(@"[0-9]").WithErrorCode(PasswordPolicy.CodeDigit).WithMessage(PasswordPolicy.MessageDigit)
            .Matches(@"[^a-zA-Z0-9]").WithErrorCode(PasswordPolicy.CodeSpecialChar).WithMessage(PasswordPolicy.MessageSpecialChar);

        When(x => !string.IsNullOrEmpty(x.ConfirmPassword), () =>
        {
            RuleFor(x => x.ConfirmPassword)
                .Equal(x => x.Password).WithErrorCode(PasswordPolicy.CodeMismatch).WithMessage("Təkrar şifrə əsas şifrə ilə eyni olmalıdır.");
        });

        RuleFor(x => x.Role)
            .Must(role => string.IsNullOrWhiteSpace(role) || string.Equals(role, UserRoles.Student, StringComparison.OrdinalIgnoreCase))
            .WithErrorCode(PasswordPolicy.CodeInvalidRole).WithMessage("İctimai qeydiyyat yalnız 'Student' rolunu qəbul edir.");
    }
}
