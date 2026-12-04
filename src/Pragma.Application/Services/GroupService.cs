using Microsoft.EntityFrameworkCore;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Groups;
using Pragma.Application.DTOs.LiveSession;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;

namespace Pragma.Application.Services;

public class GroupService : IGroupService
{
    private readonly IAppDbContext _context;
    private readonly IUserLookupService? _userLookupService;

    public GroupService(IAppDbContext context, IUserLookupService? userLookupService = null)
    {
        _context = context;
        _userLookupService = userLookupService;
    }

    public async Task<Result<IReadOnlyList<GroupCardDto>>> GetMyGroupsAsync(
        Guid currentUserId,
        bool isAdmin,
        bool isTeacher,
        bool isInstructor,
        CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        await MarkStaleLiveSessionsAsEndedAsync(null, now, ct);

        var query = _context.Cohorts
            .AsNoTracking()
            .Include(c => c.Course)
            .Include(c => c.Enrollments)
            .Include(c => c.LiveSessions)
            .Where(c => !c.IsDeleted);

        if (!isAdmin)
        {
            if (isTeacher || isInstructor)
            {
                var hostsAsInstructor = isInstructor && !await CohortHostAccess.IsPendingAsync(_userLookupService, currentUserId, ct);
                query = query.Where(c => c.TeacherId == currentUserId
                    || (hostsAsInstructor && c.Course != null && c.Course.InstructorId == currentUserId));
            }
            else
            {
                query = query.Where(c => c.Enrollments.Any(e =>
                    e.StudentId == currentUserId
                    && e.Status != CohortEnrollmentStatus.Dropped
                    && !e.IsDeleted));
            }
        }

        var cohorts = await query
            .OrderByDescending(c => c.CreatedAtUtc)
            .ToListAsync(ct);

        var teacherIds = cohorts.Select(c => c.TeacherId).Distinct().ToList();
        var teacherMap = _userLookupService != null && teacherIds.Count > 0
            ? await _userLookupService.GetUsersByIdsAsync(teacherIds, ct)
            : new Dictionary<Guid, UserBasicInfoDto>();

        var result = cohorts.Select(c =>
        {
            var teacher = teacherMap.GetValueOrDefault(c.TeacherId);
            var activeStudents = c.Enrollments.Count(e => !e.IsDeleted && e.Status != CohortEnrollmentStatus.Dropped);
            var liveSession = c.LiveSessions.FirstOrDefault(s => !s.IsDeleted && LiveSessionService.ResolveEffectiveStatus(s, now) == LiveSessionStatus.Live);
            var nextScheduled = c.LiveSessions
                .Where(s => !s.IsDeleted && LiveSessionService.ResolveEffectiveStatus(s, now) == LiveSessionStatus.Scheduled && s.ScheduledStartUtc >= now)
                .OrderBy(s => s.ScheduledStartUtc)
                .FirstOrDefault();

            return new GroupCardDto(
                CohortId: c.Id,
                Name: c.Name,
                CourseName: c.Course?.Title ?? string.Empty,
                TeacherName: teacher?.FullName ?? string.Empty,
                TeacherAvatarUrl: teacher?.AvatarUrl,
                StudentCount: activeStudents,
                IsLive: liveSession != null,
                LiveSessionId: liveSession?.Id,
                NextSession: nextScheduled != null
                    ? new NextLiveSessionSummaryDto(nextScheduled.Id, nextScheduled.Title, nextScheduled.ScheduledStartUtc)
                    : null,
                ColorSeed: ComputeColorSeed(c.Id)
            );
        }).ToList();

        return Result<IReadOnlyList<GroupCardDto>>.Success(result);
    }

    public async Task<Result<GroupDetailDto>> GetGroupDetailAsync(
        Guid cohortId,
        Guid currentUserId,
        bool isAdmin,
        bool isInstructor = false,
        CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        await MarkStaleLiveSessionsAsEndedAsync(cohortId, now, ct);

        var cohort = await _context.Cohorts
            .AsNoTracking()
            .Include(c => c.Course)
            .Include(c => c.Enrollments)
            .Include(c => c.LiveSessions)
            .FirstOrDefaultAsync(c => c.Id == cohortId && !c.IsDeleted, ct);

        if (cohort == null)
            return Result<GroupDetailDto>.Failure(Error.NotFound("Kohort tapılmadı."));

        var isTeacher = await CohortHostAccess.CanHostAsync(_context, _userLookupService, cohort, currentUserId, isInstructor, ct);
        var isEnrolled = !isAdmin && !isTeacher && cohort.Enrollments.Any(e =>
            e.StudentId == currentUserId
            && e.Status != CohortEnrollmentStatus.Dropped
            && !e.IsDeleted);

        if (!isAdmin && !isTeacher && !isEnrolled)
        {
            if (isInstructor && await CohortHostAccess.IsPendingAsync(_userLookupService, currentUserId, ct))
                return Result<GroupDetailDto>.Failure(CohortHostAccess.PendingInstructorError());
            return Result<GroupDetailDto>.Failure(Error.Forbidden("Group.AccessDenied", "Bu qrupun məlumatlarını görmək icazəniz yoxdur."));
        }

        var activeEnrollments = cohort.Enrollments
            .Where(e => !e.IsDeleted && e.Status != CohortEnrollmentStatus.Dropped)
            .ToList();

        var userIds = activeEnrollments.Select(e => e.StudentId).Append(cohort.TeacherId).Distinct().ToList();
        var userMap = _userLookupService != null && userIds.Count > 0
            ? await _userLookupService.GetUsersByIdsAsync(userIds, ct)
            : new Dictionary<Guid, UserBasicInfoDto>();

        var teacher = userMap.GetValueOrDefault(cohort.TeacherId);
        var participants = new List<GroupParticipantDto>();
        if (teacher != null)
        {
            participants.Add(new GroupParticipantDto(teacher.Id, teacher.FullName, teacher.AvatarUrl, "Teacher"));
        }
        foreach (var enrollment in activeEnrollments)
        {
            if (enrollment.StudentId == cohort.TeacherId) continue;
            var student = userMap.GetValueOrDefault(enrollment.StudentId);
            participants.Add(new GroupParticipantDto(
                enrollment.StudentId,
                student?.FullName ?? string.Empty,
                student?.AvatarUrl,
                "Student"
            ));
        }

        var isOwner = isAdmin || isTeacher;
        var sessions = cohort.LiveSessions.Where(s => !s.IsDeleted).ToList();
        var activeLive = sessions.FirstOrDefault(s => LiveSessionService.ResolveEffectiveStatus(s, now) == LiveSessionStatus.Live);

        var liveStatus = new CohortLiveStatusDto(
            IsLive: activeLive != null,
            SessionId: activeLive?.Id,
            StartedAtUtc: activeLive?.StartedAtUtc,
            TeacherName: teacher?.FullName
        );

        var upcomingSessions = sessions
            .Where(s => LiveSessionService.ResolveEffectiveStatus(s, now) == LiveSessionStatus.Scheduled)
            .OrderBy(s => s.ScheduledStartUtc)
            .Select(s => MapSession(s, cohort.Name, isOwner, now))
            .ToList();

        var pastSessions = sessions
            .Where(s => LiveSessionService.ResolveEffectiveStatus(s, now) == LiveSessionStatus.Ended)
            .OrderByDescending(s => s.EndedAtUtc ?? s.ScheduledStartUtc)
            .Take(10)
            .Select(s => MapSession(s, cohort.Name, isOwner, now))
            .ToList();

        return Result<GroupDetailDto>.Success(new GroupDetailDto(
            CohortId: cohort.Id,
            Name: cohort.Name,
            CourseName: cohort.Course?.Title ?? string.Empty,
            TeacherName: teacher?.FullName ?? string.Empty,
            TeacherAvatarUrl: teacher?.AvatarUrl,
            StudentCount: activeEnrollments.Count,
            ColorSeed: ComputeColorSeed(cohort.Id),
            Status: cohort.Status,
            StartDate: cohort.StartDate,
            EndDate: cohort.EndDate,
            LiveStatus: liveStatus,
            Participants: participants,
            UpcomingSessions: upcomingSessions,
            PastSessions: pastSessions,
            CanHost: isTeacher
        ));
    }

    private static LiveSessionDetailDto MapSession(LiveSession s, string cohortName, bool isOwner, DateTime now)
    {
        var effectiveStatus = LiveSessionService.ResolveEffectiveStatus(s, now);
        var isJoinable = effectiveStatus != LiveSessionStatus.Cancelled
            && effectiveStatus != LiveSessionStatus.Ended
            && (isOwner || effectiveStatus == LiveSessionStatus.Live);
        var hasRecording = !string.IsNullOrWhiteSpace(s.RecordingId) || !string.IsNullOrWhiteSpace(s.RecordingUrl);

        return new LiveSessionDetailDto(
            s.Id,
            s.CohortId,
            cohortName,
            s.Title,
            s.ScheduledStartUtc,
            s.DurationMinutes,
            effectiveStatus,
            s.RoomName,
            (isOwner || isJoinable) ? s.MeetingUrl : null,
            s.RecordingId,
            s.RecordingUrl,
            isJoinable,
            hasRecording,
            s.CreatedAtUtc
        );
    }

    private async Task MarkStaleLiveSessionsAsEndedAsync(Guid? cohortId, DateTime nowUtc, CancellationToken ct)
    {
        var staleThreshold = nowUtc.AddSeconds(-120);
        var query = _context.LiveSessions
            .Where(s => s.Status == LiveSessionStatus.Live
                && !s.IsDeleted
                && s.LastHeartbeatUtc.HasValue
                && s.LastHeartbeatUtc.Value < staleThreshold);

        if (cohortId.HasValue)
        {
            query = query.Where(s => s.CohortId == cohortId.Value);
        }

        var staleSessions = await query.ToListAsync(ct);
        if (staleSessions.Count == 0)
            return;

        foreach (var stale in staleSessions)
        {
            stale.Status = LiveSessionStatus.Ended;
            stale.EndedAtUtc = stale.LastHeartbeatUtc;
        }

        await _context.SaveChangesAsync(ct);
    }

    private static int ComputeColorSeed(Guid cohortId)
    {
        return BitConverter.ToInt32(cohortId.ToByteArray(), 0) & 0x7FFFFFFF;
    }
}
