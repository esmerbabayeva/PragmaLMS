namespace Pragma.Application.Contracts;

public record UserBasicInfoDto(
    Guid Id,
    string FullName,
    string Email,
    bool IsPro = false,
    string? AvatarUrl = null,
    string? PreferredLanguage = null
);

public record UserNotificationPreferencesDto(
    Guid UserId,
    bool NotifyAnnouncements,
    bool NotifyGradesAndReviews
);

public interface IUserLookupService
{
    Task<UserBasicInfoDto?> GetUserByIdAsync(Guid userId, CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, UserBasicInfoDto>> GetUsersByIdsAsync(IEnumerable<Guid> userIds, CancellationToken ct = default);
    Task<bool> IsPendingInstructorAsync(Guid userId, CancellationToken ct = default);
    Task<bool> IsActiveUserInAnyRoleAsync(Guid userId, IReadOnlyCollection<string> roleNames, CancellationToken ct = default);
    Task<IReadOnlySet<Guid>> GetUserIdsInRoleAsync(string roleName, CancellationToken ct = default);
    Task<UserNotificationPreferencesDto?> GetUserNotificationPreferencesAsync(Guid userId, CancellationToken ct = default)
        => Task.FromResult<UserNotificationPreferencesDto?>(null);
    Task<IReadOnlyDictionary<Guid, UserNotificationPreferencesDto>> GetUsersNotificationPreferencesAsync(IEnumerable<Guid> userIds, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyDictionary<Guid, UserNotificationPreferencesDto>>(new Dictionary<Guid, UserNotificationPreferencesDto>());
    Task<IReadOnlySet<Guid>> GetPublicProfileUserIdsAsync(IEnumerable<Guid> userIds, CancellationToken ct = default)
        => Task.FromResult<IReadOnlySet<Guid>>(userIds.ToHashSet());
}
