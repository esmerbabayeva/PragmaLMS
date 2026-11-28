namespace Pragma.Admin.Services;

// Admin profil oxuma
public record AdminAccountProfileDto(
    Guid Id,
    string Email,
    string FirstName,
    string LastName,
    string FullName,
    string? PhoneNumber,
    string? Bio,
    string? AvatarUrl = null
);

// Admin profil yeniləmə
public record AdminUpdateProfileRequest(
    string FirstName,
    string LastName,
    string? PhoneNumber,
    string? Bio
);

// Admin şifrə dəyişmə
public record AdminChangePasswordRequest(
    string CurrentPassword,
    string NewPassword,
    string ConfirmNewPassword,
    string? CurrentRefreshToken = null
);

public record AdminChangePasswordResponse(
    bool Success,
    string? AccessToken = null,
    string? RefreshToken = null,
    int? ExpiresInMinutes = null,
    DateTime? ExpiresUtc = null,
    string? ErrorMessage = null
);
