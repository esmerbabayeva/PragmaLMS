using Pragma.Application.DTOs.Auth;

namespace Pragma.Admin.Services;

public sealed record ApiLoginOutcome(
    AuthResponseDto? Auth,
    int StatusCode,
    string? ErrorCode = null,
    string? Message = null,
    int? RetryAfterSeconds = null,
    int? RemainingAttempts = null,
    string? RefreshToken = null)
{
    public bool IsSuccess => Auth != null;
    public bool IsLockedOut => StatusCode == 429 && RetryAfterSeconds > 0;
    public bool IsApiUnreachable => Auth == null && StatusCode == 503;

    public static ApiLoginOutcome Unreachable() => new(null, 503);
}
