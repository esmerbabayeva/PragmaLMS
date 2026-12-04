using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Quizzes;
using Pragma.Application.DTOs.Notifications;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;

namespace Pragma.Application.Services;

public class QuizService : IQuizService
{
    private readonly IAppDbContext _context;
    private readonly ICourseAccessService _accessService;
    private readonly IValidator<CreateQuizDto> _createValidator;
    private readonly ILessonGatingService? _gating;
    private readonly IQuizAttemptCompletion _completion;
    private readonly IOpenAnswerGrader? _grader;
    private readonly INotificationService? _notifications;

    public QuizService(
        IAppDbContext context,
        ICourseAccessService accessService,
        IValidator<CreateQuizDto> createValidator,
        ILessonGatingService? gating = null,
        ILearningProgressService? progress = null,
        IGamificationService? gamification = null,
        IQuizAttemptCompletion? completion = null,
        IOpenAnswerGrader? grader = null,
        INotificationService? notifications = null)
    {
        _context = context;
        _accessService = accessService;
        _createValidator = createValidator;
        _gating = gating;
        _completion = completion ?? new QuizAttemptCompletion(context, progress, gamification);
        _grader = grader;
        _notifications = notifications;
    }

    private async Task<Error?> GetLockErrorAsync(Guid lessonId, Guid studentId, CancellationToken ct)
    {
        var gate = _gating == null ? null : await _gating.GetLockAsync(lessonId, studentId, ct);
        return gate == null ? null : Error.Forbidden("Lesson.Locked", _gating!.DescribeLock(gate));
    }

    public async Task<Result<Guid>> CreateQuizAsync(Guid lessonId, CreateQuizDto dto, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var validation = await _createValidator.ValidateAsync(dto, cancellationToken);
        if (!validation.IsValid)
        {
            return Result<Guid>.Failure(Error.Validation("Quiz.Validation", string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));
        }

        var lesson = await _context.Lessons
            .Include(l => l.Module)
            .FirstOrDefaultAsync(l => l.Id == lessonId, cancellationToken);

        if (lesson == null)
        {
            return Result<Guid>.Failure(Error.NotFound("Lesson.NotFound", "Dərs tapılmadı."));
        }

        var canManage = await _accessService.CanManageCourseAsync(lesson.Module!.CourseId, userId, isAdmin, cancellationToken);
        if (!canManage)
        {
            return Result<Guid>.Failure(Error.Forbidden("Course.Forbidden", "Bu dərsə quiz əlavə etmək icazəniz yoxdur."));
        }

        var existingQuiz = await _context.Quizzes
            .Include(q => q.Questions)
                .ThenInclude(qu => qu.Options)
            .FirstOrDefaultAsync(q => q.LessonId == lessonId, cancellationToken);

        if (existingQuiz != null)
        {
            existingQuiz.Title = dto.Title.Trim();
            existingQuiz.Description = dto.Description;
            existingQuiz.PassingScorePercentage = dto.PassingScorePercentage;
            existingQuiz.TimeLimitMinutes = dto.TimeLimitMinutes;
            existingQuiz.MaxAttempts = dto.MaxAttempts;

            var oldQuestions = existingQuiz.Questions.ToList();
            var oldQuestionIds = oldQuestions.Select(q => q.Id).ToList();
            var oldAnswers = await _context.QuizAttemptAnswers.Where(a => oldQuestionIds.Contains(a.QuestionId)).ToListAsync(cancellationToken);
            if (oldAnswers.Count > 0)
            {
                _context.QuizAttemptAnswers.RemoveRange(oldAnswers);
            }

            var oldOptions = oldQuestions.SelectMany(q => q.Options).ToList();
            if (oldOptions.Count > 0)
            {
                _context.AnswerOptions.RemoveRange(oldOptions);
            }
            if (oldQuestions.Count > 0)
            {
                _context.Questions.RemoveRange(oldQuestions);
            }

            foreach (var qDto in dto.Questions)
            {
                var question = BuildQuestion(qDto);
                question.QuizId = existingQuiz.Id;

                _context.Questions.Add(question);
            }

            await _context.SaveChangesAsync(cancellationToken);
            return Result<Guid>.Success(existingQuiz.Id);
        }

        var quiz = new Quiz
        {
            LessonId = lessonId,
            Title = dto.Title.Trim(),
            Description = dto.Description,
            PassingScorePercentage = dto.PassingScorePercentage,
            TimeLimitMinutes = dto.TimeLimitMinutes,
            MaxAttempts = dto.MaxAttempts
        };

        foreach (var qDto in dto.Questions)
        {
            quiz.Questions.Add(BuildQuestion(qDto));
        }

        _context.Quizzes.Add(quiz);
        await _context.SaveChangesAsync(cancellationToken);

        return Result<Guid>.Success(quiz.Id);
    }

    public async Task<Result<QuizDetailDto>> GetQuizForManagementAsync(Guid quizId, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var quiz = await _context.Quizzes
            .AsNoTracking()
            .Include(q => q.Lesson)
                .ThenInclude(l => l!.Module)
            .Include(q => q.Questions.OrderBy(qu => qu.OrderIndex))
                .ThenInclude(qu => qu.Options)
            .FirstOrDefaultAsync(q => q.Id == quizId, cancellationToken);

        if (quiz == null)
        {
            return Result<QuizDetailDto>.Failure(Error.NotFound("Quiz.NotFound", "Quiz tapılmadı."));
        }

        var courseId = quiz.Lesson?.Module?.CourseId ?? Guid.Empty;
        var canManage = await _accessService.CanManageCourseAsync(courseId, userId, isAdmin, cancellationToken);
        if (!canManage)
        {
            return Result<QuizDetailDto>.Failure(Error.Forbidden("Quiz.Forbidden", "Bu testə baxmaq və ya idarə etmək səlahiyyətiniz yoxdur."));
        }

        var detail = new QuizDetailDto(
            quiz.Id,
            quiz.LessonId,
            quiz.Title,
            quiz.Description,
            quiz.PassingScorePercentage,
            quiz.TimeLimitMinutes,
            quiz.MaxAttempts,
            quiz.Questions.Select(qu => new QuestionDetailDto(
                qu.Id,
                qu.Text,
                qu.Points,
                qu.OrderIndex,
                qu.Explanation,
                qu.Options.Select(o => new AnswerOptionDetailDto(o.Id, o.Text, o.IsCorrect)).ToList(),
                qu.Type,
                qu.SampleAnswer,
                qu.Rubric
            )).ToList()
        );

        return Result<QuizDetailDto>.Success(detail);
    }

    public async Task<Result<Guid>> UpdateQuizAsync(Guid quizId, UpdateQuizDto dto, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var quiz = await _context.Quizzes
            .Include(q => q.Lesson)
                .ThenInclude(l => l!.Module)
            .Include(q => q.Questions)
                .ThenInclude(qu => qu.Options)
            .FirstOrDefaultAsync(q => q.Id == quizId, cancellationToken);

        if (quiz == null)
        {
            return Result<Guid>.Failure(Error.NotFound("Quiz.NotFound", "Quiz tapılmadı."));
        }

        var courseId = quiz.Lesson?.Module?.CourseId ?? Guid.Empty;
        var canManage = await _accessService.CanManageCourseAsync(courseId, userId, isAdmin, cancellationToken);
        if (!canManage)
        {
            return Result<Guid>.Failure(Error.Forbidden("Quiz.Forbidden", "Bu testi redaktə etmək səlahiyyətiniz yoxdur."));
        }

        quiz.Title = dto.Title.Trim();
        quiz.Description = dto.Description;
        quiz.PassingScorePercentage = dto.PassingScorePercentage;
        quiz.TimeLimitMinutes = dto.TimeLimitMinutes;
        quiz.MaxAttempts = dto.MaxAttempts;

        // Sualları yenilə
        _context.QuizAttemptAnswers.RemoveRange(_context.QuizAttemptAnswers.Where(a => quiz.Questions.Select(qu => qu.Id).Contains(a.QuestionId)));
        quiz.Questions.Clear();

        foreach (var qDto in dto.Questions)
        {
            quiz.Questions.Add(BuildQuestion(qDto));
        }

        await _context.SaveChangesAsync(cancellationToken);
        return Result<Guid>.Success(quiz.Id);
    }

    public async Task<Result<bool>> DeleteQuizAsync(Guid quizId, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var quiz = await _context.Quizzes
            .Include(q => q.Lesson)
                .ThenInclude(l => l!.Module)
            .FirstOrDefaultAsync(q => q.Id == quizId, cancellationToken);

        if (quiz == null)
        {
            return Result<bool>.Failure(Error.NotFound("Quiz.NotFound", "Quiz tapılmadı."));
        }

        var courseId = quiz.Lesson?.Module?.CourseId ?? Guid.Empty;
        var canManage = await _accessService.CanManageCourseAsync(courseId, userId, isAdmin, cancellationToken);
        if (!canManage)
        {
            return Result<bool>.Failure(Error.Forbidden("Quiz.Forbidden", "Bu testi silmək səlahiyyətiniz yoxdur."));
        }

        quiz.MarkDeleted();
        await _context.SaveChangesAsync(cancellationToken);
        return Result<bool>.Success(true);
    }

    public async Task<Result<QuizTakingDto>> GetQuizForTakingAsync(Guid quizId, Guid studentId, CancellationToken cancellationToken = default)
    {
        var quiz = await _context.Quizzes
            .AsNoTracking()
            .Include(q => q.Lesson)
            .ThenInclude(l => l!.Module)
            .Include(q => q.Questions.OrderBy(qu => qu.OrderIndex))
            .ThenInclude(qu => qu.Options)
            .FirstOrDefaultAsync(q => q.Id == quizId, cancellationToken);

        if (quiz == null)
        {
            return Result<QuizTakingDto>.Failure(Error.NotFound("Quiz.NotFound", "Quiz tapılmadı."));
        }

        // Tələbənin dərsə giriş icazəsi
        var canAccess = await _accessService.CanAccessLessonAsync(quiz.LessonId, studentId, cancellationToken);
        if (!canAccess)
        {
            return Result<QuizTakingDto>.Failure(Error.Forbidden("Quiz.Forbidden", "Bu quiz-də iştirak etmək üçün kursa qeydiyyatdan keçməlisiniz."));
        }

        var takingLock = await GetLockErrorAsync(quiz.LessonId, studentId, cancellationToken);
        if (takingLock != null)
        {
            return Result<QuizTakingDto>.Failure(takingLock);
        }

        // Cəhd limiti yoxlanışı
        var attemptCount = await _context.QuizAttempts
            .AsNoTracking()
            .CountAsync(a => a.QuizId == quizId && a.StudentId == studentId && (a.Status == QuizAttemptStatus.Completed || a.Status == QuizAttemptStatus.PendingReview), cancellationToken);

        if (quiz.MaxAttempts > 0 && attemptCount >= quiz.MaxAttempts)
        {
            return Result<QuizTakingDto>.Failure(Error.Forbidden("Quiz.MaxAttempts", $"Siz bu quiz üçün təyin edilmiş maksimum cəhd sayını ({quiz.MaxAttempts}) tamamlamısınız."));
        }

        // TƏHLÜKƏSİZLİK: IsCorrect sahəsi student frontend-inə göndərilmir!
        var questions = quiz.Questions.OrderBy(q => q.OrderIndex).Select(q => new QuestionTakingDto(
            q.Id,
            q.Text,
            q.Points,
            q.OrderIndex,
            q.Type == QuestionType.OpenText ? [] : q.Options.Select(o => new AnswerOptionTakingDto(o.Id, o.Text)).ToList(),
            q.Type != QuestionType.OpenText && (q.Type == QuestionType.MultipleChoice || q.Options.Count(o => o.IsCorrect) > 1),
            q.Type
        )).ToList();

        var takingDto = new QuizTakingDto(
            quiz.Id,
            quiz.LessonId,
            quiz.Title,
            quiz.Description,
            quiz.PassingScorePercentage,
            quiz.TimeLimitMinutes,
            quiz.MaxAttempts,
            RemainingAttempts: quiz.MaxAttempts > 0 ? quiz.MaxAttempts - attemptCount : int.MaxValue,
            questions
        );

        return Result<QuizTakingDto>.Success(takingDto);
    }

    public async Task<Result<QuizTakingDto>> GetQuizByLessonIdAsync(Guid lessonId, Guid studentId, CancellationToken cancellationToken = default)
    {
        var quizId = await _context.Quizzes
            .AsNoTracking()
            .Where(q => q.LessonId == lessonId)
            .Select(q => (Guid?)q.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (!quizId.HasValue)
        {
            return Result<QuizTakingDto>.Failure(Error.NotFound("Quiz.NotFound", "Bu dərs üçün test tapılmadı."));
        }

        return await GetQuizForTakingAsync(quizId.Value, studentId, cancellationToken);
    }

    public const int MaxTextAnswerLength = 4000;

    public static Question BuildQuestion(CreateQuestionDto dto)
    {
        var options = dto.Options ?? [];
        var type = dto.Type ?? (options.Count(o => o.IsCorrect) > 1 ? QuestionType.MultipleChoice : QuestionType.SingleChoice);
        var question = new Question
        {
            Text = dto.Text.Trim(),
            Points = dto.Points,
            OrderIndex = dto.OrderIndex,
            Explanation = dto.Explanation,
            Type = type,
            SampleAnswer = type == QuestionType.OpenText ? dto.SampleAnswer?.Trim() : null,
            Rubric = type == QuestionType.OpenText ? dto.Rubric?.Trim() : null
        };

        if (type != QuestionType.OpenText)
        {
            foreach (var optDto in options)
                question.Options.Add(new AnswerOption { Text = optDto.Text.Trim(), IsCorrect = optDto.IsCorrect });
        }

        return question;
    }

    public async Task<Result<QuizResultDto>> SubmitQuizAsync(Guid quizId, Guid studentId, SubmitQuizRequestDto dto, CancellationToken cancellationToken = default)
    {
        var quiz = await _context.Quizzes
            .Include(q => q.Questions)
            .ThenInclude(qu => qu.Options)
            .FirstOrDefaultAsync(q => q.Id == quizId, cancellationToken);

        if (quiz == null)
        {
            return Result<QuizResultDto>.Failure(Error.NotFound("Quiz.NotFound", "Quiz tapılmadı."));
        }

        var canAccess = await _accessService.CanAccessLessonAsync(quiz.LessonId, studentId, cancellationToken);
        if (!canAccess)
        {
            return Result<QuizResultDto>.Failure(Error.Forbidden("Quiz.Forbidden", "Bu quiz-i təhvil vermək üçün kursa aktiv giriş icazəniz olmalıdır."));
        }

        var submitLock = await GetLockErrorAsync(quiz.LessonId, studentId, cancellationToken);
        if (submitLock != null)
        {
            return Result<QuizResultDto>.Failure(submitLock);
        }

        if (dto.Answers.Any(a => a.TextAnswer?.Length > MaxTextAnswerLength))
        {
            return Result<QuizResultDto>.Failure(Error.Validation("Quiz.TextAnswerTooLong", $"Açıq cavab {MaxTextAnswerLength} simvoldan uzun ola bilməz."));
        }

        var attemptCount = await _context.QuizAttempts
            .CountAsync(a => a.QuizId == quizId && a.StudentId == studentId
                && (a.Status == QuizAttemptStatus.Completed || a.Status == QuizAttemptStatus.PendingReview), cancellationToken);

        if (quiz.MaxAttempts > 0 && attemptCount >= quiz.MaxAttempts)
        {
            return Result<QuizResultDto>.Failure(Error.Forbidden("Quiz.MaxAttempts", "Maksimum cəhd limitiniz bitmişdir."));
        }

        var now = DateTime.UtcNow;
        var attempt = new QuizAttempt
        {
            QuizId = quizId,
            StudentId = studentId,
            AttemptNumber = attemptCount + 1,
            TotalQuestions = quiz.Questions.Count,
            TotalPoints = quiz.Questions.Sum(q => q.Points),
            StartedAtUtc = now,
            CompletedAtUtc = now,
            Status = QuizAttemptStatus.InProgress
        };

        foreach (var question in quiz.Questions.OrderBy(q => q.OrderIndex))
        {
            attempt.Answers.Add(GradeAnswer(question, dto.Answers.FirstOrDefault(a => a.QuestionId == question.Id)));
        }

        _context.QuizAttempts.Add(attempt);

        if (attempt.Answers.All(a => a.AwardedPoints.HasValue))
        {
            await _completion.CompleteAsync(attempt, quiz, cancellationToken);
        }
        else
        {
            attempt.Status = QuizAttemptStatus.PendingReview;
            await _context.SaveChangesAsync(cancellationToken);
            await ReviewOpenAnswersAsync(attempt, quiz, cancellationToken);
        }

        return Result<QuizResultDto>.Success(BuildResult(attempt, quiz));
    }

    public static QuizAttemptAnswer GradeAnswer(Question question, SubmitQuizAnswerDto? studentAnswer)
    {
        if (question.Type == QuestionType.OpenText)
        {
            var text = studentAnswer?.TextAnswer?.Trim();
            return new QuizAttemptAnswer
            {
                QuestionId = question.Id,
                TextAnswer = string.IsNullOrEmpty(text) ? null : text,
                AwardedPoints = string.IsNullOrEmpty(text) ? 0 : null,
                IsCorrect = false
            };
        }

        var selectedOptionIds = studentAnswer?.SelectedOptionIds?.ToHashSet() ?? new HashSet<Guid>();
        if (studentAnswer?.SelectedOptionId is Guid single)
            selectedOptionIds.Add(single);

        var correctOptionIds = question.Options.Where(o => o.IsCorrect).Select(o => o.Id).ToHashSet();
        var isCorrect = correctOptionIds.Count > 0 && correctOptionIds.SetEquals(selectedOptionIds);

        return new QuizAttemptAnswer
        {
            QuestionId = question.Id,
            SelectedOptionId = studentAnswer?.SelectedOptionId ?? selectedOptionIds.FirstOrDefault(),
            IsCorrect = isCorrect,
            AwardedPoints = isCorrect ? question.Points : 0
        };
    }

    private async Task ReviewOpenAnswersAsync(QuizAttempt attempt, Quiz quiz, CancellationToken ct)
    {
        var course = await _context.Lessons
            .AsNoTracking()
            .Where(l => l.Id == quiz.LessonId)
            .Select(l => new { l.Module!.CourseId, l.Module.Course!.DeliveryMode, l.Module.Course.InstructorId, l.Module.Course.Title })
            .FirstAsync(ct);

        var aiGradedAll = await SuggestOpenAnswerGradesAsync(attempt, quiz, ct);
        if (course.DeliveryMode == DeliveryMode.SelfPaced && aiGradedAll)
        {
            foreach (var answer in attempt.Answers.Where(a => !a.AwardedPoints.HasValue))
            {
                answer.AwardedPoints = answer.AiSuggestedPoints;
                answer.ReviewerComment = answer.AiFeedback;
            }
            attempt.ReviewedAtUtc = DateTime.UtcNow;
            await _completion.CompleteAsync(attempt, quiz, ct);
            return;
        }

        await _context.SaveChangesAsync(ct);
        await NotifyReviewersAsync(attempt, quiz, course.CourseId, course.InstructorId, course.Title, ct);
    }

    private async Task<bool> SuggestOpenAnswerGradesAsync(QuizAttempt attempt, Quiz quiz, CancellationToken ct)
    {
        if (_grader == null)
            return false;

        var allGraded = true;
        foreach (var answer in attempt.Answers.Where(a => !a.AwardedPoints.HasValue))
        {
            var question = quiz.Questions.First(q => q.Id == answer.QuestionId);
            var grade = await _grader.GradeAsync(new OpenAnswerGradingRequest(
                question.Text, question.SampleAnswer, question.Rubric, answer.TextAnswer ?? string.Empty, question.Points), ct);
            if (grade == null)
            {
                allGraded = false;
                continue;
            }
            answer.AiSuggestedPoints = grade.Points;
            answer.AiFeedback = grade.Feedback;
        }
        return allGraded;
    }

    private async Task NotifyReviewersAsync(QuizAttempt attempt, Quiz quiz, Guid courseId, Guid instructorId, string courseTitle, CancellationToken ct)
    {
        if (_notifications == null)
            return;

        var cohortTeachers = await _context.CohortEnrollments
            .AsNoTracking()
            .Where(e => e.StudentId == attempt.StudentId && !e.IsDeleted && e.Cohort!.CourseId == courseId && !e.Cohort.IsDeleted)
            .Select(e => e.Cohort!.TeacherId)
            .ToListAsync(ct);

        foreach (var reviewerId in cohortTeachers.Append(instructorId).Where(id => id != Guid.Empty).Distinct())
        {
            await _notifications.CreateNotificationAsync(new CreateNotificationDto(
                reviewerId,
                "Yoxlanmalı açıq cavab",
                $"«{quiz.Title}» ({courseTitle}) testində yoxlanmalı açıq cavab var.",
                NotificationType.QuizReview,
                "/portal/index.html#teacher-reviews"), ct);
        }
    }

    public static QuizResultDto BuildResult(QuizAttempt attempt, Quiz quiz)
    {
        var questions = quiz.Questions.ToDictionary(q => q.Id);
        var reviews = attempt.Answers
            .Where(a => questions.ContainsKey(a.QuestionId))
            .OrderBy(a => questions[a.QuestionId].OrderIndex)
            .Select(a =>
            {
                var q = questions[a.QuestionId];
                return new QuestionReviewDto(
                    q.Id,
                    q.Text,
                    a.SelectedOptionId,
                    q.Options.Where(o => o.IsCorrect).Select(o => (Guid?)o.Id).FirstOrDefault(),
                    a.IsCorrect,
                    q.Explanation,
                    a.TextAnswer,
                    a.AwardedPoints,
                    a.ReviewerComment,
                    !a.AwardedPoints.HasValue);
            })
            .ToList();

        return new QuizResultDto(
            attempt.Id,
            quiz.Id,
            attempt.AttemptNumber,
            attempt.TotalQuestions,
            attempt.CorrectAnswers,
            attempt.EarnedPoints,
            attempt.TotalPoints,
            attempt.ScorePercentage,
            attempt.IsPassed,
            attempt.Status,
            attempt.CompletedAtUtc ?? attempt.StartedAtUtc,
            reviews);
    }

    public async Task<IReadOnlyCollection<QuizAttemptSummaryDto>> GetMyAttemptsAsync(Guid quizId, Guid studentId, CancellationToken cancellationToken = default)
    {
        return await _context.QuizAttempts
            .AsNoTracking()
            .Where(a => a.QuizId == quizId && a.StudentId == studentId
                && (a.Status == QuizAttemptStatus.Completed || a.Status == QuizAttemptStatus.PendingReview))
            .OrderByDescending(a => a.AttemptNumber)
            .Select(a => new QuizAttemptSummaryDto(
                a.Id,
                a.AttemptNumber,
                a.ScorePercentage,
                a.IsPassed,
                a.CompletedAtUtc ?? a.CreatedAtUtc,
                a.Status
            ))
            .ToListAsync(cancellationToken);
    }
}
