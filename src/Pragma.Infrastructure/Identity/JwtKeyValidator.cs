namespace Pragma.Infrastructure.Identity;

/// <summary>
/// Mühitə uyğun olaraq JWT SecretKey konfiqurasiyasının təhlükəsizlik qaydalarını yoxlayan statik validator.
/// Development və Production mühitlərində koda daxil edilmiş (hardcoded) fallback açarlardan istifadə edilmir.
/// </summary>
public static class JwtKeyValidator
{
    public const string TestingFallbackKey = "PragmaTestOnlyJwtSecretKeyForUnitAndIntegrationTests1234567890!";
    public const string MissingKeyErrorMessage = "Jwt:SecretKey təyin edilməyib. 'dotnet user-secrets set \"Jwt:SecretKey\" \"<açar>\" --project src/Pragma.API' və ya 'JWT_SECRET_KEY' mühit dəyişəni təyin edin (və ya scripts/setup-dev.ps1 işlədin).";

    /// <summary>
    /// API işə salınarkən Jwt:SecretKey konfiqurasiyasının təyin olunduğunu və təhlükəsiz olduğunu yoxlayır.
    /// Testing mühiti xaricində (Development daxil) açar boş olduqda, 32 simvoldan qısa olduqda və ya CHANGE_ME ilə başladıqda
    /// anlaşılan xəta mesajı ilə InvalidOperationException atır.
    /// </summary>
    public static void EnsureConfigured(string? secretKey, string? environmentName)
    {
        var isTesting = string.Equals(environmentName, "Testing", StringComparison.OrdinalIgnoreCase);
        if (isTesting) return;

        if (string.IsNullOrWhiteSpace(secretKey))
        {
            throw new InvalidOperationException(MissingKeyErrorMessage);
        }

        if (secretKey.Length < 32)
        {
            throw new InvalidOperationException("Jwt:SecretKey ən azı 32 simvol uzunluğunda olmalıdır. 'dotnet user-secrets' və ya 'JWT_SECRET_KEY' mühit dəyişəni ilə təyin edin.");
        }

        if (secretKey.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Bütün mühitlərdə (Development daxil) yer tutucu (CHANGE_ME) JWT açarından istifadə qadağandır. 'dotnet user-secrets set \"Jwt:SecretKey\" \"<güclü_açar>\" --project src/Pragma.API' və ya 'JWT_SECRET_KEY' mühit dəyişəni ilə real açar təyin edin.");
        }
    }

    /// <summary>
    /// JWT SecretKey-i mühitə görə yoxlayır və qaytarır.
    /// Testing mühitində açar boş olduqda test açarı qaytarır.
    /// Development, Staging və Production mühitlərində:
    /// - Açar boş və ya whitespace olduqda xəta atılır (fallback yoxdur, setup-dev.ps1 tələb olunur).
    /// - 32 simvoldan qısa olduqda xəta atılır.
    /// - "DevelopmentOnly" və ya "YourSecretKeyHere" ehtiva etdikdə (qeyri-test mühitində) xəta atılır.
    /// </summary>
    public static string ValidateAndGetKey(string? secretKey, string? environmentName)
    {
        var isTesting = string.Equals(environmentName, "Testing", StringComparison.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(secretKey))
        {
            if (isTesting)
            {
                return TestingFallbackKey;
            }

            throw new InvalidOperationException(MissingKeyErrorMessage);
        }

        if (secretKey.Length < 32)
        {
            throw new InvalidOperationException("JWT SecretKey ən azı 32 simvol uzunluğunda olmalıdır. 'dotnet user-secrets' və ya 'JWT_SECRET_KEY' mühit dəyişəni ilə təyin edin.");
        }

        if (!isTesting)
        {
            if (secretKey.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Bütün mühitlərdə (Development daxil) yer tutucu (CHANGE_ME) JWT açarından istifadə qadağandır. 'dotnet user-secrets set \"Jwt:SecretKey\" \"<güclü_açar>\" --project src/Pragma.API' və ya 'JWT_SECRET_KEY' mühit dəyişəni ilə real açar təyin edin.");
            }

            if (secretKey.Contains("DevelopmentOnly", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Qeyri-test mühitində inkişaf üçün nəzərdə tutulmuş (DevelopmentOnly) JWT açarından istifadə edilə bilməz.");
            }

            if (secretKey.Contains("YourSecretKeyHere", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Qeyri-test mühitində nümunə/yer tutucu (placeholder) JWT açarından istifadə edilə bilməz.");
            }
        }

        return secretKey;
    }
}
