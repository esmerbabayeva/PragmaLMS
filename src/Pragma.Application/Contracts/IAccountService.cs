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

    Task<Result<EmailChangeInitiatedDto>> ResendEmailChangeAsync(
        Guid userId,
        CancellationToken ct = default);

    Task<Result<bool>> CancelEmailChangeAsync(
        Guid userId,
        CancellationToken ct = default);

    Task<Result<bool>> ConfirmEmailChangeAsync(
        Guid userId,
        string newEmail,
        string token,
        CancellationToken ct = default);

    Task<Result<ChangePasswordResultDto>> ChangePasswordAsync(
        Guid userId,
        ChangePasswordRequest request,
        string? currentRefreshToken = null,
        string? ipAddress = null,
        string? userAgent = null,
        CancellationToken ct = default);

    Task<Result<ChangePasswordResultDto>> SetInitialPasswordAsync(
        Guid userId,
        SetInitialPasswordRequest request,
        string? currentRefreshToken = null,
        string? ipAddress = null,
        string? userAgent = null,
        CancellationToken ct = default);

    Task<Result<AccountPreferencesDto>> GetPreferencesAsync(
        Guid userId,
        CancellationToken ct = default);

    Task<Result<bool>> UpdatePreferencesAsync(
        Guid userId,
        UpdatePreferencesRequest request,
        CancellationToken ct = default);

    Task<Result<bool>> LogoutAllDevicesAsync(
        Guid userId,
        CancellationToken ct = default);

    Task<Result<ChangePasswordResultDto>> LogoutOtherDevicesAsync(
        Guid userId,
        string? currentRefreshToken = null,
        string? ipAddress = null,
        string? userAgent = null,
        CancellationToken ct = default);

    Task<Result<PublicProfileDto>> GetPublicProfileAsync(
        Guid targetUserId,
        Guid? viewerUserId,
        CancellationToken ct = default);

    Task<Result<AvatarUpdatedDto>> UploadAvatarAsync(
        Guid userId,
        Stream content,
        CancellationToken ct = default);

    Task<Result<bool>> DeleteAvatarAsync(
        Guid userId,
        CancellationToken ct = default);
}
