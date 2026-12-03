using Microsoft.EntityFrameworkCore;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Student;
using Pragma.Domain.Enums;

namespace Pragma.Application.Services;

/// <summary>
/// Tələbənin kurs üzrə qiymət jurnalı: hər quiz üzrə ən yaxşı nəticə və kursun ümumi tamamlanma faizi (F6).
/// </summary>
public class StudentCourseGradeService : IStudentCourseGradeService
{
    private readonly IAppDbContext _context;

    public StudentCourseGradeService(IAppDbContext context)
    {
        _context = context;
    }

    public async Task<Result<IReadOnlyList<StudentCourseGradeDto>>> GetMyCourseGradesAsync(Guid studentId, CancellationToken ct = default)
    {
        var courseIds = await GetCourseIdsAsync(studentId, ct);
        if (courseIds.Count == 0)
            return Result<IReadOnlyList<StudentCourseGradeDto>>.Success(Array.Empty<StudentCourseGradeDto>());

        var courses = await _context.Courses
            .AsNoTracking()
            .Where(c => courseIds.Contains(c.Id))
            .OrderBy(c => c.Title)
            .Select(c => new { c.Id, c.Title, c.Slug })
            .ToListAsync(ct);

        var lessons = await _context.Lessons
            .AsNoTracking()
            .Where(l => !l.IsDeleted && l.Module != null && !l.Module.IsDeleted && courseIds.Contains(l.Module.CourseId))
            .OrderBy(l => l.Module!.OrderIndex).ThenBy(l => l.OrderIndex)
            .Select(l => new { l.Id, l.Title, CourseId = l.Module!.CourseId })
            .ToListAsync(ct);
        var lessonIds = lessons.Select(l => l.Id).ToList();

        var completedLessonIds = await _context.LessonProgresses
            .AsNoTracking()
            .Where(p => p.StudentId == studentId && p.IsCompleted && !p.IsDeleted && lessonIds.Contains(p.LessonId))
            .Select(p => p.LessonId)
            .ToListAsync(ct);
        var completedSet = completedLessonIds.ToHashSet();

        var quizzes = await _context.Quizzes
            .AsNoTracking()
            .Where(q => !q.IsDeleted && lessonIds.Contains(q.LessonId))
            .Select(q => new { q.Id, q.Title, q.LessonId, q.MaxAttempts, q.PassingScorePercentage })
            .ToListAsync(ct);
        var quizIds = quizzes.Select(q => q.Id).ToList();

        var attempts = await _context.QuizAttempts
            .AsNoTracking()
            .Where(a => a.StudentId == studentId && a.QuizId.HasValue && quizIds.Contains(a.QuizId.Value) && a.Status == QuizAttemptStatus.Completed)
            .GroupBy(a => a.QuizId!.Value)
            .Select(g => new
            {
                QuizId = g.Key,
                Best = g.Max(a => a.ScorePercentage),
                Passed = g.Any(a => a.IsPassed),
                Count = g.Count(),
                Last = g.Max(a => a.CompletedAtUtc ?? a.StartedAtUtc)
            })
            .ToDictionaryAsync(x => x.QuizId, ct);

        var lessonById = lessons.ToDictionary(l => l.Id);
        var result = courses.Select(course =>
        {
            var courseLessons = lessons.Where(l => l.CourseId == course.Id).ToList();
            var completed = courseLessons.Count(l => completedSet.Contains(l.Id));
            var progress = courseLessons.Count == 0 ? 0.0 : Math.Min(100.0, Math.Round(completed * 100.0 / courseLessons.Count, 1));

            var quizRows = quizzes
                .Where(q => lessonById.TryGetValue(q.LessonId, out var l) && l.CourseId == course.Id)
                .OrderBy(q => courseLessons.FindIndex(l => l.Id == q.LessonId))
                .Select(q =>
                {
                    attempts.TryGetValue(q.Id, out var a);
                    return new StudentQuizScoreDto(
                        q.Id, q.Title, q.LessonId, lessonById[q.LessonId].Title,
                        a?.Best, a?.Passed ?? false, a?.Count ?? 0, q.MaxAttempts, q.PassingScorePercentage, a?.Last);
                })
                .ToList();

            var attempted = quizRows.Where(q => q.BestScorePercentage.HasValue).ToList();
            double? average = attempted.Count == 0
                ? null
                : Math.Round(attempted.Average(q => q.BestScorePercentage!.Value), 1, MidpointRounding.AwayFromZero);

            return new StudentCourseGradeDto(
                course.Id, course.Title, course.Slug, progress, completed, courseLessons.Count,
                courseLessons.Count > 0 && completed == courseLessons.Count,
                average, attempted.Count, quizRows.Count, quizRows);
        }).ToList();

        return Result<IReadOnlyList<StudentCourseGradeDto>>.Success(result);
    }

    private async Task<HashSet<Guid>> GetCourseIdsAsync(Guid studentId, CancellationToken ct)
    {
        var direct = await _context.Enrollments
            .AsNoTracking()
            .Where(e => e.StudentId == studentId)
            .Select(e => e.CourseId)
            .ToListAsync(ct);

        var viaCohort = await _context.CohortEnrollments
            .AsNoTracking()
            .Where(e => e.StudentId == studentId && !e.IsDeleted && e.Status != CohortEnrollmentStatus.Dropped && e.Cohort != null && !e.Cohort.IsDeleted)
            .Select(e => e.Cohort!.CourseId)
            .ToListAsync(ct);

        return direct.Concat(viaCohort).ToHashSet();
    }
}
