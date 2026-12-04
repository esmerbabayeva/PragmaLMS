using Microsoft.EntityFrameworkCore;
using Pragma.Application.Contracts;
using Pragma.Domain.Enums;

namespace Pragma.Application.Services;

public class LessonGatingService : ILessonGatingService
{
    private readonly IAppDbContext _context;
    private readonly ICurrentUserService _currentUser;

    public LessonGatingService(IAppDbContext context, ICurrentUserService currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public async Task<CourseGateState> GetCourseStateAsync(Guid courseId, Guid studentId, CancellationToken ct = default)
    {
        if (!AppliesToCurrentUser())
            return CourseGateState.Open;

        var lessons = await _context.Lessons
            .AsNoTracking()
            .Where(l => !l.IsDeleted && l.Module != null && !l.Module.IsDeleted && l.Module.CourseId == courseId)
            .OrderBy(l => l.Module!.OrderIndex).ThenBy(l => l.OrderIndex)
            .Select(l => new { l.Id, l.Title })
            .ToListAsync(ct);
        var lessonIds = lessons.Select(l => l.Id).ToList();

        var quizzes = await _context.Quizzes
            .AsNoTracking()
            .Where(q => !q.IsDeleted && lessonIds.Contains(q.LessonId))
            .Select(q => new { q.Id, q.LessonId, q.Title, q.PassingScorePercentage })
            .ToListAsync(ct);
        var quizIds = quizzes.Select(q => q.Id).ToList();

        var passed = (await _context.QuizAttempts
            .AsNoTracking()
            .Where(a => a.StudentId == studentId && a.IsPassed && a.Status == QuizAttemptStatus.Completed && a.QuizId.HasValue && quizIds.Contains(a.QuizId.Value))
            .Select(a => a.QuizId!.Value)
            .Distinct()
            .ToListAsync(ct)).ToHashSet();

        var quizByLesson = quizzes.GroupBy(q => q.LessonId).ToDictionary(g => g.Key, g => g.First());
        var locked = new Dictionary<Guid, QuizGate>();
        QuizGate? blocker = null;
        foreach (var lesson in lessons)
        {
            if (blocker != null)
            {
                locked[lesson.Id] = blocker;
                continue;
            }
            if (quizByLesson.TryGetValue(lesson.Id, out var quiz) && !passed.Contains(quiz.Id))
            {
                blocker = new QuizGate(quiz.Id, lesson.Id, lesson.Title, quiz.Title, quiz.PassingScorePercentage);
            }
        }

        return new CourseGateState(locked, passed, quizzes.Count);
    }

    public async Task<QuizGate?> GetLockAsync(Guid lessonId, Guid studentId, CancellationToken ct = default)
    {
        if (!AppliesToCurrentUser())
            return null;

        var courseId = await CourseIdOfLessonAsync(lessonId, ct);
        if (courseId == null)
            return null;

        var state = await GetCourseStateAsync(courseId.Value, studentId, ct);
        return state.LockedLessons.TryGetValue(lessonId, out var gate) ? gate : null;
    }

    public async Task<QuizGate?> GetUnpassedLessonQuizAsync(Guid lessonId, Guid studentId, CancellationToken ct = default)
    {
        if (!AppliesToCurrentUser())
            return null;

        var quiz = await _context.Quizzes
            .AsNoTracking()
            .Where(q => !q.IsDeleted && q.LessonId == lessonId)
            .Select(q => new { q.Id, q.Title, q.PassingScorePercentage, LessonTitle = q.Lesson != null ? q.Lesson.Title : string.Empty })
            .FirstOrDefaultAsync(ct);
        if (quiz == null)
            return null;

        var hasPassed = await _context.QuizAttempts
            .AsNoTracking()
            .AnyAsync(a => a.QuizId == quiz.Id && a.StudentId == studentId && a.IsPassed && a.Status == QuizAttemptStatus.Completed, ct);

        return hasPassed ? null : new QuizGate(quiz.Id, lessonId, quiz.LessonTitle, quiz.Title, quiz.PassingScorePercentage);
    }

    public string DescribeLock(QuizGate gate) =>
        $"Bu dərs kilidlidir: əvvəlcə «{gate.LessonTitle}» dərsinin quizini ən azı {gate.PassingScorePercentage}% nəticə ilə keçin.";

    private bool AppliesToCurrentUser() => _currentUser.IsInRole(UserRoles.Student);

    private async Task<Guid?> CourseIdOfLessonAsync(Guid lessonId, CancellationToken ct) =>
        await _context.Lessons
            .AsNoTracking()
            .Where(l => l.Id == lessonId && l.Module != null)
            .Select(l => (Guid?)l.Module!.CourseId)
            .FirstOrDefaultAsync(ct);
}
