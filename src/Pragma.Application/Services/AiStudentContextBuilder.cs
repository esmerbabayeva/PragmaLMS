using Microsoft.EntityFrameworkCore;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.AiMentor;
using Pragma.Domain.Enums;

namespace Pragma.Application.Services;

public class AiStudentContextBuilder : IAiStudentContextBuilder
{
    private const int MaxCohorts = 5;

    private readonly IAppDbContext _context;
    private readonly IAcademicGradeService _gradeService;
    private readonly IUserLookupService? _userLookup;

    public AiStudentContextBuilder(IAppDbContext context, IAcademicGradeService gradeService, IUserLookupService? userLookup = null)
    {
        _context = context;
        _gradeService = gradeService;
        _userLookup = userLookup;
    }

    public async Task<AiStudentContext> BuildAsync(Guid studentId, CancellationToken ct = default)
    {
        var cohorts = await _context.CohortEnrollments
            .AsNoTracking()
            .Where(e => e.StudentId == studentId && !e.IsDeleted && !e.Cohort!.IsDeleted && e.Cohort.Status != CohortStatus.Cancelled)
            .OrderByDescending(e => e.Cohort!.StartDate)
            .Take(MaxCohorts)
            .Select(e => new
            {
                e.CohortId,
                e.Status,
                e.Cohort!.Name,
                CourseTitle = e.Cohort.Course!.Title,
                CohortStatus = e.Cohort.Status,
                e.Cohort.MaxAbsenceLimit,
                e.Cohort.LateToAbsenceRatio,
                e.Cohort.QuizWeight,
                e.Cohort.MiniProjectWeight,
                e.Cohort.FinalWeight
            })
            .ToListAsync(ct);

        if (cohorts.Count == 0)
            return AiStudentContext.Empty;

        var cohortIds = cohorts.Select(c => c.CohortId).ToList();
        var schedules = await LoadSchedulesAsync(cohortIds, ct);
        var attendance = await LoadAttendanceAsync(studentId, cohortIds, ct);
        var nextSessions = await LoadNextLiveSessionsAsync(cohortIds, ct);

        var snapshots = new List<AiCohortSnapshot>(cohorts.Count);
        foreach (var c in cohorts)
        {
            attendance.TryGetValue(c.CohortId, out var counts);
            counts ??= new Dictionary<AttendanceStatus, int>();
            var absent = counts.GetValueOrDefault(AttendanceStatus.Absent);
            var late = counts.GetValueOrDefault(AttendanceStatus.Late);
            var ratio = c.LateToAbsenceRatio > 0 ? c.LateToAbsenceRatio : 3;

            var grade = await _gradeService.CalculateStudentGradeAsync(c.CohortId, studentId, ct);
            var g = grade.IsSuccess ? grade.Value : null;

            snapshots.Add(new AiCohortSnapshot(
                c.Name,
                c.CourseTitle,
                c.CohortStatus,
                c.Status,
                schedules.TryGetValue(c.CohortId, out var slots) ? slots : [],
                absent,
                late,
                counts.GetValueOrDefault(AttendanceStatus.Excused),
                absent + late / ratio,
                c.MaxAbsenceLimit,
                ratio,
                c.QuizWeight,
                c.MiniProjectWeight,
                c.FinalWeight,
                g?.QuizAverage,
                g?.MiniProjectScore,
                g?.FinalScore,
                g?.OfficialScore,
                g?.IsProvisional ?? true,
                nextSessions.TryGetValue(c.CohortId, out var next) ? next : null));
        }

        var user = _userLookup == null ? null : await _userLookup.GetUserByIdAsync(studentId, ct);
        return new AiStudentContext(user?.FullName, snapshots);
    }

    private async Task<Dictionary<Guid, IReadOnlyList<AiScheduleSlot>>> LoadSchedulesAsync(List<Guid> cohortIds, CancellationToken ct)
    {
        var rows = await _context.CohortSchedules
            .AsNoTracking()
            .Where(s => cohortIds.Contains(s.CohortId) && !s.IsDeleted)
            .Select(s => new { s.CohortId, s.DayOfWeek, s.StartTime, s.EndTime })
            .ToListAsync(ct);

        return rows
            .GroupBy(r => r.CohortId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<AiScheduleSlot>)g.OrderBy(r => ((int)r.DayOfWeek + 6) % 7).ThenBy(r => r.StartTime)
                    .Select(r => new AiScheduleSlot(r.DayOfWeek, r.StartTime, r.EndTime)).ToList());
    }

    private async Task<Dictionary<Guid, Dictionary<AttendanceStatus, int>>> LoadAttendanceAsync(Guid studentId, List<Guid> cohortIds, CancellationToken ct)
    {
        var rows = await _context.AttendanceRecords
            .AsNoTracking()
            .Where(a => a.StudentId == studentId && cohortIds.Contains(a.CohortId) && !a.IsDeleted)
            .GroupBy(a => new { a.CohortId, a.Status })
            .Select(g => new { g.Key.CohortId, g.Key.Status, Count = g.Count() })
            .ToListAsync(ct);

        return rows
            .GroupBy(r => r.CohortId)
            .ToDictionary(g => g.Key, g => g.ToDictionary(r => r.Status, r => r.Count));
    }

    private async Task<Dictionary<Guid, DateTime>> LoadNextLiveSessionsAsync(List<Guid> cohortIds, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var rows = await _context.LiveSessions
            .AsNoTracking()
            .Where(s => cohortIds.Contains(s.CohortId) && !s.IsDeleted && s.Status == LiveSessionStatus.Scheduled && s.ScheduledStartUtc >= now)
            .GroupBy(s => s.CohortId)
            .Select(g => new { CohortId = g.Key, Next = g.Min(s => s.ScheduledStartUtc) })
            .ToListAsync(ct);

        return rows.ToDictionary(r => r.CohortId, r => r.Next);
    }
}
