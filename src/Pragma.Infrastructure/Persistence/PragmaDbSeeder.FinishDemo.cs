using Microsoft.EntityFrameworkCore;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;

namespace Pragma.Infrastructure.Persistence;

public static partial class PragmaDbSeeder
{
    public const string FinishDemoCohortName = "BE-090: Bitirmə demosu";

    private sealed record FinishDemoStudent(string Email, decimal MiniProject, decimal Final, int Present, int Absent, int Late);

    // Diploma (≥70, limit daxilində), Attendance (<70, limit daxilində), Dropped (qayıb > 6)
    private static readonly FinishDemoStudent[] FinishDemoStudents =
    [
        new("rustem@pragma.edu.az", 90m, 95m, Present: 10, Absent: 0, Late: 0),
        new("xumar@pragma.edu.az", 60m, 55m, Present: 5, Absent: 2, Late: 3),
        new("fuad@pragma.edu.az", 75m, 80m, Present: 3, Absent: 7, Late: 0)
    ];

    private static async Task SeedFinishDemoCohortAsync(AppDbContext context, Guid teacherId, Course course)
    {
        if (await context.Cohorts.IgnoreQueryFilters().AnyAsync(c => c.CourseId == course.Id && c.Name == FinishDemoCohortName))
            return;

        var emails = FinishDemoStudents.Select(s => s.Email).ToArray();
        var studentIds = await context.Users
            .Where(u => emails.Contains(u.Email!))
            .ToDictionaryAsync(u => u.Email!, u => u.Id);
        if (studentIds.Count != FinishDemoStudents.Length)
            return;

        var now = DateTime.UtcNow;
        var cohort = new Cohort
        {
            Name = FinishDemoCohortName,
            CourseId = course.Id,
            TeacherId = teacherId,
            StartDate = now.AddMonths(-3),
            EndDate = now.AddDays(-3),
            FinalDeadlineUtc = now.AddDays(-2),
            TotalHours = 40.0,
            CompletedHours = 40.0,
            QuizWeight = 0m,
            MiniProjectWeight = 40m,
            FinalWeight = 60m,
            MaxAbsenceLimit = 6,
            LateToAbsenceRatio = 3,
            Status = CohortStatus.Active
        };
        context.Cohorts.Add(cohort);

        var firstLessonDay = DateOnly.FromDateTime(now.AddMonths(-3));
        foreach (var seed in FinishDemoStudents)
        {
            var studentId = studentIds[seed.Email];
            context.CohortEnrollments.Add(new CohortEnrollment
            {
                Cohort = cohort,
                StudentId = studentId,
                Status = CohortEnrollmentStatus.Enrolled,
                EnrolledAtUtc = now.AddMonths(-3)
            });
            AddFinishDemoGrade(context, cohort, studentId, teacherId, GradeComponentType.MiniProject, seed.MiniProject, now.AddDays(-20));
            AddFinishDemoGrade(context, cohort, studentId, teacherId, GradeComponentType.Final, seed.Final, now.AddDays(-1));
            AddFinishDemoAttendance(context, cohort, studentId, teacherId, firstLessonDay, seed);
        }

        await context.SaveChangesAsync();
    }

    private static void AddFinishDemoGrade(
        AppDbContext context, Cohort cohort, Guid studentId, Guid teacherId, GradeComponentType type, decimal score, DateTime gradedAtUtc) =>
        context.CohortGradeEntries.Add(new CohortGradeEntry
        {
            Cohort = cohort,
            StudentId = studentId,
            ComponentType = type,
            Score = score,
            GradedByTeacherId = teacherId,
            GradedAtUtc = gradedAtUtc
        });

    private static void AddFinishDemoAttendance(
        AppDbContext context, Cohort cohort, Guid studentId, Guid teacherId, DateOnly firstDay, FinishDemoStudent seed)
    {
        var statuses = Enumerable.Repeat(AttendanceStatus.Present, seed.Present)
            .Concat(Enumerable.Repeat(AttendanceStatus.Absent, seed.Absent))
            .Concat(Enumerable.Repeat(AttendanceStatus.Late, seed.Late));

        var day = firstDay;
        foreach (var status in statuses)
        {
            context.AttendanceRecords.Add(new AttendanceRecord
            {
                Cohort = cohort,
                StudentId = studentId,
                Date = day,
                Status = status,
                RecordedByUserId = teacherId
            });
            day = day.AddDays(7);
        }
    }
}
