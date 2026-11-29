using Microsoft.EntityFrameworkCore;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Domain.Entities;
using Pragma.Infrastructure.Persistence;

namespace Pragma.Infrastructure.Services;

public class AuditLogService : IAuditLogService
{
    private readonly AppDbContext _context;

    public AuditLogService(AppDbContext context)
    {
        _context = context;
    }

    public async Task LogAsync(
        Guid? userId,
        string? userEmail,
        string action,
        string entityName,
        string entityId,
        string details,
        string? ipAddress = null,
        CancellationToken cancellationToken = default)
    {
        var log = new AuditLog
        {
            UserId = userId,
            UserEmail = userEmail,
            Action = action,
            EntityName = entityName,
            EntityId = entityId,
            Details = details,
            IpAddress = ipAddress
        };

        _context.AuditLogs.Add(log);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<PagedResult<AuditLogDto>> GetAuditLogsAsync(
        int pageNumber = 1,
        int pageSize = 20,
        string? actionFilter = null,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        string? userFilter = null,
        CancellationToken cancellationToken = default)
    {
        var query = _context.AuditLogs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(actionFilter))
        {
            var actionTerm = actionFilter.Trim().ToLower();
            query = query.Where(a => a.Action.ToLower().Contains(actionTerm));
        }

        if (fromUtc.HasValue)
        {
            query = query.Where(a => a.CreatedAtUtc >= fromUtc.Value);
        }

        if (toUtc.HasValue)
        {
            query = query.Where(a => a.CreatedAtUtc <= toUtc.Value);
        }

        if (!string.IsNullOrWhiteSpace(userFilter))
        {
            var trimmedUser = userFilter.Trim();
            var lowerUser = trimmedUser.ToLower();
            if (Guid.TryParse(trimmedUser, out var parsedUserId))
            {
                query = query.Where(a =>
                    a.UserId == parsedUserId ||
                    (a.UserEmail != null && a.UserEmail.ToLower().Contains(lowerUser)));
            }
            else
            {
                query = query.Where(a =>
                    a.UserEmail != null && a.UserEmail.ToLower().Contains(lowerUser));
            }
        }

        var totalCount = await query.CountAsync(cancellationToken);

        pageNumber = Math.Max(1, pageNumber);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var items = await query
            .OrderByDescending(a => a.CreatedAtUtc)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AuditLogDto(
                a.Id,
                a.UserId,
                a.UserEmail,
                a.Action,
                a.EntityName,
                a.EntityId,
                a.Details,
                a.CreatedAtUtc,
                a.IpAddress
            ))
            .ToListAsync(cancellationToken);

        return new PagedResult<AuditLogDto>(items, totalCount, pageNumber, pageSize);
    }
}
