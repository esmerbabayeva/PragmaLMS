namespace Pragma.Application.DTOs.Account;

// GET /api/v1/account/me
public record AccountProfileDto(
    Guid Id,
    string Email,
    string FirstName,
    string LastName,
    string FullName,
    string? PhoneNumber,
    string? Bio,
    string? ProfilePictureUrl,
    string? PreferredLanguage,
    string? ThemePreference,
    IEnumerable<string> Roles,
    bool IsActive,
    bool IsPro,
    DateTime? ProExpiresAtUtc,
    DateTime CreatedAtUtc,
    string? PendingEmail = null,
    string? AvatarUrl = null
);

public record AvatarUpdatedDto(string AvatarUrl);

// PUT /api/v1/account/profile
public record UpdateProfileRequest(
    string FirstName,
    string LastName,
    string? PhoneNumber,
    string? Bio
);

// PUT /api/v1/account/email  (e-poçt dəyişikliyi təsdiq linki ilə)
public record ChangeEmailRequest(
    string CurrentPassword,
    string NewEmail
);

public record EmailChangeInitiatedDto(
    bool ConfirmationSent,
    string Message,
    string PendingEmail,
    bool DevConsoleFallback = false
);

// POST /api/v1/account/confirm-email
public record ConfirmEmailChangeRequest(
    Guid UserId,
    string NewEmail,
    string Token
);

// PUT /api/v1/account/password
public record ChangePasswordRequest(
    string CurrentPassword,
    string NewPassword,
    string ConfirmNewPassword,
    string? CurrentRefreshToken = null
);

public record ChangePasswordResultDto(
    bool Success,
    string? AccessToken = null,
    string? RefreshToken = null,
    int? ExpiresInMinutes = null,
    DateTime? ExpiresUtc = null
);

// PUT /api/v1/account/preferences
public record UpdatePreferencesRequest(
    string? PreferredLanguage,
    string? ThemePreference
);

// POST /api/v1/account/logout-all
// (parametrsiz, claim-den userId alinir)

// Admin MVC profile
public record AdminProfileDto(
    Guid Id,
    string Email,
    string FirstName,
    string LastName,
    string FullName,
    string? PhoneNumber,
    string? Bio
);
