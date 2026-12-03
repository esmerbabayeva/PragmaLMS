using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Notifications;
using Pragma.Application.DTOs.Quizzes;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;

namespace Pragma.Application.Services;

public class QuizReviewService : IQuizReviewService
{
    public const int MaxPageSize = 100;

    private readonly IAppDbContext _context;
    private readonly IUserLookupService _userLookup;
    private readonly IQuizAttemptCompletion _completion;
    private readonly IValidator<GradeQuizAttemptDto> _validator;
    private readonly INotificationService? _notifications;

    public QuizReviewService(
        IAppDbContext context,
        IUserLookupService userLookup,
        IQuizAttemptCompletion completion,
        IValidator<GradeQuizAttemptDto> validator,
        INotificationService? notifications = null)
    {
        _context = context;
        _userLookup = userLookup;
        _completion = completion;
        _validator = validator;
        _notifications = notifications;
    }

    private IQueryable<QuizAttempt> ReviewableAttempts(Guid reviewerId, bool isAdmin) =>
        _context.QuizAttempts.Where(a =>
            isAdmin ||
            a.Quiz!.Lesson!.Module!.Course!.InstructorId == reviewerId ||
            _context.CohortEnrollments.Any(e =>
                e.StudentId == a.StudentId && !e.IsDeleted &&
                e.Cohort!.CourseId == a.Quiz.Lesson.Module.CourseId && !e.Cohort.IsDeleted &&
                e.Cohort.TeacherId == reviewerId));

    public async Task<PagedResult<PendingQuizReviewItemDto>> GetPendingAsync(Guid reviewerId, bool isAdmin, int pageNumber, int pageSize, CancellationToken ct = default)
    {
        pageNumber = Math.Max(1, pageNumber);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = ReviewableAttempts(reviewerId, isAdmin)
            .AsNoTracking()
            .Where(a => a.Status == QuizAttemptStatus.PendingReview);

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderBy(a => a.CompletedAtUtc ?? a.StartedAtUtc)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new
            {
                a.Id,
                a.QuizId,
                QuizTitle = a.Quiz!.Title,
                a.Quiz.Lesson!.Module!.CourseId,
                CourseTitle = a.Quiz.Lesson.Module.Course!.Title,
                a.StudentId,
                a.AttemptNumber,
                OpenAnswers = a.Answers.Count(x => x.AwardedPoints == null),
                HasAi = a.Answers.Any(x => x.AiSuggestedPoints != null),
                Submitted = a.CompletedAtUtc ?? a.StartedAtUtc
            })
            .ToListAsync(ct);

        var users = await _userLookup.GetUsersByIdsAsync(rows.Select(r => r.StudentId).Distinct(), ct);
        var items = rows.Select(r => new PendingQuizReviewItemDto(
            r.Id, r.QuizId.GetValueOrDefault(), r.QuizTitle, r.CourseId, r.CourseTitle, r.StudentId,
            users.TryGetValue(r.StudentId, out var u) ? u.FullName : "Tələbə",
            r.AttemptNumber, r.OpenAnswers, r.HasAi, r.Submitted)).ToList();

        return new PagedResult<PendingQuizReviewItemDto>(items, total, pageNumber, pageSize);
    }

    public async Task<Result<QuizReviewDetailDto>> GetDetailAsync(Guid attemptId, Guid reviewerId, bool isAdmin, CancellationToken ct = default)
    {
        var attempt = await ReviewableAttempts(reviewerId, isAdmin)
            .AsNoTracking()
            .Include(a => a.Answers)
            .Include(a => a.Quiz!).ThenInclude(q => q.Questions)
            .Include(a => a.Quiz!).ThenInclude(q => q.Lesson!).ThenInclude(l => l.Module!).ThenInclude(m => m.Course)
            .FirstOrDefaultAsync(a => a.Id == attemptId, ct);
        if (attempt == null)
            return Result<QuizReviewDetailDto>.Failure(Error.NotFound("QuizReview.NotFound", "Yoxlanmalı cəhd tapılmadı."));

        var student = await _userLookup.GetUserByIdAsync(attempt.StudentId, ct);
        var questions = (await LoadAttemptQuestionsAsync(attempt.Quiz!.Id, attempt.Answers, ct)).ToDictionary(q => q.Id);
        var answers = attempt.Answers
            .Where(a => questions.ContainsKey(a.QuestionId))
            .OrderBy(a => questions[a.QuestionId].OrderIndex)
            .Select(a =>
            {
                var q = questions[a.QuestionId];
                return new QuizReviewAnswerDto(q.Id, q.Text, q.Type, q.Points, q.SampleAnswer, q.Rubric, a.TextAnswer,
                    a.IsCorrect, a.AwardedPoints, a.AiSuggestedPoints, a.AiFeedback, a.ReviewerComment, !a.AwardedPoints.HasValue);
            })
            .ToList();

        var course = attempt.Quiz.Lesson!.Module!.Course!;
        return Result<QuizReviewDetailDto>.Success(new QuizReviewDetailDto(
            attempt.Id, attempt.Quiz.Id, attempt.Quiz.Title, course.Title, course.DeliveryMode, attempt.StudentId,
            student?.FullName ?? "Tələbə", attempt.AttemptNumber, attempt.Status, attempt.Quiz.PassingScorePercentage,
            attempt.CompletedAtUtc ?? attempt.StartedAtUtc, answers));
    }

    public async Task<Result<QuizResultDto>> GradeAsync(Guid attemptId, GradeQuizAttemptDto dto, Guid reviewerId, bool isAdmin, CancellationToken ct = default)
    {
        var validation = await _validator.ValidateAsync(dto, ct);
        if (!validation.IsValid)
            return Result<QuizResultDto>.Failure(Error.Validation("QuizReview.Validation", string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));

        var attempt = await ReviewableAttempts(reviewerId, isAdmin)
            .Include(a => a.Answers)
            .FirstOrDefaultAsync(a => a.Id == attemptId, ct);
        if (attempt == null)
            return Result<QuizResultDto>.Failure(Error.NotFound("QuizReview.NotFound", "Yoxlanmalı cəhd tapılmadı."));
        if (attempt.Status != QuizAttemptStatus.PendingReview)
            return Result<QuizResultDto>.Failure(Error.Conflict("QuizReview.NotPending", "Bu cəhd artıq qiymətləndirilib."));

        var quiz = await _context.Quizzes
            .AsNoTracking()
            .FirstAsync(q => q.Id == attempt.QuizId, ct);
        quiz.Questions = await LoadAttemptQuestionsAsync(quiz.Id, attempt.Answers, ct);
        var questions = quiz.Questions.ToDictionary(q => q.Id);
        var pending = attempt.Answers.Where(a => !a.AwardedPoints.HasValue).ToDictionary(a => a.QuestionId);
        var grades = dto.Answers.ToDictionary(g => g.QuestionId);

        var error = ValidateGrades(pending, grades, questions);
        if (error != null)
            return Result<QuizResultDto>.Failure(error);

        foreach (var (questionId, answer) in pending)
        {
            var grade = grades[questionId];
            answer.AwardedPoints = grade.Points;
            answer.ReviewerComment = string.IsNullOrWhiteSpace(grade.Comment) ? null : grade.Comment.Trim();
        }

        attempt.ReviewedAtUtc = DateTime.UtcNow;
        attempt.ReviewedByUserId = reviewerId;
        await _completion.CompleteAsync(attempt, quiz, ct);
        await NotifyStudentAsync(attempt, quiz, ct);

        return Result<QuizResultDto>.Success(QuizService.BuildResult(attempt, quiz));
    }

    public static Error? ValidateGrades(
        IReadOnlyDictionary<Guid, QuizAttemptAnswer> pending,
        IReadOnlyDictionary<Guid, GradeOpenAnswerDto> grades,
        IReadOnlyDictionary<Guid, Question> questions)
    {
        if (grades.Keys.Any(id => !pending.ContainsKey(id)))
            return Error.Validation("QuizReview.UnknownQuestion", "Yalnız yoxlanmalı açıq cavablar qiymətləndirilə bilər.");
        if (pending.Keys.Any(id => !grades.ContainsKey(id)))
            return Error.Validation("QuizReview.MissingGrade", "Bütün yoxlanmalı açıq cavablar üçün bal daxil edilməlidir.");

        foreach (var (questionId, grade) in grades)
        {
            var max = questions.TryGetValue(questionId, out var q) ? q.Points : 0;
            if (grade.Points < 0 || grade.Points > max)
                return Error.Validation("QuizReview.PointsOutOfRange", $"Bal 0 ilə {max} arasında olmalıdır.");
        }

        return null;
    }

    private async Task<List<Question>> LoadAttemptQuestionsAsync(Guid quizId, IEnumerable<QuizAttemptAnswer> answers, CancellationToken ct)
    {
        var answeredIds = answers.Select(a => a.QuestionId).Distinct().ToList();
        var answeredOldVersion = answeredIds.Count > 0 && await _context.Questions
            .IgnoreQueryFilters()
            .AnyAsync(q => answeredIds.Contains(q.Id) && q.IsDeleted, ct);

        return await _context.Questions
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(q => q.Options)
            .Where(q => q.QuizId == quizId && (answeredOldVersion ? answeredIds.Contains(q.Id) : !q.IsDeleted))
            .ToListAsync(ct);
    }

    private async Task NotifyStudentAsync(QuizAttempt attempt, Quiz quiz, CancellationToken ct)
    {
        if (_notifications == null)
            return;

        await _notifications.CreateNotificationAsync(new CreateNotificationDto(
            attempt.StudentId,
            "Testiniz qiymətləndirildi",
            $"«{quiz.Title}» testi yoxlanıldı: {attempt.ScorePercentage:0.#}% ({(attempt.IsPassed ? "keçdi" : "keçmədi")}).",
            NotificationType.GradePosted,
            "/portal/index.html#my-grades"), ct);
    }
}
