using FluentValidation;
using Pragma.Application.Common;
using Pragma.Application.DTOs.Account;

namespace Pragma.Application.Validators.Account;

public class UpdateProfileRequestValidator : AbstractValidator<UpdateProfileRequest>
{
    public UpdateProfileRequestValidator()
    {
        RuleFor(x => x.FirstName)
            .NotEmpty().WithMessage("Ad mütləq daxil edilməlidir.")
            .MaximumLength(50).WithMessage("Ad 50 simvoldan çox ola bilməz.");

        RuleFor(x => x.LastName)
            .NotEmpty().WithMessage("Soyad mütləq daxil edilməlidir.")
            .MaximumLength(50).WithMessage("Soyad 50 simvoldan çox ola bilməz.");

        RuleFor(x => x.PhoneNumber)
            .MaximumLength(30).WithMessage("Telefon nömrəsi 30 simvoldan çox ola bilməz.")
            .When(x => x.PhoneNumber != null);

        RuleFor(x => x.Bio)
            .MaximumLength(500).WithMessage("Bio 500 simvoldan çox ola bilməz.")
            .When(x => x.Bio != null);
    }
}

public class ChangeEmailRequestValidator : AbstractValidator<ChangeEmailRequest>
{
    public ChangeEmailRequestValidator()
    {
        RuleFor(x => x.CurrentPassword)
            .NotEmpty().WithMessage("Cari şifrə mütləq daxil edilməlidir.");

        RuleFor(x => x.NewEmail)
            .NotEmpty().WithMessage("Yeni e-poçt mütləq daxil edilməlidir.")
            .EmailAddress().WithMessage("Düzgün e-poçt formatı daxil edin.")
            .MaximumLength(256).WithMessage("E-poçt 256 simvoldan çox ola bilməz.");
    }
}

public class ConfirmEmailChangeRequestValidator : AbstractValidator<ConfirmEmailChangeRequest>
{
    public ConfirmEmailChangeRequestValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage("İstifadəçi identifikatoru tələb olunur.");

        RuleFor(x => x.NewEmail)
            .NotEmpty().WithMessage("Yeni e-poçt tələb olunur.")
            .EmailAddress().WithMessage("Düzgün e-poçt formatı daxil edin.");

        RuleFor(x => x.Token)
            .NotEmpty().WithMessage("Təsdiq kodu tələb olunur.");
    }
}

public class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword)
            .NotEmpty().WithErrorCode(PasswordPolicy.CodeRequired)
            .WithMessage("Cari şifrə mütləq daxil edilməlidir.");

        RuleFor(x => x.NewPassword)
            .NotEmpty().WithErrorCode(PasswordPolicy.CodeRequired).WithMessage(PasswordPolicy.MessageRequired)
            .MinimumLength(PasswordPolicy.RequiredLength).WithErrorCode(PasswordPolicy.CodeMinLength).WithMessage(PasswordPolicy.MessageMinLength)
            .Matches(@"[A-Z]").WithErrorCode(PasswordPolicy.CodeUppercase).WithMessage(PasswordPolicy.MessageUppercase)
            .Matches(@"[a-z]").WithErrorCode(PasswordPolicy.CodeLowercase).WithMessage(PasswordPolicy.MessageLowercase)
            .Matches(@"[0-9]").WithErrorCode(PasswordPolicy.CodeDigit).WithMessage(PasswordPolicy.MessageDigit)
            .Matches(@"[^a-zA-Z0-9]").WithErrorCode(PasswordPolicy.CodeSpecialChar).WithMessage(PasswordPolicy.MessageSpecialChar);

        RuleFor(x => x.ConfirmNewPassword)
            .Equal(x => x.NewPassword).WithErrorCode(PasswordPolicy.CodeMismatch)
            .WithMessage("Təkrar şifrə əsas şifrə ilə eyni olmalıdır.");

        RuleFor(x => x)
            .Must(x => x.CurrentPassword != x.NewPassword)
            .WithErrorCode("Password.SameAsCurrent")
            .WithMessage("Yeni şifrə cari şifrədən fərqli olmalıdır.")
            .When(x => !string.IsNullOrEmpty(x.CurrentPassword) && !string.IsNullOrEmpty(x.NewPassword));
    }
}

public class SetInitialPasswordRequestValidator : AbstractValidator<SetInitialPasswordRequest>
{
    public SetInitialPasswordRequestValidator()
    {
        RuleFor(x => x.NewPassword)
            .NotEmpty().WithErrorCode(PasswordPolicy.CodeRequired).WithMessage(PasswordPolicy.MessageRequired)
            .MinimumLength(PasswordPolicy.RequiredLength).WithErrorCode(PasswordPolicy.CodeMinLength).WithMessage(PasswordPolicy.MessageMinLength)
            .Matches(@"[A-Z]").WithErrorCode(PasswordPolicy.CodeUppercase).WithMessage(PasswordPolicy.MessageUppercase)
            .Matches(@"[a-z]").WithErrorCode(PasswordPolicy.CodeLowercase).WithMessage(PasswordPolicy.MessageLowercase)
            .Matches(@"[0-9]").WithErrorCode(PasswordPolicy.CodeDigit).WithMessage(PasswordPolicy.MessageDigit)
            .Matches(@"[^a-zA-Z0-9]").WithErrorCode(PasswordPolicy.CodeSpecialChar).WithMessage(PasswordPolicy.MessageSpecialChar);

        RuleFor(x => x.ConfirmNewPassword)
            .Equal(x => x.NewPassword).WithErrorCode(PasswordPolicy.CodeMismatch)
            .WithMessage("Təkrar şifrə əsas şifrə ilə eyni olmalıdır.");
    }
}

public class UpdatePreferencesRequestValidator : AbstractValidator<UpdatePreferencesRequest>
{
    private static readonly string[] AllowedLanguages = ["az", "en", "ru"];
    private static readonly string[] AllowedThemes = ["light", "dark", "system"];
    private static readonly decimal[] AllowedSpeeds = [0.75m, 1.0m, 1.25m, 1.5m, 1.75m, 2.0m];

    public UpdatePreferencesRequestValidator()
    {
        RuleFor(x => x.PreferredLanguage)
            .Must(lang => lang == null || AllowedLanguages.Contains(lang))
            .WithMessage("Dil yalnız az, en, ru ola bilər.")
            .When(x => x.PreferredLanguage != null);

        RuleFor(x => x.ThemePreference)
            .Must(theme => theme == null || AllowedThemes.Contains(theme))
            .WithMessage("Tema yalnız light, dark, system ola bilər.")
            .When(x => x.ThemePreference != null);

        RuleFor(x => x.DailyGoalMinutes)
            .InclusiveBetween(15, 240)
            .WithMessage("Gündəlik öyrənmə məqsədi 15 ilə 240 dəqiqə arasında olmalıdır.")
            .When(x => x.DailyGoalMinutes.HasValue);

        RuleFor(x => x.DefaultPlaybackSpeed)
            .Must(speed => speed.HasValue && AllowedSpeeds.Contains(speed.Value))
            .WithMessage("Video sürəti yalnız 0.75, 1.0, 1.25, 1.5, 1.75 və ya 2.0 ola bilər.")
            .When(x => x.DefaultPlaybackSpeed.HasValue);
    }
}
