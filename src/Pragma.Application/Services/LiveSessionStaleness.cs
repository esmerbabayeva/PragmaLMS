using Microsoft.EntityFrameworkCore;
using Pragma.Application.Contracts;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;

namespace Pragma.Application.Services;

public static class LiveSessionStaleness
{
    public const int HeartbeatTimeoutSeconds = 120;
    public const int NoHeartbeatGraceMinutes = 30;

    public static bool IsStale(LiveSession session, DateTime nowUtc) =>
        session.LastHeartbeatUtc.HasValue
            ? session.LastHeartbeatUtc.Value < nowUtc.AddSeconds(-HeartbeatTimeoutSeconds)
            : ExpectedEndUtc(session) < nowUtc;

    public static async Task MarkStaleAsEndedAsync(IAppDbContext context, Guid? cohortId, DateTime nowUtc, CancellationToken ct)
    {
        var heartbeatThreshold = nowUtc.AddSeconds(-HeartbeatTimeoutSeconds);
        var query = context.LiveSessions
            .Where(s => s.Status == LiveSessionStatus.Live && !s.IsDeleted)
            .Where(s => (s.LastHeartbeatUtc != null && s.LastHeartbeatUtc < heartbeatThreshold)
                || (s.LastHeartbeatUtc == null
                    && (s.StartedAtUtc ?? s.ScheduledStartUtc).AddMinutes(s.DurationMinutes + NoHeartbeatGraceMinutes) < nowUtc));

        if (cohortId.HasValue)
            query = query.Where(s => s.CohortId == cohortId.Value);

        var staleSessions = await query.ToListAsync(ct);
        if (staleSessions.Count == 0)
            return;

        foreach (var stale in staleSessions)
        {
            stale.Status = LiveSessionStatus.Ended;
            stale.EndedAtUtc = stale.LastHeartbeatUtc ?? ExpectedEndUtc(stale);
        }

        await context.SaveChangesAsync(ct);
    }

    private static DateTime ExpectedEndUtc(LiveSession session) =>
        (session.StartedAtUtc ?? session.ScheduledStartUtc).AddMinutes(session.DurationMinutes + NoHeartbeatGraceMinutes);
}
