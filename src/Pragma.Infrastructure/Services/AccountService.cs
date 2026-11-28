using System.Net;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Account;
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

    public AccountService(
        UserManager<ApplicationUser> userManager,
        ITokenService tokenService,
        IAuditLogService auditLogService,
        IEmailSender emailSender,
        ICertificatePublicSettings publicSettings,
        IConfiguration configuration,
        ILogger<AccountService> logger)
    {
        _userManager = userManager;
        _tokenService = tokenService;
        _auditLogService = auditLogService;
        _emailSender = emailSender;
        _publicSettings = publicSettings;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<Result<AccountProfileDto>> GetProfileAsync(
        Guid userId, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted || !user.IsActive)
            return Result<AccountProfileDto>.Failure(
                Error.NotFound("Account.UserNotFound", "İstifadəçi tapılmadı."));

        return Result<AccountProfileDto>.Success(MapToDto(user, await _userManager.GetRolesAsync(user)));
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
        return Result<AccountProfileDto>.Success(MapToDto(user, roles));
    }

    public async Task<Result<EmailChangeInitiatedDto>> ChangeEmailAsync(
        Guid userId, ChangeEmailRequest request, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted || !user.IsActive)
            return Result<EmailChangeInitiatedDto>.Failure(
                Error.NotFound("Account.UserNotFound", "İstifadəçi tapılmadı."));

        if (user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow)
            return Result<EmailChangeInitiatedDto>.Failure(
                Error.Forbidden("Auth.LockedOut", "Hesab təhlükəsizlik səbəbilə müvəqqəti kilidlənib."));

        if (!await _userManager.HasPasswordAsync(user))
            return Result<EmailChangeInitiatedDto>.Failure(
                Error.Validation("Account.NoPasswordSet", "Bu hesab üçün şifrə təyin edilməyib."));

        var passwordCheck = await _userManager.CheckPasswordAsync(user, request.CurrentPassword);
        if (!passwordCheck)
        {
            if (user.LockoutEnabled)
                await _userManager.AccessFailedAsync(user);

            return Result<EmailChangeInitiatedDto>.Failure(
                Error.Validation("Account.WrongCurrentPassword", "Cari şifrə yanlışdır."));
        }

        if (user.LockoutEnabled && user.AccessFailedCount > 0)
            await _userManager.ResetAccessFailedCountAsync(user);

        var cleanNewEmail = request.NewEmail.Trim().ToLowerInvariant();
        var normalizedNew = cleanNewEmail.ToUpperInvariant();
        if (user.NormalizedEmail == normalizedNew)
            return Result<EmailChangeInitiatedDto>.Failure(
                Error.Validation("Account.EmailSameAsCurrent", "Yeni e-poçt cari ilə eynidir."));

        var existing = await _userManager.FindByEmailAsync(cleanNewEmail);
        if (existing != null && existing.Id != userId)
            return Result<EmailChangeInitiatedDto>.Failure(
                Error.Conflict("Account.EmailTaken", "Bu e-poçt artıq istifadə olunur."));

        var rawToken = await _userManager.GenerateChangeEmailTokenAsync(user, cleanNewEmail);
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(rawToken));

        var baseUrl = (_publicSettings.GetPublicBaseUrl()
            ?? _configuration["App:PublicBaseUrl"]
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
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to dispatch email change confirmation to {Email}", cleanNewEmail);
            return Result<EmailChangeInitiatedDto>.Failure(
                Error.Failure("Account.EmailDispatchFailed", "Təsdiq e-poçtu göndərilə bilmədi."));
        }

        await _auditLogService.LogAsync(userId, user.Email, "EmailChangeRequested", "ApplicationUser", userId.ToString(), $"E-poçt dəyişikliyi təsdiq linki göndərildi: {cleanNewEmail}", cancellationToken: ct);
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

        user.UpdatedAtUtc = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);
        await _userManager.UpdateSecurityStampAsync(user);
        await _tokenService.RevokeAllUserTokensAsync(userId, ct);

        await _auditLogService.LogAsync(userId, cleanNewEmail, "EmailChanged", "ApplicationUser", userId.ToString(), $"E-poçt dəyişdirildi: {oldEmail} → {cleanNewEmail}", cancellationToken: ct);
        return Result<bool>.Success(true);
    }

    public async Task<Result<bool>> ChangePasswordAsync(
        Guid userId, ChangePasswordRequest request, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted || !user.IsActive)
            return Result<bool>.Failure(
                Error.NotFound("Account.UserNotFound", "İstifadəçi tapılmadı."));

        if (user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow)
            return Result<bool>.Failure(
                Error.Forbidden("Auth.LockedOut", "Hesab təhlükəsizlik səbəbilə müvəqqəti kilidlənib."));

        if (!await _userManager.HasPasswordAsync(user))
            return Result<bool>.Failure(
                Error.Validation("Account.NoPasswordSet", "Bu hesab üçün şifrə təyin edilməyib."));

        // Cari şifrə yoxlanışı
        var passwordCheck = await _userManager.CheckPasswordAsync(user, request.CurrentPassword);
        if (!passwordCheck)
        {
            if (user.LockoutEnabled)
                await _userManager.AccessFailedAsync(user);

            return Result<bool>.Failure(
                Error.Validation("Account.WrongCurrentPassword", "Cari şifrə yanlışdır."));
        }

        if (user.LockoutEnabled && user.AccessFailedCount > 0)
            await _userManager.ResetAccessFailedCountAsync(user);

        var changeResult = await _userManager.ChangePasswordAsync(
            user, request.CurrentPassword, request.NewPassword);

        if (!changeResult.Succeeded)
        {
            var errors = string.Join(", ", changeResult.Errors.Select(e => e.Description));
            return Result<bool>.Failure(
                Error.Validation("Account.PasswordChangeFailed", $"Şifrə dəyişdirilə bilmədi: {errors}"));
        }

        // SecurityStamp yenilə → bütün köhnə refresh tokenləri ləğv et
        await _userManager.UpdateSecurityStampAsync(user);
        await _tokenService.RevokeAllUserTokensAsync(userId, ct);

        await _auditLogService.LogAsync(userId, user.Email, "PasswordChanged", "ApplicationUser", userId.ToString(), $"Şifrə dəyişdirildi: {user.Email}", cancellationToken: ct);
        return Result<bool>.Success(true);
    }

    public async Task<Result<bool>> UpdatePreferencesAsync(
        Guid userId, UpdatePreferencesRequest request, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted || !user.IsActive)
            return Result<bool>.Failure(
                Error.NotFound("Account.UserNotFound", "İstifadəçi tapılmadı."));

        if (request.PreferredLanguage != null)
            user.PreferredLanguage = request.PreferredLanguage;

        if (request.ThemePreference != null)
            user.ThemePreference = request.ThemePreference;

        user.UpdatedAtUtc = DateTime.UtcNow;

        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            var errors = string.Join(", ", result.Errors.Select(e => e.Description));
            return Result<bool>.Failure(
                Error.Failure("Account.PreferencesFailed", $"Üstünlüklər yenilənə bilmədi: {errors}"));
        }

        return Result<bool>.Success(true);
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

    private static AccountProfileDto MapToDto(ApplicationUser user, IList<string> roles)
        => new(
            Id: user.Id,
            Email: user.Email ?? string.Empty,
            FirstName: user.FirstName,
            LastName: user.LastName,
            FullName: user.FullName,
            PhoneNumber: user.PhoneNumber,
            Bio: user.Bio,
            ProfilePictureUrl: user.ProfilePictureUrl,
            PreferredLanguage: user.PreferredLanguage,
            ThemePreference: user.ThemePreference,
            Roles: roles,
            IsActive: user.IsActive,
            IsPro: user.IsProActive,
            ProExpiresAtUtc: user.ProExpiresAtUtc,
            CreatedAtUtc: user.CreatedAtUtc);
}
