using Pragma.Application.Common;
using Pragma.Application.DTOs.Account;

namespace Pragma.Application.Contracts;

public interface IAccountService
{
    Task<Result<AccountProfileDto>> GetProfileAsync(
        Guid userId,
        CancellationToken ct = default);

    Task<Result<AccountProfileDto>> UpdateProfileAsync(
        Guid userId,
        UpdateProfileRequest request,
        CancellationToken ct = default);

    Task<Result<EmailChangeInitiatedDto>> ChangeEmailAsync(
        Guid userId,
        ChangeEmailRequest request,
        CancellationToken ct = default);

    Task<Result<bool>> ConfirmEmailChangeAsync(
        Guid userId,
        string newEmail,
        string token,
        CancellationToken ct = default);

    Task<Result<bool>> ChangePasswordAsync(
        Guid userId,
        ChangePasswordRequest request,
        CancellationToken ct = default);

    Task<Result<bool>> UpdatePreferencesAsync(
        Guid userId,
        UpdatePreferencesRequest request,
        CancellationToken ct = default);

    Task<Result<bool>> LogoutAllDevicesAsync(
        Guid userId,
        CancellationToken ct = default);
}
