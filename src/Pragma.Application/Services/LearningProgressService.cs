using Microsoft.EntityFrameworkCore;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Progress;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;

namespace Pragma.Application.Services;

public class LearningProgressService : ILearningProgressService
{
    private readonly IAppDbContext _context;
    private readonly ICurrentUserService _currentUserService;
    private readonly ICourseAccessService _accessService;
    private readonly ILessonGatingService? _gating;
    private readonly IGamificationService? _gamification;
    private readonly ICertificateService? _certificates;
    private readonly ICourseCompletionMailer? _completionMailer;

    public LearningProgressService(
        IAppDbContext context,
        ICurrentUserService currentUserService,
        ICourseAccessService accessService,
        ILessonGatingService? gating = null,
        IGamificationService? gamification = null,
        ICertificateService? certificates = null,
        ICourseCompletionMailer? completionMailer = null)
    {
        _certificates = certificates;
        _completionMailer = completionMailer;
        _context = context;
        _currentUserService = currentUserService;
        _accessService = accessService;
        _gating = gating;
        _gamification = gamification;
    }

    public async Task<Result<LessonProgressDto>> UpdateVideoPositionAsync(
        Guid lessonId,
        UpdateVideoPositionRequestDto dto,
        CancellationToken ct = default)
    {
        var studentId = _currentUserService.UserId;
        if (!studentId.HasValue)
            return Result<LessonProgressDto>.Failure(Error.Unauthorized("İstifadəçi autentifikasiyadan keçməyib."));

        var canAccess = await _accessService.CanAccessLessonAsync(lessonId, studentId, ct);
        if (!canAccess)
            return Result<LessonProgressDto>.Failure(Error.Forbidden("Bu dərsə baxmaq icazəniz yoxdur."));

        var lockGate = _gating == null ? null : await _gating.GetLockAsync(lessonId, studentId.Value, ct);
        if (lockGate != null)
            return Result<LessonProgressDto>.Failure(Error.Forbidden("Lesson.Locked", _gating!.DescribeLock(lockGate)));

        var lesson = await _context.Lessons
            .AsNoTracking()
            .Include(l => l.Module)
            .FirstOrDefaultAsync(l => l.Id == lessonId && !l.IsDeleted, ct);

        if (lesson == null)
            return Result<LessonProgressDto>.Failure(Error.NotFound("Dərs tapılmadı."));

        var progress = await _context.LessonProgresses
            .FirstOrDefaultAsync(p => p.StudentId == studentId.Value && p.LessonId == lessonId && !p.IsDeleted, ct);

        if (progress == null)
        {
            progress = new LessonProgress
            {
                StudentId = studentId.Value,
                LessonId = lessonId,
                LastPositionSeconds = dto.CurrentPositionSeconds,
                MaxPositionSeconds = dto.CurrentPositionSeconds,
                IsCompleted = false
            };
            _context.LessonProgresses.Add(progress);
        }
        else
        {
            progress.LastPositionSeconds = dto.CurrentPositionSeconds;
            if (dto.CurrentPositionSeconds > progress.MaxPositionSeconds)
            {
                progress.MaxPositionSeconds = dto.CurrentPositionSeconds;
            }
            progress.MarkUpdated();
        }

        // 90% YouTube avto-tamamlama qaydası (quizi olan dərs yalnız quiz keçiləndə tamamlanır)
        var firstCompletion = false;
        var pendingQuiz = _gating == null ? null : await _gating.GetUnpassedLessonQuizAsync(lessonId, studentId.Value, ct);
        if (dto.DurationSeconds > 0 && !progress.IsCompleted && pendingQuiz == null)
        {
            var completionThreshold = (int)Math.Ceiling(dto.DurationSeconds * 0.90);
            if (progress.MaxPositionSeconds >= completionThreshold)
            {
                firstCompletion = progress.CompletedAtUtc == null;
                progress.IsCompleted = true;
                progress.CompletedAtUtc ??= DateTime.UtcNow;
            }
        }

        await _context.SaveChangesAsync(ct);

        // Kursun ümumi tamamlanma faizini yeniləyirik
        await RecalculateCourseProgressAsync(studentId.Value, lesson.Module!.CourseId, ct);

        if (firstCompletion && _gamification != null)
        {
            await _gamification.RecordActivityAsync(studentId.Value, ct);
        }

        return Result<LessonProgressDto>.Success(ToDto(progress));
    }

    public async Task<Result<LessonProgressDto>> ToggleLessonCompleteAsync(Guid lessonId, CancellationToken ct = default)
    {
        var studentId = _currentUserService.UserId;
        if (!studentId.HasValue)
            return Result<LessonProgressDto>.Failure(Error.Unauthorized("İstifadəçi autentifikasiyadan keçməyib."));

        var canAccess = await _accessService.CanAccessLessonAsync(lessonId, studentId, ct);
        if (!canAccess)
            return Result<LessonProgressDto>.Failure(Error.Forbidden("Bu dərsə baxmaq icazəniz yoxdur."));

        var lockGate = _gating == null ? null : await _gating.GetLockAsync(lessonId, studentId.Value, ct);
        if (lockGate != null)
            return Result<LessonProgressDto>.Failure(Error.Forbidden("Lesson.Locked", _gating!.DescribeLock(lockGate)));

        var lesson = await _context.Lessons
            .AsNoTracking()
            .Include(l => l.Module)
            .FirstOrDefaultAsync(l => l.Id == lessonId && !l.IsDeleted, ct);

        if (lesson == null)
            return Result<LessonProgressDto>.Failure(Error.NotFound("Dərs tapılmadı."));

        var progress = await _context.LessonProgresses
            .FirstOrDefaultAsync(p => p.StudentId == studentId.Value && p.LessonId == lessonId && !p.IsDeleted, ct);

        var markingComplete = progress == null || !progress.IsCompleted;
        if (markingComplete && _gating != null)
        {
            var quizGate = await _gating.GetUnpassedLessonQuizAsync(lessonId, studentId.Value, ct);
            if (quizGate != null)
                return Result<LessonProgressDto>.Failure(Error.Conflict("Lesson.QuizRequired",
                    $"Bu dərs «{quizGate.QuizTitle}» quizini ən azı {quizGate.PassingScorePercentage}% nəticə ilə keçməklə tamamlanır."));
        }

        // CompletedAtUtc ilk tamamlanma vaxtını saxlayır: geri alma onu silmir, XP yalnız ilk tamamlanmada verilir
        var firstCompletion = progress == null || (!progress.IsCompleted && progress.CompletedAtUtc == null);
        if (progress == null)
        {
            progress = new LessonProgress
            {
                StudentId = studentId.Value,
                LessonId = lessonId,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow
            };
            _context.LessonProgresses.Add(progress);
        }
        else
        {
            progress.IsCompleted = !progress.IsCompleted;
            if (progress.IsCompleted)
                progress.CompletedAtUtc ??= DateTime.UtcNow;
            progress.MarkUpdated();
        }

        await _context.SaveChangesAsync(ct);
        await RecalculateCourseProgressAsync(studentId.Value, lesson.Module!.CourseId, ct);

        if (firstCompletion && progress.IsCompleted && _gamification != null)
        {
            await _gamification.RecordActivityAsync(studentId.Value, ct);
        }

        return Result<LessonProgressDto>.Success(ToDto(progress));
    }

    public async Task<Result<ResumeCourseDto>> GetResumeStateAsync(Guid courseId, CancellationToken ct = default)
    {
        var studentId = _currentUserService.UserId;
        if (!studentId.HasValue)
            return Result<ResumeCourseDto>.Failure(Error.Unauthorized("İstifadəçi autentifikasiyadan keçməyib."));

        var course = await _context.Courses
            .AsNoTracking()
            .Include(c => c.Modules.Where(m => !m.IsDeleted).OrderBy(m => m.OrderIndex))
                .ThenInclude(m => m.Lessons.Where(l => !l.IsDeleted).OrderBy(l => l.OrderIndex))
            .FirstOrDefaultAsync(c => c.Id == courseId && !c.IsDeleted, ct);

        if (course == null)
            return Result<ResumeCourseDto>.Failure(Error.NotFound("Kurs tapılmadı."));

        var canAccess = await _accessService.CanAccessCourseAsync(courseId, studentId, isAdmin: false, ct);
        if (!canAccess)
            return Result<ResumeCourseDto>.Failure(Error.Forbidden("Bu kursa aktiv giriş icazəniz yoxdur."));

        var enrollment = await _context.Enrollments
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.StudentId == studentId.Value && e.CourseId == courseId && !e.IsDeleted, ct);

        var allLessons = course.Modules
            .SelectMany(m => m.Lessons.Select(l => new { Lesson = l, Module = m }))
            .ToList();

        if (allLessons.Count == 0)
            return Result<ResumeCourseDto>.Failure(Error.NotFound("Kursda aktiv dərs tapılmadı."));

        var lessonIds = allLessons.Select(x => x.Lesson.Id).ToList();

        var progresses = await _context.LessonProgresses
            .AsNoTracking()
            .Where(p => p.StudentId == studentId.Value && lessonIds.Contains(p.LessonId) && !p.IsDeleted)
            .ToDictionaryAsync(p => p.LessonId, ct);

        // 1. Əvvəlcə yarıda qalmış (başlanmış amma bitməmiş) dərsi axtarırıq
        var inProgressItem = allLessons.FirstOrDefault(x =>
            progresses.TryGetValue(x.Lesson.Id, out var p) && !p.IsCompleted && p.LastPositionSeconds > 0);

        // 2. Əgər yoxdursa, ilk tamamlanmamış dərsi götürürük
        var resumeItem = inProgressItem ?? allLessons.FirstOrDefault(x =>
            !progresses.TryGetValue(x.Lesson.Id, out var p) || !p.IsCompleted) ?? allLessons.First();

        var lastPos = progresses.TryGetValue(resumeItem.Lesson.Id, out var existingP) ? existingP.LastPositionSeconds : 0;

        return Result<ResumeCourseDto>.Success(new ResumeCourseDto(
            course.Id,
            course.Title,
            resumeItem.Lesson.Id,
            resumeItem.Lesson.Title,
            resumeItem.Module.Id,
            resumeItem.Module.Title,
            lastPos,
            enrollment?.ProgressPercentage ?? 0
        ));
    }

    public async Task<Result<CourseProgressSummaryDto>> GetCourseProgressAsync(Guid courseId, CancellationToken ct = default)
    {
        var studentId = _currentUserService.UserId;
        if (!studentId.HasValue)
            return Result<CourseProgressSummaryDto>.Failure(Error.Unauthorized("İstifadəçi autentifikasiyadan keçməyib."));

        var canAccess = await _accessService.CanAccessCourseAsync(courseId, studentId, isAdmin: false, ct);
        if (!canAccess)
            return Result<CourseProgressSummaryDto>.Failure(Error.Forbidden("Bu kursa aktiv giriş icazəniz yoxdur."));

        var enrollment = await _context.Enrollments
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.StudentId == studentId.Value && e.CourseId == courseId && !e.IsDeleted, ct);

        if (enrollment == null)
            return Result<CourseProgressSummaryDto>.Failure(Error.Forbidden("Bu kursa qeydiyyatınız yoxdur."));

        var lessonIds = await _context.Lessons
            .AsNoTracking()
            .Where(l => l.Module!.CourseId == courseId && !l.IsDeleted && !l.Module.IsDeleted)
            .Select(l => l.Id)
            .ToListAsync(ct);

        var completedIds = await _context.LessonProgresses
            .AsNoTracking()
            .Where(p => p.StudentId == studentId.Value && lessonIds.Contains(p.LessonId) && p.IsCompleted && !p.IsDeleted)
            .Select(p => p.LessonId)
            .ToListAsync(ct);

        var gate = _gating == null ? CourseGateState.Open : await _gating.GetCourseStateAsync(courseId, studentId.Value, ct);
        var firstLock = gate.LockedLessons.Values.FirstOrDefault();

        return Result<CourseProgressSummaryDto>.Success(new CourseProgressSummaryDto(
            courseId,
            enrollment.ProgressPercentage,
            lessonIds.Count,
            completedIds.Count,
            enrollment.IsCompleted,
            completedIds,
            gate.LockedLessons.Keys.ToList(),
            firstLock == null ? null : _gating!.DescribeLock(firstLock),
            gate.AllQuizzesPassed
        ));
    }

    public async Task MarkLessonCompletedAsync(Guid studentId, Guid lessonId, CancellationToken ct = default)
    {
        var courseId = await _context.Lessons
            .AsNoTracking()
            .Where(l => l.Id == lessonId && l.Module != null)
            .Select(l => (Guid?)l.Module!.CourseId)
            .FirstOrDefaultAsync(ct);
        if (courseId == null) return;

        var progress = await _context.LessonProgresses
            .FirstOrDefaultAsync(p => p.StudentId == studentId && p.LessonId == lessonId && !p.IsDeleted, ct);
        if (progress == null)
        {
            _context.LessonProgresses.Add(new LessonProgress { StudentId = studentId, LessonId = lessonId, IsCompleted = true, CompletedAtUtc = DateTime.UtcNow });
        }
        else if (!progress.IsCompleted)
        {
            progress.IsCompleted = true;
            progress.CompletedAtUtc ??= DateTime.UtcNow;
            progress.MarkUpdated();
        }
        else
        {
            return;
        }

        await _context.SaveChangesAsync(ct);
        await RecalculateCourseProgressAsync(studentId, courseId.Value, ct);
    }

    private static LessonProgressDto ToDto(LessonProgress progress) => new(
        progress.LessonId,
        progress.IsCompleted,
        progress.LastPositionSeconds,
        progress.MaxPositionSeconds,
        progress.IsCompleted ? progress.CompletedAtUtc : null);

    private async Task RecalculateCourseProgressAsync(Guid studentId, Guid courseId, CancellationToken ct)
    {
        var enrollment = await _context.Enrollments
            .FirstOrDefaultAsync(e => e.StudentId == studentId && e.CourseId == courseId && !e.IsDeleted, ct);

        if (enrollment == null) return;
        var wasCompleted = enrollment.IsCompleted;

        var totalLessons = await _context.Lessons
            .CountAsync(l => l.Module!.CourseId == courseId && !l.IsDeleted && !l.Module.IsDeleted, ct);

        if (totalLessons == 0)
        {
            enrollment.ProgressPercentage = 100.0;
            enrollment.IsCompleted = true;
            enrollment.CompletedAtUtc = DateTime.UtcNow;
            await _context.SaveChangesAsync(ct);
            if (!wasCompleted)
                await OnCourseCompletedAsync(studentId, courseId, ct);
            return;
        }

        var completedLessons = await _context.LessonProgresses
            .CountAsync(p => p.StudentId == studentId &&
                             p.IsCompleted &&
                             !p.IsDeleted &&
                             _context.Lessons.Any(l => l.Id == p.LessonId && l.Module!.CourseId == courseId && !l.IsDeleted), ct);

        var percentage = Math.Round((double)completedLessons / totalLessons * 100.0, 1);
        if (percentage > 100.0) percentage = 100.0;

        enrollment.ProgressPercentage = percentage;
        if (percentage >= 100.0 && !enrollment.IsCompleted)
        {
            enrollment.IsCompleted = true;
            enrollment.CompletedAtUtc = DateTime.UtcNow;
        }
        else if (percentage < 100.0 && enrollment.IsCompleted)
        {
            enrollment.IsCompleted = false;
            enrollment.CompletedAtUtc = null;
        }

        enrollment.MarkUpdated();
        await _context.SaveChangesAsync(ct);

        if (!wasCompleted && enrollment.IsCompleted)
            await OnCourseCompletedAsync(studentId, courseId, ct);
    }

    private async Task OnCourseCompletedAsync(Guid studentId, Guid courseId, CancellationToken ct)
    {
        var mode = await _context.Courses.AsNoTracking()
            .Where(c => c.Id == courseId)
            .Select(c => c.DeliveryMode)
            .FirstOrDefaultAsync(ct);
        if (mode != DeliveryMode.SelfPaced)
            return;

        var certificate = _certificates == null ? null : await _certificates.GenerateCertificateForStudentAsync(courseId, studentId, ct);
        if (_completionMailer == null)
            return;

        if (certificate is { IsSuccess: true })
            await _completionMailer.SendOnceAsync(studentId, courseId, certificate.Value.CertificateCode, certificate.Value.Type, ct);
        else
            await _completionMailer.SendOnceAsync(studentId, courseId, null, null, ct);
    }
}
