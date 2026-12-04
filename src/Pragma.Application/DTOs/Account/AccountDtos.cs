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
    string? AvatarUrl = null,
    bool NotifyAnnouncements = true,
    bool NotifyGradesAndReviews = true,
    int DailyGoalMinutes = 30,
    bool AutoPlayNextLesson = false,
    decimal DefaultPlaybackSpeed = 1.0m,
    bool IsProfilePublic = true,
    bool ShowProgressOnProfile = true,
    bool IsPendingInstructorApproval = false,
    bool HasPassword = true,
    bool AutoRenew = false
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

// POST /api/v1/account/set-password (Google / şifrəsiz hesablar üçün ilkin şifrə təyini)
public record SetInitialPasswordRequest(
    string NewPassword,
    string ConfirmNewPassword,
    string? CurrentRefreshToken = null
);

public record ChangePasswordResultDto(
    bool Success,
    string? AccessToken = null,
    string? RefreshToken = null,
    int? ExpiresInMinutes = null,
    DateTime? ExpiresUtc = null,
    DateTime? RefreshTokenExpiresUtc = null
);

public record PasswordSessionResponseDto(
    bool Success,
    string? AccessToken,
    int? ExpiresInMinutes,
    DateTime? ExpiresUtc,
    DateTime? RefreshTokenExpiresUtc)
{
    public static PasswordSessionResponseDto From(ChangePasswordResultDto result) => new(
        result.Success,
        result.AccessToken,
        result.ExpiresInMinutes,
        result.ExpiresUtc,
        result.RefreshTokenExpiresUtc);
}

// GET /api/v1/account/preferences
public record AccountPreferencesDto(
    string PreferredLanguage,
    string ThemePreference,
    bool NotifyAnnouncements,
    bool NotifyGradesAndReviews,
    int DailyGoalMinutes,
    bool AutoPlayNextLesson,
    decimal DefaultPlaybackSpeed,
    bool IsProfilePublic,
    bool ShowProgressOnProfile
);

// PUT /api/v1/account/preferences
public record UpdatePreferencesRequest(
    string? PreferredLanguage,
    string? ThemePreference,
    bool? NotifyAnnouncements = null,
    bool? NotifyGradesAndReviews = null,
    int? DailyGoalMinutes = null,
    bool? AutoPlayNextLesson = null,
    decimal? DefaultPlaybackSpeed = null,
    bool? IsProfilePublic = null,
    bool? ShowProgressOnProfile = null
);

// POST /api/v1/account/logout-other-devices
public record LogoutOtherDevicesRequest(
    string? CurrentRefreshToken = null
);

// GET /api/v1/account/users/{id}/public-profile
public record PublicProfileDto(
    Guid Id,
    string FullName,
    string? Bio,
    string? AvatarUrl,
    IEnumerable<string> Roles,
    bool IsPro,
    DateTime CreatedAtUtc,
    bool ShowProgress,
    int? CurrentStreak = null,
    int? TotalXp = null,
    int? CompletedLessonsCount = null,
    IReadOnlyList<Pragma.Application.DTOs.Gamification.UserBadgeDto>? Badges = null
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
