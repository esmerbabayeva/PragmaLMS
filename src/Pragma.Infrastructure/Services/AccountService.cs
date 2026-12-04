using System.Net;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Account;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Gamification;
using Pragma.Infrastructure.Identity;

namespace Pragma.Infrastructure.Services;

public class AccountService : IAccountService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ITokenService _tokenService;
    private readonly IAuditLogService _auditLogService;
    private readonly IEmailSender _emailSender;
    private readonly ICertificatePublicSettings _publicSettings;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AccountService> _logger;
    private readonly IHostEnvironment? _env;
    private readonly IAvatarStorageService? _avatarStorage;
    private readonly IAppDbContext? _context;
    private readonly PasswordAttemptGuard _passwordGuard;

    public AccountService(
        UserManager<ApplicationUser> userManager,
        ITokenService tokenService,
        IAuditLogService auditLogService,
        IEmailSender emailSender,
        ICertificatePublicSettings publicSettings,
        IConfiguration configuration,
        ILogger<AccountService> logger,
        IHostEnvironment? env = null,
        IAvatarStorageService? avatarStorage = null,
        IAppDbContext? context = null,
        PasswordAttemptGuard? passwordGuard = null)
    {
        _userManager = userManager;
        _tokenService = tokenService;
        _auditLogService = auditLogService;
        _emailSender = emailSender;
        _publicSettings = publicSettings;
        _configuration = configuration;
        _logger = logger;
        _env = env;
        _avatarStorage = avatarStorage;
        _context = context;
        _passwordGuard = passwordGuard ?? PasswordAttemptGuard.CreateDefault(userManager);
    }

    public async Task<Result<AccountProfileDto>> GetProfileAsync(
        Guid userId, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted || !user.IsActive)
            return Result<AccountProfileDto>.Failure(
                Error.NotFound("Account.UserNotFound", "İstifadəçi tapılmadı."));

        var hasPassword = await _userManager.HasPasswordAsync(user);
        return Result<AccountProfileDto>.Success(MapToDto(user, await _userManager.GetRolesAsync(user), hasPassword));
    }

    public async Task<Result<AccountProfileDto>> UpdateProfileAsync(
        Guid userId, UpdateProfileRequest request, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted || !user.IsActive)
            return Result<AccountProfileDto>.Failure(
                Error.NotFound("Account.UserNotFound", "İstifadəçi tapılmadı."));

        user.FirstName = request.FirstName.Trim();
        user.LastName = request.LastName.Trim();
        user.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();
        user.Bio = string.IsNullOrWhiteSpace(request.Bio) ? null : request.Bio.Trim();
        user.UpdatedAtUtc = DateTime.UtcNow;

        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            var errors = string.Join(", ", result.Errors.Select(e => e.Description));
            return Result<AccountProfileDto>.Failure(
                Error.Failure("Account.UpdateFailed", $"Profil yenilənə bilmədi: {errors}"));
        }

        await _auditLogService.LogAsync(userId, user.Email, "ProfileUpdated", "ApplicationUser", userId.ToString(), $"Profil yeniləndi: {user.Email}", cancellationToken: ct);
        var roles = await _userManager.GetRolesAsync(user);
        var hasPassword = await _userManager.HasPasswordAsync(user);
        return Result<AccountProfileDto>.Success(MapToDto(user, roles, hasPassword));
    }

    public async Task<Result<EmailChangeInitiatedDto>> ChangeEmailAsync(
        Guid userId, ChangeEmailRequest request, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted || !user.IsActive)
            return Result<EmailChangeInitiatedDto>.Failure(
                Error.NotFound("Account.UserNotFound", "İstifadəçi tapılmadı."));

        var lockout = _passwordGuard.GetLockoutError(user);
        if (lockout != null)
            return Result<EmailChangeInitiatedDto>.Failure(lockout);

        if (!await _userManager.HasPasswordAsync(user))
            return Result<EmailChangeInitiatedDto>.Failure(
                Error.Validation("Account.NoPasswordSet", "Bu hesab üçün şifrə təyin edilməyib."));

        var passwordCheck = await _passwordGuard.VerifyAsync(user, request.CurrentPassword,
            Error.Validation("Account.WrongCurrentPassword", "Cari şifrə yanlışdır."));
        if (!passwordCheck.Succeeded)
            return Result<EmailChangeInitiatedDto>.Failure(passwordCheck.Error!);

        var cleanNewEmail = request.NewEmail.Trim().ToLowerInvariant();
        var normalizedNew = cleanNewEmail.ToUpperInvariant();
        if (user.NormalizedEmail == normalizedNew)
            return Result<EmailChangeInitiatedDto>.Failure(
                Error.Validation("Account.EmailSameAsCurrent", "Yeni e-poçt cari ilə eynidir."));

        var existing = await _userManager.FindByEmailAsync(cleanNewEmail);
        if (existing != null && existing.Id != userId)
            return Result<EmailChangeInitiatedDto>.Failure(
                Error.Conflict("Account.EmailTaken", "Bu e-poçt artıq istifadə olunur."));

        var dispatchResult = await DispatchEmailChangeConfirmationAsync(user, cleanNewEmail, ct);
        if (dispatchResult.IsFailure)
            return dispatchResult;

        user.PendingEmail = cleanNewEmail;
        user.UpdatedAtUtc = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);

        await _auditLogService.LogAsync(userId, user.Email, "EmailChangeRequested", "ApplicationUser", userId.ToString(), $"E-poçt dəyişikliyi təsdiq linki göndərildi: {cleanNewEmail}", cancellationToken: ct);
        return dispatchResult;
    }

    public async Task<Result<EmailChangeInitiatedDto>> ResendEmailChangeAsync(
        Guid userId, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted || !user.IsActive)
            return Result<EmailChangeInitiatedDto>.Failure(
                Error.NotFound("Account.UserNotFound", "İstifadəçi tapılmadı."));

        if (string.IsNullOrWhiteSpace(user.PendingEmail))
            return Result<EmailChangeInitiatedDto>.Failure(
                Error.Validation("Account.NoPendingEmail", "Gözləyən e-poçt dəyişikliyi yoxdur."));

        var cleanNewEmail = user.PendingEmail.Trim().ToLowerInvariant();
        var existing = await _userManager.FindByEmailAsync(cleanNewEmail);
        if (existing != null && existing.Id != userId)
            return Result<EmailChangeInitiatedDto>.Failure(
                Error.Conflict("Account.EmailTaken", "Bu e-poçt artıq istifadə olunur."));

        var dispatchResult = await DispatchEmailChangeConfirmationAsync(user, cleanNewEmail, ct);
        if (dispatchResult.IsFailure)
            return dispatchResult;

        await _auditLogService.LogAsync(userId, user.Email, "EmailChangeResent", "ApplicationUser", userId.ToString(), $"E-poçt təsdiq linki yenidən göndərildi: {cleanNewEmail}", cancellationToken: ct);
        return dispatchResult;
    }

    public async Task<Result<bool>> CancelEmailChangeAsync(
        Guid userId, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted || !user.IsActive)
            return Result<bool>.Failure(
                Error.NotFound("Account.UserNotFound", "İstifadəçi tapılmadı."));

        var cancelledEmail = user.PendingEmail;
        user.PendingEmail = null;
        user.UpdatedAtUtc = DateTime.UtcNow;
        var updateRes = await _userManager.UpdateAsync(user);
        if (!updateRes.Succeeded)
        {
            var errors = string.Join(", ", updateRes.Errors.Select(e => e.Description));
            return Result<bool>.Failure(
                Error.Failure("Account.UpdateFailed", $"Gözləyən e-poçt ləğv edilə bilmədi: {errors}"));
        }

        if (!string.IsNullOrWhiteSpace(cancelledEmail))
        {
            await _auditLogService.LogAsync(userId, user.Email, "EmailChangeCancelled", "ApplicationUser", userId.ToString(), $"E-poçt dəyişikliyi ləğv edildi: {cancelledEmail}", cancellationToken: ct);
        }

        return Result<bool>.Success(true);
    }

    private async Task<Result<EmailChangeInitiatedDto>> DispatchEmailChangeConfirmationAsync(
        ApplicationUser user, string cleanNewEmail, CancellationToken ct)
    {
        var rawToken = await _userManager.GenerateChangeEmailTokenAsync(user, cleanNewEmail);
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(rawToken));

        var baseUrl = (_configuration["App:PublicBaseUrl"]
            ?? _publicSettings.GetPublicBaseUrl()
            ?? "http://localhost:5298").TrimEnd('/');

        var confirmUrl = $"{baseUrl}/api/v1/account/confirm-email?userId={user.Id}&newEmail={Uri.EscapeDataString(cleanNewEmail)}&token={Uri.EscapeDataString(encodedToken)}";
        var encodedSafeUrl = WebUtility.HtmlEncode(confirmUrl);

        var subject = "Pragma LMS — E-poçt Dəyişikliyi Təsdiqi";
        var body = $"""
            <div style="font-family: Arial, sans-serif; max-width: 600px; margin: auto; padding: 20px; border: 1px solid #e0e0e0; border-radius: 8px;">
                <h2 style="color: #0071e3; margin-bottom: 16px;">Pragma LMS E-poçt Təsdiqi</h2>
                <p>Salam {WebUtility.HtmlEncode(user.FirstName)},</p>
                <p>E-poçt ünvanınızı <strong>{WebUtility.HtmlEncode(cleanNewEmail)}</strong> ünvanına dəyişmək üçün sorğu göndərdiniz. Təsdiqləmək üçün aşağıdakı linkə klikləyin:</p>
                <p style="margin: 24px 0;">
                    <a href="{encodedSafeUrl}" style="background-color: #0071e3; color: #ffffff; padding: 12px 24px; text-decoration: none; border-radius: 6px; font-weight: bold;">E-poçt Ünvanını Təsdiqlə</a>
                </p>
                <p style="color: #6B7280; font-size: 13px;">Bu sorğunu siz etməmisinizsə, məktubu nəzərə almayın və şifrənizi yeniləyin.</p>
            </div>
            """;

        try
        {
            await _emailSender.SendAsync(cleanNewEmail, subject, body, ct);
        }
        catch (SmtpNotConfiguredException ex)
        {
            if (_env?.IsDevelopment() == true)
            {
                _logger.LogWarning("SMTP is not configured in Development; email change link for {UserId} ({Email}): {ConfirmUrl}",
                    user.Id, cleanNewEmail, confirmUrl);
                Console.WriteLine($"[DEV EMAIL CONFIRM LINK] UserId={user.Id} | NewEmail={cleanNewEmail} | Link={confirmUrl}");

                return Result<EmailChangeInitiatedDto>.Success(new EmailChangeInitiatedDto(
                    ConfirmationSent: false,
                    Message: "SMTP konfiqurasiya edilməyib (Development): təsdiq linki konsola yazıldı.",
                    PendingEmail: cleanNewEmail,
                    DevConsoleFallback: true));
            }

            _logger.LogWarning(ex, "SMTP not configured; email change confirmation could not be dispatched for user {UserId}", user.Id);
            return Result<EmailChangeInitiatedDto>.Failure(
                Error.Failure("Account.SmtpNotConfigured", "SMTP xidməti konfiqurasiya edilməyib; təsdiq e-poçtu göndərilə bilmədi."));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to dispatch email change confirmation for user {UserId}", user.Id);
            return Result<EmailChangeInitiatedDto>.Failure(
                Error.Failure("Account.EmailDispatchFailed", "Təsdiq e-poçtu göndərilə bilmədi."));
        }

        return Result<EmailChangeInitiatedDto>.Success(new EmailChangeInitiatedDto(
            ConfirmationSent: true,
            Message: "Təsdiq linki yeni e-poçt ünvanınıza göndərildi.",
            PendingEmail: cleanNewEmail));
    }

    public async Task<Result<bool>> ConfirmEmailChangeAsync(
        Guid userId, string newEmail, string token, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted || !user.IsActive)
            return Result<bool>.Failure(
                Error.NotFound("Account.UserNotFound", "İstifadəçi tapılmadı."));

        var cleanNewEmail = newEmail.Trim().ToLowerInvariant();
        var existing = await _userManager.FindByEmailAsync(cleanNewEmail);
        if (existing != null && existing.Id != userId)
            return Result<bool>.Failure(
                Error.Conflict("Account.EmailTaken", "Bu e-poçt artıq istifadə olunur."));

        string decodedToken;
        try
        {
            decodedToken = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
        }
        catch (FormatException)
        {
            return Result<bool>.Failure(
                Error.Validation("Account.InvalidEmailToken", "Təsdiq kodu etibarsızdır və ya vaxtı bitib."));
        }

        var oldEmail = user.Email;
        var changeResult = await _userManager.ChangeEmailAsync(user, cleanNewEmail, decodedToken);
        if (!changeResult.Succeeded)
        {
            return Result<bool>.Failure(
                Error.Validation("Account.InvalidEmailToken", "Təsdiq kodu etibarsızdır və ya vaxtı bitib."));
        }

        // UserName/NormalizedEmail uyğunluğunu qoru
        var setUsernameResult = await _userManager.SetUserNameAsync(user, cleanNewEmail);
        if (!setUsernameResult.Succeeded)
        {
            var errors = string.Join(", ", setUsernameResult.Errors.Select(e => e.Description));
            return Result<bool>.Failure(
                Error.Failure("Account.EmailChangeFailed", $"İstifadəçi adı yenilənə bilmədi: {errors}"));
        }

        user.PendingEmail = null;
        user.UpdatedAtUtc = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);
        await _userManager.UpdateSecurityStampAsync(user);
        await _tokenService.RevokeAllUserTokensAsync(userId, ct);

        await _auditLogService.LogAsync(userId, cleanNewEmail, "EmailChanged", "ApplicationUser", userId.ToString(), $"E-poçt dəyişdirildi: {oldEmail} → {cleanNewEmail}", cancellationToken: ct);
        return Result<bool>.Success(true);
    }

    public async Task<Result<ChangePasswordResultDto>> ChangePasswordAsync(
        Guid userId,
        ChangePasswordRequest request,
        string? currentRefreshToken = null,
        string? ipAddress = null,
        string? userAgent = null,
        CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted || !user.IsActive)
            return Result<ChangePasswordResultDto>.Failure(
                Error.NotFound("Account.UserNotFound", "İstifadəçi tapılmadı."));

        var lockout = _passwordGuard.GetLockoutError(user);
        if (lockout != null)
            return Result<ChangePasswordResultDto>.Failure(lockout);

        if (!await _userManager.HasPasswordAsync(user))
            return Result<ChangePasswordResultDto>.Failure(
                Error.Validation("Account.NoPasswordSet", "Bu hesab üçün şifrə təyin edilməyib."));

        // Cari şifrə yoxlanışı
        var passwordCheck = await _passwordGuard.VerifyAsync(user, request.CurrentPassword,
            Error.Validation("Account.WrongCurrentPassword", "Cari şifrə yanlışdır."));
        if (!passwordCheck.Succeeded)
            return Result<ChangePasswordResultDto>.Failure(passwordCheck.Error!);

        var changeResult = await _userManager.ChangePasswordAsync(
            user, request.CurrentPassword, request.NewPassword);

        if (!changeResult.Succeeded)
        {
            var errors = string.Join(", ", changeResult.Errors.Select(e => e.Description));
            return Result<ChangePasswordResultDto>.Failure(
                Error.Validation("Account.PasswordChangeFailed", $"Şifrə dəyişdirilə bilmədi: {errors}"));
        }

        // SecurityStamp yenilə → digər cihazlardakı köhnə tokenləri ləğv et, cari sessiyanı yenilə
        await _userManager.UpdateSecurityStampAsync(user);

        string? newAccessToken = null;
        string? newRefreshToken = null;
        int? expiresInMinutes = null;
        DateTime? expiresUtc = null;
        DateTime? refreshTokenExpiresUtc = null;

        var effectiveRefreshToken = !string.IsNullOrWhiteSpace(currentRefreshToken)
            ? currentRefreshToken
            : request.CurrentRefreshToken;

        if (!string.IsNullOrWhiteSpace(effectiveRefreshToken))
        {
            await _tokenService.RevokeOtherUserTokensAsync(userId, effectiveRefreshToken, ct);
            var rotateResult = await _tokenService.RotateRefreshTokenAsync(effectiveRefreshToken, ipAddress, userAgent, ct);
            if (rotateResult.IsSuccess)
            {
                newAccessToken = rotateResult.Value.AccessToken;
                newRefreshToken = rotateResult.Value.RefreshToken;
                expiresInMinutes = rotateResult.Value.ExpiresInMinutes;
                expiresUtc = rotateResult.Value.ExpiresUtc;
                refreshTokenExpiresUtc = rotateResult.Value.RefreshTokenExpiresUtc;
            }
            else
            {
                await _tokenService.RevokeAllUserTokensAsync(userId, ct);
            }
        }
        else
        {
            await _tokenService.RevokeAllUserTokensAsync(userId, ct);
        }

        await _auditLogService.LogAsync(userId, user.Email, "PasswordChanged", "ApplicationUser", userId.ToString(), $"Şifrə dəyişdirildi: {user.Email}", cancellationToken: ct);
        return Result<ChangePasswordResultDto>.Success(new ChangePasswordResultDto(
            Success: true,
            AccessToken: newAccessToken,
            RefreshToken: newRefreshToken,
            ExpiresInMinutes: expiresInMinutes,
            ExpiresUtc: expiresUtc,
            RefreshTokenExpiresUtc: refreshTokenExpiresUtc));
    }

    public async Task<Result<ChangePasswordResultDto>> SetInitialPasswordAsync(
        Guid userId,
        SetInitialPasswordRequest request,
        string? currentRefreshToken = null,
        string? ipAddress = null,
        string? userAgent = null,
        CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted || !user.IsActive)
            return Result<ChangePasswordResultDto>.Failure(
                Error.NotFound("Account.UserNotFound", "İstifadəçi tapılmadı."));

        var lockout = _passwordGuard.GetLockoutError(user);
        if (lockout != null)
            return Result<ChangePasswordResultDto>.Failure(lockout);

        if (await _userManager.HasPasswordAsync(user))
            return Result<ChangePasswordResultDto>.Failure(
                Error.Conflict("Account.PasswordAlreadySet", "Bu hesab üçün artıq şifrə təyin edilib. Dəyişmək üçün cari şifrənizi daxil edin."));

        var addResult = await _userManager.AddPasswordAsync(user, request.NewPassword);
        if (!addResult.Succeeded)
        {
            var errors = string.Join(", ", addResult.Errors.Select(e => e.Description));
            return Result<ChangePasswordResultDto>.Failure(
                Error.Validation("Account.PasswordSetFailed", $"Şifrə təyin edilə bilmədi: {errors}"));
        }

        user.UpdatedAtUtc = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);

        TokenResultDto? issuedTokens = null;
        var effectiveRefreshToken = !string.IsNullOrWhiteSpace(currentRefreshToken)
            ? currentRefreshToken
            : request.CurrentRefreshToken;

        if (!string.IsNullOrWhiteSpace(effectiveRefreshToken))
        {
            await _tokenService.RevokeOtherUserTokensAsync(userId, effectiveRefreshToken, ct);
            var rotateResult = await _tokenService.RotateRefreshTokenAsync(effectiveRefreshToken, ipAddress, userAgent, ct);
            if (rotateResult.IsSuccess)
                issuedTokens = rotateResult.Value;
        }

        if (issuedTokens == null)
        {
            await _tokenService.RevokeAllUserTokensAsync(userId, ct);
            var roles = await _userManager.GetRolesAsync(user);
            issuedTokens = await _tokenService.GenerateTokensAsync(
                user.Id,
                user.Email ?? string.Empty,
                user.FullName,
                roles,
                ipAddress,
                userAgent,
                cancellationToken: ct);
        }

        await _auditLogService.LogAsync(userId, user.Email, "PasswordSet", "ApplicationUser", userId.ToString(), $"Şifrəsiz hesab üçün ilkin şifrə təyin edildi: {user.Email}", cancellationToken: ct);
        return Result<ChangePasswordResultDto>.Success(new ChangePasswordResultDto(
            Success: true,
            AccessToken: issuedTokens?.AccessToken,
            RefreshToken: issuedTokens?.RefreshToken,
            ExpiresInMinutes: issuedTokens?.ExpiresInMinutes,
            ExpiresUtc: issuedTokens?.ExpiresUtc,
            RefreshTokenExpiresUtc: issuedTokens?.RefreshTokenExpiresUtc));
    }

    public async Task<Result<AccountPreferencesDto>> GetPreferencesAsync(
        Guid userId, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted || !user.IsActive)
            return Result<AccountPreferencesDto>.Failure(
                Error.NotFound("Account.UserNotFound", "İstifadəçi tapılmadı."));

        return Result<AccountPreferencesDto>.Success(new AccountPreferencesDto(
            PreferredLanguage: string.IsNullOrWhiteSpace(user.PreferredLanguage) ? "az" : user.PreferredLanguage,
            ThemePreference: string.IsNullOrWhiteSpace(user.ThemePreference) ? "system" : user.ThemePreference,
            NotifyAnnouncements: user.NotifyAnnouncements,
            NotifyGradesAndReviews: user.NotifyGradesAndReviews,
            DailyGoalMinutes: user.DailyGoalMinutes > 0 ? user.DailyGoalMinutes : 30,
            AutoPlayNextLesson: user.AutoPlayNextLesson,
            DefaultPlaybackSpeed: user.DefaultPlaybackSpeed > 0 ? user.DefaultPlaybackSpeed : 1.0m,
            IsProfilePublic: user.IsProfilePublic,
            ShowProgressOnProfile: user.ShowProgressOnProfile));
    }

    public async Task<Result<bool>> UpdatePreferencesAsync(
        Guid userId, UpdatePreferencesRequest request, CancellationToken ct = default)
    {
        const int maxAttempts = 3;
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted || !user.IsActive)
            return Result<bool>.Failure(
                Error.NotFound("Account.UserNotFound", "İstifadəçi tapılmadı."));

        for (var attempt = 1; ; attempt++)
        {
            ApplyPreferences(user, request);
            user.UpdatedAtUtc = DateTime.UtcNow;

            var result = await _userManager.UpdateAsync(user);
            if (result.Succeeded)
                return Result<bool>.Success(true);

            // Eyni anda gələn iki seçim sorğusu (məs. dil və tema) ConcurrencyStamp toqquşması yaradır: təzə dəyərlərlə təkrar cəhd edirik
            var isConcurrencyFailure = result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure));
            if (!isConcurrencyFailure || attempt >= maxAttempts || _context is not DbContext db)
            {
                var errors = string.Join(", ", result.Errors.Select(e => e.Description));
                return Result<bool>.Failure(
                    Error.Failure("Account.PreferencesFailed", $"Üstünlüklər yenilənə bilmədi: {errors}"));
            }

            await db.Entry(user).ReloadAsync(ct);
        }
    }

    private static void ApplyPreferences(ApplicationUser user, UpdatePreferencesRequest request)
    {
        if (request.PreferredLanguage != null)
            user.PreferredLanguage = request.PreferredLanguage;

        if (request.ThemePreference != null)
            user.ThemePreference = request.ThemePreference;

        if (request.NotifyAnnouncements.HasValue)
            user.NotifyAnnouncements = request.NotifyAnnouncements.Value;

        if (request.NotifyGradesAndReviews.HasValue)
            user.NotifyGradesAndReviews = request.NotifyGradesAndReviews.Value;

        if (request.DailyGoalMinutes.HasValue)
            user.DailyGoalMinutes = request.DailyGoalMinutes.Value;

        if (request.AutoPlayNextLesson.HasValue)
            user.AutoPlayNextLesson = request.AutoPlayNextLesson.Value;

        if (request.DefaultPlaybackSpeed.HasValue)
            user.DefaultPlaybackSpeed = request.DefaultPlaybackSpeed.Value;

        if (request.IsProfilePublic.HasValue)
            user.IsProfilePublic = request.IsProfilePublic.Value;

        if (request.ShowProgressOnProfile.HasValue)
            user.ShowProgressOnProfile = request.ShowProgressOnProfile.Value;
    }

    public async Task<Result<bool>> LogoutAllDevicesAsync(
        Guid userId, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted || !user.IsActive)
            return Result<bool>.Failure(
                Error.NotFound("Account.UserNotFound", "İstifadəçi tapılmadı."));

        await _userManager.UpdateSecurityStampAsync(user);
        await _tokenService.RevokeAllUserTokensAsync(userId, ct);

        await _auditLogService.LogAsync(userId, user.Email, "LogoutAllDevices", "ApplicationUser", userId.ToString(), $"Bütün cihazlardan çıxış: {user.Email}", cancellationToken: ct);
        return Result<bool>.Success(true);
    }

    public async Task<Result<ChangePasswordResultDto>> LogoutOtherDevicesAsync(
        Guid userId,
        string? currentRefreshToken = null,
        string? ipAddress = null,
        string? userAgent = null,
        CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted || !user.IsActive)
            return Result<ChangePasswordResultDto>.Failure(
                Error.NotFound("Account.UserNotFound", "İstifadəçi tapılmadı."));

        await _userManager.UpdateSecurityStampAsync(user);

        string? newAccessToken = null;
        string? newRefreshToken = null;
        int? expiresInMinutes = null;
        DateTime? expiresUtc = null;
        DateTime? refreshTokenExpiresUtc = null;

        if (!string.IsNullOrWhiteSpace(currentRefreshToken))
        {
            await _tokenService.RevokeOtherUserTokensAsync(userId, currentRefreshToken, ct);
            var rotateResult = await _tokenService.RotateRefreshTokenAsync(currentRefreshToken, ipAddress, userAgent, ct);
            if (rotateResult.IsSuccess)
            {
                newAccessToken = rotateResult.Value.AccessToken;
                newRefreshToken = rotateResult.Value.RefreshToken;
                expiresInMinutes = rotateResult.Value.ExpiresInMinutes;
                expiresUtc = rotateResult.Value.ExpiresUtc;
                refreshTokenExpiresUtc = rotateResult.Value.RefreshTokenExpiresUtc;
            }
            else
            {
                await _tokenService.RevokeAllUserTokensAsync(userId, ct);
                var roles = await _userManager.GetRolesAsync(user);
                var generated = await _tokenService.GenerateTokensAsync(user.Id, user.Email ?? string.Empty, user.FullName, roles, ipAddress, userAgent, cancellationToken: ct);
                newAccessToken = generated.AccessToken;
                newRefreshToken = generated.RefreshToken;
                expiresInMinutes = generated.ExpiresInMinutes;
                expiresUtc = generated.ExpiresUtc;
                refreshTokenExpiresUtc = generated.RefreshTokenExpiresUtc;
            }
        }
        else
        {
            await _tokenService.RevokeAllUserTokensAsync(userId, ct);
            var roles = await _userManager.GetRolesAsync(user);
            var generated = await _tokenService.GenerateTokensAsync(user.Id, user.Email ?? string.Empty, user.FullName, roles, ipAddress, userAgent, cancellationToken: ct);
            newAccessToken = generated.AccessToken;
            newRefreshToken = generated.RefreshToken;
            expiresInMinutes = generated.ExpiresInMinutes;
            expiresUtc = generated.ExpiresUtc;
            refreshTokenExpiresUtc = generated.RefreshTokenExpiresUtc;
        }

        await _auditLogService.LogAsync(userId, user.Email, "LogoutOtherDevices", "ApplicationUser", userId.ToString(), $"Bütün digər cihazlardan çıxış: {user.Email}", cancellationToken: ct);
        return Result<ChangePasswordResultDto>.Success(new ChangePasswordResultDto(
            Success: true,
            AccessToken: newAccessToken,
            RefreshToken: newRefreshToken,
            ExpiresInMinutes: expiresInMinutes,
            ExpiresUtc: expiresUtc,
            RefreshTokenExpiresUtc: refreshTokenExpiresUtc));
    }

    public async Task<Result<PublicProfileDto>> GetPublicProfileAsync(
        Guid targetUserId, Guid? viewerUserId, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(targetUserId.ToString());
        if (user == null || user.IsDeleted || !user.IsActive)
            return Result<PublicProfileDto>.Failure(
                Error.NotFound("Account.UserNotFound", "İstifadəçi tapılmadı."));

        var isSelf = viewerUserId.HasValue && viewerUserId.Value == targetUserId;
        if (!isSelf && !user.IsProfilePublic)
            return Result<PublicProfileDto>.Failure(
                Error.Forbidden("Account.ProfilePrivate", "Bu istifadəçinin profili məxfidir."));

        var roles = await _userManager.GetRolesAsync(user);
        var avatarUrl = !string.IsNullOrWhiteSpace(user.AvatarPath)
            ? $"/media/avatars/{user.AvatarPath}"
            : user.ProfilePictureUrl;

        var showProgress = user.ShowProgressOnProfile;
        int? currentStreak = null;
        int? totalXp = null;
        int? completedLessonsCount = null;
        IReadOnlyList<UserBadgeDto>? badges = null;

        if (showProgress && _context != null)
        {
            var streak = await _context.UserStreaks
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.UserId == targetUserId && !s.IsDeleted, ct);
            currentStreak = streak?.CurrentStreak ?? 0;
            totalXp = streak?.TotalXp ?? 0;
            completedLessonsCount = await _context.LessonProgresses
                .CountAsync(p => p.StudentId == targetUserId && p.IsCompleted && !p.IsDeleted, ct);
            badges = await _context.UserBadges
                .AsNoTracking()
                .Where(b => b.UserId == targetUserId && !b.IsDeleted)
                .OrderByDescending(b => b.AwardedAtUtc)
                .Select(b => new UserBadgeDto(b.BadgeCode, b.BadgeName, b.Description, b.IconName, b.AwardedAtUtc))
                .ToListAsync(ct);
        }

        return Result<PublicProfileDto>.Success(new PublicProfileDto(
            Id: user.Id,
            FullName: user.FullName,
            Bio: user.Bio,
            AvatarUrl: avatarUrl,
            Roles: roles,
            IsPro: user.IsProActive,
            CreatedAtUtc: user.CreatedAtUtc,
            ShowProgress: showProgress,
            CurrentStreak: currentStreak,
            TotalXp: totalXp,
            CompletedLessonsCount: completedLessonsCount,
            Badges: badges));
    }

    public async Task<Result<AvatarUpdatedDto>> UploadAvatarAsync(
        Guid userId, Stream content, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted || !user.IsActive)
            return Result<AvatarUpdatedDto>.Failure(
                Error.NotFound("Account.UserNotFound", "İstifadəçi tapılmadı."));

        if (_avatarStorage == null)
            return Result<AvatarUpdatedDto>.Failure(
                Error.Failure("Account.AvatarStorageUnavailable", "Profil şəkli saxlama xidməti konfiqurasiya edilməyib."));

        var saveResult = await _avatarStorage.SaveAvatarAsync(content, ct);
        if (!saveResult.IsSuccess)
            return Result<AvatarUpdatedDto>.Failure(saveResult.Error!);

        var newFileName = saveResult.Value!;
        var oldFileName = user.AvatarPath;
        var avatarUrl = $"/media/avatars/{newFileName}";

        user.AvatarPath = newFileName;
        user.ProfilePictureUrl = avatarUrl;
        user.UpdatedAtUtc = DateTime.UtcNow;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            await _avatarStorage.DeleteAvatarAsync(newFileName, ct);
            var msg = string.Join("; ", updateResult.Errors.Select(e => e.Description));
            return Result<AvatarUpdatedDto>.Failure(Error.Validation("Account.AvatarUpdateFailed", msg));
        }

        if (!string.IsNullOrWhiteSpace(oldFileName) &&
            !string.Equals(oldFileName, newFileName, StringComparison.Ordinal))
        {
            await _avatarStorage.DeleteAvatarAsync(oldFileName, ct);
        }

        await _auditLogService.LogAsync(
            userId, user.Email, "AvatarUpdated", "ApplicationUser", userId.ToString(),
            $"Profil şəkli yeniləndi: {user.Email}", cancellationToken: ct);

        return Result<AvatarUpdatedDto>.Success(new AvatarUpdatedDto(avatarUrl));
    }

    public async Task<Result<bool>> DeleteAvatarAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted || !user.IsActive)
            return Result<bool>.Failure(
                Error.NotFound("Account.UserNotFound", "İstifadəçi tapılmadı."));

        var oldFileName = user.AvatarPath;
        user.AvatarPath = null;
        user.ProfilePictureUrl = null;
        user.UpdatedAtUtc = DateTime.UtcNow;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            var msg = string.Join("; ", updateResult.Errors.Select(e => e.Description));
            return Result<bool>.Failure(Error.Validation("Account.AvatarDeleteFailed", msg));
        }

        if (_avatarStorage != null && !string.IsNullOrWhiteSpace(oldFileName))
        {
            await _avatarStorage.DeleteAvatarAsync(oldFileName, ct);
        }

        await _auditLogService.LogAsync(
            userId, user.Email, "AvatarDeleted", "ApplicationUser", userId.ToString(),
            $"Profil şəkli silindi: {user.Email}", cancellationToken: ct);

        return Result<bool>.Success(true);
    }

    private static AccountProfileDto MapToDto(ApplicationUser user, IList<string> roles, bool hasPassword = true)
    {
        var avatarUrl = !string.IsNullOrWhiteSpace(user.AvatarPath)
            ? $"/media/avatars/{user.AvatarPath}"
            : user.ProfilePictureUrl;

        return new(
            Id: user.Id,
            Email: user.Email ?? string.Empty,
            FirstName: user.FirstName,
            LastName: user.LastName,
            FullName: user.FullName,
            PhoneNumber: user.PhoneNumber,
            Bio: user.Bio,
            ProfilePictureUrl: avatarUrl,
            PreferredLanguage: user.PreferredLanguage,
            ThemePreference: string.IsNullOrWhiteSpace(user.ThemePreference) ? "system" : user.ThemePreference,
            Roles: roles,
            IsActive: user.IsActive,
            IsPro: user.IsProActive,
            ProExpiresAtUtc: user.ProExpiresAtUtc,
            CreatedAtUtc: user.CreatedAtUtc,
            PendingEmail: user.PendingEmail,
            AvatarUrl: avatarUrl,
            NotifyAnnouncements: user.NotifyAnnouncements,
            NotifyGradesAndReviews: user.NotifyGradesAndReviews,
            DailyGoalMinutes: user.DailyGoalMinutes > 0 ? user.DailyGoalMinutes : 30,
            AutoPlayNextLesson: user.AutoPlayNextLesson,
            DefaultPlaybackSpeed: user.DefaultPlaybackSpeed > 0 ? user.DefaultPlaybackSpeed : 1.0m,
            IsProfilePublic: user.IsProfilePublic,
            ShowProgressOnProfile: user.ShowProgressOnProfile,
            IsPendingInstructorApproval: user.IsPendingInstructorApproval,
            HasPassword: hasPassword,
            AutoRenew: user.IsProActive && user.AutoRenew);
    }
}
