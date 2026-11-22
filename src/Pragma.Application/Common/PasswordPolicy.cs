namespace Pragma.Application.Common;

/// <summary>
/// Sistem üzrə vahid şifrə təhlükəsizlik qaydaları (Single Source of Truth).
/// ASP.NET Core Identity, FluentValidation, setup-dev və müştəri tərəfi bu qaydalara əsaslanır.
/// </summary>
public static class PasswordPolicy
{
    public const int RequiredLength = 8;
    public const bool RequireUppercase = true;
    public const bool RequireLowercase = true;
    public const bool RequireDigit = true;
    public const bool RequireNonAlphanumeric = true;

    // Sabit xəta kodları (Client i18n məpinqi üçün)
    public const string CodeRequired = "Password.Required";
    public const string CodeMinLength = "Password.MinLength";
    public const string CodeUppercase = "Password.Uppercase";
    public const string CodeLowercase = "Password.Lowercase";
    public const string CodeDigit = "Password.Digit";
    public const string CodeSpecialChar = "Password.SpecialChar";
    public const string CodeMismatch = "Password.Mismatch";
    public const string CodeInvalidRole = "Role.Invalid";
    public const string CodeEmailExists = "Email.Exists";

    public const string MessageRequired = "Şifrə mütləq daxil edilməlidir.";
    public const string MessageMinLength = "Şifrə ən azı 8 simvoldan ibarət olmalıdır.";
    public const string MessageUppercase = "Şifrədə ən azı 1 böyük hərf olmalıdır.";
    public const string MessageLowercase = "Şifrədə ən azı 1 kiçik hərf olmalıdır.";
    public const string MessageDigit = "Şifrədə ən azı 1 rəqəm olmalıdır.";
    public const string MessageSpecialChar = "Şifrədə ən azı 1 xüsusi simvol olmalıdır.";

    /// <summary>
    /// Verilmiş şifrənin vahid siyasətə uyğunluğunu yoxlayır və pozulan bütün qaydaların mesajlarını qaytarır.
    /// </summary>
    public static List<string> Validate(string? password)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(password))
        {
            errors.Add(MessageRequired);
            return errors;
        }

        if (password.Length < RequiredLength)
            errors.Add(MessageMinLength);

        if (RequireUppercase && !password.Any(char.IsUpper))
            errors.Add(MessageUppercase);

        if (RequireLowercase && !password.Any(char.IsLower))
            errors.Add(MessageLowercase);

        if (RequireDigit && !password.Any(char.IsDigit))
            errors.Add(MessageDigit);

        if (RequireNonAlphanumeric && !password.Any(ch => !char.IsLetterOrDigit(ch)))
            errors.Add(MessageSpecialChar);

        return errors;
    }
}
