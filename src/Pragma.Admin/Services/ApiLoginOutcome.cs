using Pragma.Application.DTOs.Auth;

namespace Pragma.Admin.Services;

public sealed record ApiLoginOutcome(
    AuthResponseDto? Auth,
    int StatusCode,
    string? ErrorCode = null,
    string? Message = null,
    int? RetryAfterSeconds = null,
    int? RemainingAttempts = null)
{
    public bool IsSuccess => Auth != null;
    public bool IsLockedOut => StatusCode == 429 && RetryAfterSeconds > 0;
}
