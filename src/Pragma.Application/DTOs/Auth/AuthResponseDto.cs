namespace Pragma.Application.DTOs.Auth;

public record UserDto(
    Guid Id,
    string Email,
    string FirstName,
    string LastName,
    string FullName,
    string? ProfilePictureUrl,
    IEnumerable<string> Roles,
    bool IsPro = false,
    bool IsPendingInstructorApproval = false,
    DateTime? ProExpiresAtUtc = null,
    bool AutoRenew = false
);

public record AuthResponseDto(
    string AccessToken,
    int ExpiresInMinutes,
    UserDto User,
    DateTime? ExpiresUtc = null,
    DateTime? RefreshTokenExpiresUtc = null
)
{
    public static AuthResponseDto From(TokenResultDto tokens) => new(
        tokens.AccessToken,
        tokens.ExpiresInMinutes,
        tokens.User,
        tokens.ExpiresUtc,
        tokens.RefreshTokenExpiresUtc);
}
