using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.LessonQa;
using Pragma.Application.DTOs.Notifications;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;

namespace Pragma.Application.Services;

public class LessonQaService : ILessonQaService
{
    private readonly IAppDbContext _context;
    private readonly INotificationService _notificationService;
    private readonly IUserLookupService _userLookup;
    private readonly ILogger<LessonQaService> _logger;

    public LessonQaService(
        IAppDbContext context,
        INotificationService notificationService,
        IUserLookupService userLookup,
        ILogger<LessonQaService> logger)
    {
        _context = context;
        _notificationService = notificationService;
        _userLookup = userLookup;
        _logger = logger;
    }

    private async Task<bool> CanAccessLessonQaAsync(Guid courseId, Guid userId, bool isAdmin, CancellationToken ct)
    {
        if (isAdmin) return true;

        // 1. Dərsin kursunun Instructor-u
        var isInstructor = await _context.Courses
            .AsNoTracking()
            .AnyAsync(c => c.Id == courseId && c.InstructorId == userId, ct);
        if (isInstructor) return true;

        // 2. Həmin kursun hər hansı kohortunun Teacher-i
        var isCohortTeacher = await _context.Cohorts
            .AsNoTracking()
            .AnyAsync(c => c.CourseId == courseId && c.TeacherId == userId && !c.IsDeleted, ct);
        if (isCohortTeacher) return true;

        // 3. Tələbə qeydiyyatı (kohort və ya fərdi kurs)
        var activeCohortIds = await _context.Cohorts
            .Where(c => c.CourseId == courseId && !c.IsDeleted)
            .Select(c => c.Id)
            .ToListAsync(ct);

        if (activeCohortIds.Count > 0)
        {
            var isDroppedInCohort = await _context.CohortEnrollments
                .AsNoTracking()
                .AnyAsync(ce => activeCohortIds.Contains(ce.CohortId) 
                             && ce.StudentId == userId 
                             && ce.Status == CohortEnrollmentStatus.Dropped 
                             && !ce.IsDeleted, ct);
            if (isDroppedInCohort) return false;

            var hasActiveCohortEnrollment = await _context.CohortEnrollments
                .AsNoTracking()
                .AnyAsync(ce => activeCohortIds.Contains(ce.CohortId) 
                             && ce.StudentId == userId 
                             && ce.Status != CohortEnrollmentStatus.Dropped 
                             && !ce.IsDeleted, ct);
            if (hasActiveCohortEnrollment) return true;
        }

        var course = await _context.Courses
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == courseId && !c.IsDeleted, ct);

        // Pro kursdursa, aktiv Pro abunəliyi tələb olunur
        if (course != null && course.IsPro)
        {
            var userInfo = await _userLookup.GetUserByIdAsync(userId, ct);
            if (userInfo == null || !userInfo.IsPro)
            {
                return false;
            }
        }

        var hasActiveEnrollment = await _context.Enrollments
            .AsNoTracking()
            .AnyAsync(e => e.CourseId == courseId && e.StudentId == userId && !e.IsDeleted, ct);
        if (hasActiveEnrollment) return true;

        return false;
    }

    public async Task<Result<PagedResult<LessonQuestionDto>>> GetLessonQuestionsAsync(
        Guid lessonId,
        int page = 1,
        int pageSize = 20,
        Guid? userId = null,
        bool isAdmin = false,
        CancellationToken ct = default)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 20;
        if (pageSize > 100) pageSize = 100;

        var lesson = await _context.Lessons
            .FirstOrDefaultAsync(l => l.Id == lessonId && !l.IsDeleted, ct);

        if (lesson == null)
            return Result<PagedResult<LessonQuestionDto>>.Failure(Error.NotFound("Dərs tapılmadı."));

        if (userId.HasValue && userId.Value != Guid.Empty)
        {
            var courseId = await _context.Modules
                .Where(m => m.Id == lesson.ModuleId && !m.IsDeleted)
                .Select(m => (Guid?)m.CourseId)
                .FirstOrDefaultAsync(ct);

            if (courseId.HasValue)
            {
                var hasAccess = await CanAccessLessonQaAsync(courseId.Value, userId.Value, isAdmin, ct);
                if (!hasAccess)
                    return Result<PagedResult<LessonQuestionDto>>.Failure(Error.Forbidden("LessonQa.Forbidden", "Bu dərsin sual-cavab bölməsinə daxil olmaq üçün kursa aktiv qeydiyyatınız və ya tədris səlahiyyətiniz olmalıdır."));
            }
        }

        var query = _context.LessonQuestions
            .Include(q => q.Answers)
            .AsNoTracking()
            .Where(q => q.LessonId == lessonId);

        var totalCount = await query.CountAsync(ct);

        var questions = await query
            .OrderBy(q => q.IsResolved)
            .ThenByDescending(q => q.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var userIds = questions.Select(q => q.StudentId)
            .Concat(questions.SelectMany(q => q.Answers.Select(a => a.AuthorId)))
            .Distinct()
            .ToList();

        var users = await _userLookup.GetUsersByIdsAsync(userIds, ct);

        var dtos = questions.Select(q => new LessonQuestionDto(
            q.Id,
            q.LessonId,
            q.StudentId,
            (users != null && users.TryGetValue(q.StudentId, out var s)) ? s.FullName : null,
            q.Title,
            q.Content,
            q.PositionSeconds,
            q.IsResolved,
            q.Answers.Count(a => !a.IsDeleted),
            q.CreatedAtUtc,
            q.Answers
                .Where(a => !a.IsDeleted)
                .OrderBy(a => a.CreatedAtUtc)
                .Select(a => new LessonAnswerDto(
                    a.Id,
                    a.QuestionId,
                    a.AuthorId,
                    (users != null && users.TryGetValue(a.AuthorId, out var au)) ? au.FullName : null,
                    a.Content,
                    a.IsInstructorAnswer,
                    a.CreatedAtUtc
                )).ToList()
        )).ToList();

        return Result<PagedResult<LessonQuestionDto>>.Success(
            PagedResult<LessonQuestionDto>.Create(dtos, totalCount, page, pageSize));
    }

    public async Task<Result<LessonQuestionDto>> AskQuestionAsync(
        Guid lessonId,
        Guid studentId,
        CreateLessonQuestionDto dto,
        bool isAdmin = false,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(dto.Title))
            return Result<LessonQuestionDto>.Failure(Error.Validation("Sualın başlığı boş ola bilməz."));

        if (string.IsNullOrWhiteSpace(dto.Content))
            return Result<LessonQuestionDto>.Failure(Error.Validation("Sualın mətni boş ola bilməz."));

        var lesson = await _context.Lessons
            .FirstOrDefaultAsync(l => l.Id == lessonId && !l.IsDeleted, ct);

        if (lesson == null)
            return Result<LessonQuestionDto>.Failure(Error.NotFound("Dərs tapılmadı."));

        if (lesson.DurationSeconds > 0 && dto.PositionSeconds > lesson.DurationSeconds)
            return Result<LessonQuestionDto>.Failure(Error.Validation(
                "LessonQa.PositionOutOfRange", "Video saniyəsi dərsin müddətindən böyük ola bilməz."));

        if (studentId != Guid.Empty)
        {
            var courseId = await _context.Modules
                .Where(m => m.Id == lesson.ModuleId && !m.IsDeleted)
                .Select(m => (Guid?)m.CourseId)
                .FirstOrDefaultAsync(ct);

            if (courseId.HasValue)
            {
                var hasAccess = await CanAccessLessonQaAsync(courseId.Value, studentId, isAdmin, ct);
                if (!hasAccess)
                    return Result<LessonQuestionDto>.Failure(Error.Forbidden("LessonQa.Forbidden", "Bu dərsin sual-cavab bölməsində sual vermək üçün kursa aktiv qeydiyyatınız və ya tədris səlahiyyətiniz olmalıdır."));
            }
        }

        var question = new LessonQuestion
        {
            LessonId = lessonId,
            StudentId = studentId,
            Title = dto.Title.Trim(),
            Content = dto.Content.Trim(),
            PositionSeconds = dto.PositionSeconds,
            IsResolved = false
        };

        _context.LessonQuestions.Add(question);
        await _context.SaveChangesAsync(ct);

        var student = await _userLookup.GetUserByIdAsync(studentId, ct);

        var resultDto = new LessonQuestionDto(
            question.Id,
            question.LessonId,
            question.StudentId,
            student?.FullName,
            question.Title,
            question.Content,
            question.PositionSeconds,
            question.IsResolved,
            0,
            question.CreatedAtUtc,
            Array.Empty<LessonAnswerDto>()
        );

        return Result<LessonQuestionDto>.Success(resultDto);
    }

    public async Task<Result<LessonAnswerDto>> AnswerQuestionAsync(
        Guid questionId,
        Guid authorId,
        bool isInstructor,
        CreateLessonAnswerDto dto,
        bool isAdmin = false,
        CancellationToken ct = default)
    {
        if (!isInstructor && !isAdmin)
            return Result<LessonAnswerDto>.Failure(Error.Forbidden("LessonQa.InstructorOnly", "Suallara yalnız müəllim, təlimçi və ya admin cavab yaza bilər."));

        if (string.IsNullOrWhiteSpace(dto.Content))
            return Result<LessonAnswerDto>.Failure(Error.Validation("Cavabın mətni boş ola bilməz."));

        var question = await _context.LessonQuestions
            .FirstOrDefaultAsync(q => q.Id == questionId, ct);

        if (question == null)
            return Result<LessonAnswerDto>.Failure(Error.NotFound("Sual tapılmadı."));

        var lesson = await _context.Lessons
            .FirstOrDefaultAsync(l => l.Id == question.LessonId && !l.IsDeleted, ct);

        if (lesson != null && authorId != Guid.Empty)
        {
            var courseId = await _context.Modules
                .Where(m => m.Id == lesson.ModuleId && !m.IsDeleted)
                .Select(m => (Guid?)m.CourseId)
                .FirstOrDefaultAsync(ct);

            if (courseId.HasValue)
            {
                var hasAccess = await CanAccessLessonQaAsync(courseId.Value, authorId, isAdmin, ct);
                if (!hasAccess)
                    return Result<LessonAnswerDto>.Failure(Error.Forbidden("LessonQa.Forbidden", "Bu dərsin sualına cavab yazmaq üçün kursa aktiv qeydiyyatınız və ya tədris səlahiyyətiniz olmalıdır."));
            }
        }

        var answer = new LessonAnswer
        {
            QuestionId = questionId,
            AuthorId = authorId,
            Content = dto.Content.Trim(),
            IsInstructorAnswer = isInstructor
        };

        _context.LessonAnswers.Add(answer);
        await _context.SaveChangesAsync(ct);

        // Əgər cavab verən sualın müəllifi deyilsə, tələbəyə bildiriş göndər
        if (authorId != question.StudentId)
        {
            try
            {
                var roleName = isInstructor ? "Müəllim" : "İstifadəçi";
                await _notificationService.CreateNotificationAsync(new CreateNotificationDto(
                    UserId: question.StudentId,
                    Title: "Sualınıza yeni cavab verildi",
                    Message: $"{roleName} sizin \"{question.Title}\" sualınıza cavab yazdı.",
                    Type: NotificationType.LessonQa,
                    TargetUrl: $"/portal/index.html#lesson/{question.LessonId}/qa"
                ), ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Sual cavablandıqda bildiriş yaradılarkən xəta baş verdi. QuestionId: {Id}", questionId);
            }
        }

        var author = await _userLookup.GetUserByIdAsync(authorId, ct);

        var resultDto = new LessonAnswerDto(
            answer.Id,
            answer.QuestionId,
            answer.AuthorId,
            author?.FullName,
            answer.Content,
            answer.IsInstructorAnswer,
            answer.CreatedAtUtc
        );

        return Result<LessonAnswerDto>.Success(resultDto);
    }

    public async Task<Result<bool>> ResolveQuestionAsync(
        Guid questionId,
        Guid currentUserId,
        bool isInstructor,
        bool isAdmin = false,
        CancellationToken ct = default)
    {
        var question = await _context.LessonQuestions
            .FirstOrDefaultAsync(q => q.Id == questionId, ct);

        if (question == null)
            return Result<bool>.Failure(Error.NotFound("Sual tapılmadı."));

        var lesson = await _context.Lessons
            .FirstOrDefaultAsync(l => l.Id == question.LessonId && !l.IsDeleted, ct);

        if (lesson != null && currentUserId != Guid.Empty)
        {
            var courseId = await _context.Modules
                .Where(m => m.Id == lesson.ModuleId && !m.IsDeleted)
                .Select(m => (Guid?)m.CourseId)
                .FirstOrDefaultAsync(ct);

            if (courseId.HasValue)
            {
                var hasAccess = await CanAccessLessonQaAsync(courseId.Value, currentUserId, isAdmin, ct);
                if (!hasAccess)
                    return Result<bool>.Failure(Error.Forbidden("LessonQa.Forbidden", "Bu dərsin sualını idarə etmək üçün icazəniz yoxdur."));
            }
        }

        if (!isAdmin && !isInstructor && question.StudentId != currentUserId)
            return Result<bool>.Failure(Error.Forbidden("LessonQa.Forbidden", "Yalnız sualı verən tələbə və ya müəllim sualı həll edilmiş kimi qeyd edə bilər."));

        question.IsResolved = !question.IsResolved;
        await _context.SaveChangesAsync(ct);

        return Result<bool>.Success(question.IsResolved);
    }
}
