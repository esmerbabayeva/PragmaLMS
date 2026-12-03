using Microsoft.EntityFrameworkCore;
using Pragma.Application.Contracts;
using Pragma.Infrastructure.Persistence;

namespace Pragma.Infrastructure.Services;

public class UserLookupService : IUserLookupService
{
    private const string AvatarUrlPrefix = "/media/avatars/";

    private readonly AppDbContext _context;

    public UserLookupService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<UserBasicInfoDto?> GetUserByIdAsync(Guid userId, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var user = await _context.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new UserBasicInfoDto(
                u.Id,
                u.FullName,
                u.Email ?? string.Empty,
                u.IsPro && (u.ProExpiresAtUtc == null || u.ProExpiresAtUtc > now),
                u.AvatarPath == null ? null : AvatarUrlPrefix + u.AvatarPath,
                u.PreferredLanguage))
            .FirstOrDefaultAsync(ct);

        return user;
    }

    public Task<bool> IsPendingInstructorAsync(Guid userId, CancellationToken ct = default) =>
        _context.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.IsPendingInstructorApproval, ct);

    public Task<bool> IsActiveUserInAnyRoleAsync(Guid userId, IReadOnlyCollection<string> roleNames, CancellationToken ct = default)
    {
        var normalizedRoles = roleNames.Select(r => r.ToUpperInvariant()).ToList();
        return _context.Users
            .AsNoTracking()
            .Where(u => u.Id == userId && u.IsActive && !u.IsDeleted)
            .AnyAsync(u => _context.UserRoles.Any(ur => ur.UserId == u.Id &&
                _context.Roles.Any(r => r.Id == ur.RoleId && normalizedRoles.Contains(r.NormalizedName!))), ct);
    }

    public async Task<IReadOnlyDictionary<Guid, UserBasicInfoDto>> GetUsersByIdsAsync(IEnumerable<Guid> userIds, CancellationToken ct = default)
    {
        var idList = userIds.Distinct().ToList();
        if (idList.Count == 0)
            return new Dictionary<Guid, UserBasicInfoDto>();

        var now = DateTime.UtcNow;
        var users = await _context.Users
            .AsNoTracking()
            .Where(u => idList.Contains(u.Id))
            .Select(u => new UserBasicInfoDto(
                u.Id,
                u.FullName,
                u.Email ?? string.Empty,
                u.IsPro && (u.ProExpiresAtUtc == null || u.ProExpiresAtUtc > now),
                u.AvatarPath == null ? null : AvatarUrlPrefix + u.AvatarPath,
                u.PreferredLanguage))
            .ToDictionaryAsync(u => u.Id, u => u, ct);

        return users;
    }

    public async Task<IReadOnlySet<Guid>> GetUserIdsInRoleAsync(string roleName, CancellationToken ct = default)
    {
        var normalizedRole = roleName.ToUpperInvariant();
        var role = await _context.Roles
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.NormalizedName == normalizedRole, ct);

        if (role == null)
            return new HashSet<Guid>();

        var userIds = await _context.UserRoles
            .AsNoTracking()
            .Where(ur => ur.RoleId == role.Id)
            .Select(ur => ur.UserId)
            .ToListAsync(ct);

        return userIds.ToHashSet();
    }

    public async Task<UserNotificationPreferencesDto?> GetUserNotificationPreferencesAsync(Guid userId, CancellationToken ct = default)
    {
        return await _context.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new UserNotificationPreferencesDto(u.Id, u.NotifyAnnouncements, u.NotifyGradesAndReviews))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyDictionary<Guid, UserNotificationPreferencesDto>> GetUsersNotificationPreferencesAsync(
        IEnumerable<Guid> userIds, CancellationToken ct = default)
    {
        var idList = userIds.Distinct().ToList();
        if (idList.Count == 0)
            return new Dictionary<Guid, UserNotificationPreferencesDto>();

        return await _context.Users
            .AsNoTracking()
            .Where(u => idList.Contains(u.Id))
            .Select(u => new UserNotificationPreferencesDto(u.Id, u.NotifyAnnouncements, u.NotifyGradesAndReviews))
            .ToDictionaryAsync(p => p.UserId, p => p, ct);
    }

    public async Task<IReadOnlySet<Guid>> GetPublicProfileUserIdsAsync(
        IEnumerable<Guid> userIds, CancellationToken ct = default)
    {
        var idList = userIds.Distinct().ToList();
        if (idList.Count == 0)
            return new HashSet<Guid>();

        var publicIds = await _context.Users
            .AsNoTracking()
            .Where(u => idList.Contains(u.Id) && u.IsProfilePublic && !u.IsDeleted && u.IsActive)
            .Select(u => u.Id)
            .ToListAsync(ct);

        return publicIds.ToHashSet();
    }
}
