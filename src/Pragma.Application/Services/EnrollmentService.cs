using Microsoft.EntityFrameworkCore;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Enrollments;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;

namespace Pragma.Application.Services;

public class EnrollmentService : IEnrollmentService
{
    private readonly IAppDbContext _context;
    private readonly IUserLookupService? _userLookup;
    private readonly EnrollmentSettings _settings;

    public EnrollmentService(
        IAppDbContext context,
        IUserLookupService? userLookup = null,
        EnrollmentSettings? settings = null)
    {
        _context = context;
        _userLookup = userLookup;
        _settings = settings ?? new EnrollmentSettings();
    }

    public async Task<Result<EnrollmentDto>> EnrollAsync(Guid courseId, Guid studentId, CancellationToken cancellationToken = default)
    {
        var course = await _context.Courses
            .AsNoTracking()
            .Include(c => c.Category)
            .FirstOrDefaultAsync(c => c.Id == courseId, cancellationToken);

        if (course == null)
        {
            return Result<EnrollmentDto>.Failure(Error.NotFound("Course.NotFound", "Kursa qeydiyyat üçün kurs tapılmadı."));
        }

        // Yalnız dərc edilmiş (Published) kurslara qeydiyyat mümkündür
        if (course.Status != CourseStatus.Published)
        {
            return Result<EnrollmentDto>.Failure(Error.Forbidden("Enrollment.NotPublished", "Yalnız dərc olunmuş və təsdiqlənmiş kurslara qeydiyyat mümkündür."));
        }

        var studentUser = _userLookup != null
            ? await _userLookup.GetUserByIdAsync(studentId, cancellationToken)
            : null;

        // Pro kurslar yalnız aktiv Pro abunəliyi olan istifadəçilər üçündür
        if (course.IsPro && _userLookup != null)
        {
            if (studentUser == null || !studentUser.IsPro)
            {
                return Result<EnrollmentDto>.Failure(Error.Forbidden("Enrollment.ProRequired", "Bu kurs yalnız Pro üzvlər üçün nəzərdə tutulub. Zəhmət olmasa Pro planına keçid edin."));
            }
        }

        // Dublikat qeydiyyat qorunması
        var alreadyEnrolled = await _context.Enrollments
            .AsNoTracking()
            .AnyAsync(e => e.CourseId == courseId && e.StudentId == studentId, cancellationToken);

        if (alreadyEnrolled)
        {
            return Result<EnrollmentDto>.Failure(Error.Conflict("Enrollment.AlreadyEnrolled", "Siz artıq bu kursa qeydiyyatdan keçmisiniz."));
        }

        // Eyni anda aktiv (tamamlanmamış) kurs limiti (Pulsuz vs Pro)
        var isPro = studentUser?.IsPro ?? false;
        if (!isPro && _settings.FreeMaxActiveCourses > 0)
        {
            var activeCount = await _context.Enrollments
                .AsNoTracking()
                .CountAsync(e => e.StudentId == studentId && !e.IsCompleted && !e.IsDeleted, cancellationToken);

            if (activeCount >= _settings.FreeMaxActiveCourses)
            {
                return Result<EnrollmentDto>.Failure(Error.Forbidden(
                    "Enrollment.ActiveLimitReached",
                    $"Pulsuz planda eyni anda maksimum {_settings.FreeMaxActiveCourses} aktiv kursa yazıla bilərsiniz. Davam etmək üçün aktiv kurslardan birini tamamlayın və ya Pro plana keçin."));
            }
        }

        var enrollment = new Enrollment
        {
            CourseId = courseId,
            StudentId = studentId,
            ProgressPercentage = 0.0,
            IsCompleted = false,
            EnrolledAtUtc = DateTime.UtcNow
        };

        _context.Enrollments.Add(enrollment);

        // Kohort əsaslı kursa self-enroll zamanı açıq qrup varsa, tələbəni avtomatik həmin qrupa da əlavə et
        Guid? joinedCohortId = null;
        string? joinedCohortName = null;
        var noOpenCohort = false;
        if (course.DeliveryMode == DeliveryMode.Cohort)
        {
            var hasCohortEnrollment = await _context.CohortEnrollments
                .AsNoTracking()
                .AnyAsync(ce => ce.StudentId == studentId
                    && !ce.IsDeleted
                    && _context.Cohorts.Any(c => c.Id == ce.CohortId && c.CourseId == courseId && !c.IsDeleted),
                    cancellationToken);

            if (!hasCohortEnrollment)
            {
                var openCohort = await _context.Cohorts
                    .AsNoTracking()
                    .Where(c => c.CourseId == courseId
                        && !c.IsDeleted
                        && (c.Status == CohortStatus.Active || c.Status == CohortStatus.Upcoming))
                    .OrderBy(c => c.Status == CohortStatus.Active ? 0 : 1)
                    .ThenBy(c => c.StartDate)
                    .FirstOrDefaultAsync(cancellationToken);

                if (openCohort == null)
                {
                    noOpenCohort = true;
                }
                else
                {
                    joinedCohortId = openCohort.Id;
                    joinedCohortName = openCohort.Name;
                    _context.CohortEnrollments.Add(new CohortEnrollment
                    {
                        CohortId = openCohort.Id,
                        StudentId = studentId,
                        Status = CohortEnrollmentStatus.Enrolled,
                        IsProvisional = true,
                        EnrolledAtUtc = DateTime.UtcNow
                    });
                }
            }
        }

        await _context.SaveChangesAsync(cancellationToken);

        var instructorName = "Pragma Instructor";
        if (_userLookup != null && course.InstructorId != Guid.Empty)
        {
            var inst = await _userLookup.GetUserByIdAsync(course.InstructorId, cancellationToken);
            if (!string.IsNullOrWhiteSpace(inst?.FullName))
            {
                instructorName = inst.FullName;
            }
        }

        var dto = new EnrollmentDto(
            enrollment.Id,
            course.Id,
            course.Title,
            course.Slug,
            course.ThumbnailUrl,
            course.Category?.Name ?? "Ümumi",
            instructorName,
            enrollment.EnrolledAtUtc,
            enrollment.ProgressPercentage,
            enrollment.IsCompleted,
            enrollment.CompletedAtUtc,
            joinedCohortId,
            joinedCohortName,
            noOpenCohort
        );

        return Result<EnrollmentDto>.Success(dto);
    }

    public async Task<IReadOnlyCollection<EnrollmentDto>> GetMyEnrollmentsAsync(Guid studentId, string? language = null, CancellationToken cancellationToken = default)
    {
        var lang = LanguageResolutionHelper.NormalizeLanguage(language);

        var enrollments = await _context.Enrollments
            .AsNoTracking()
            .Include(e => e.Course)
                .ThenInclude(c => c!.Translations)
            .Include(e => e.Course)
                .ThenInclude(c => c!.Category)
                    .ThenInclude(cat => cat!.Translations)
            .Where(e => e.StudentId == studentId && !e.IsDeleted)
            .OrderByDescending(e => e.EnrolledAtUtc)
            .ToListAsync(cancellationToken);

        IReadOnlyDictionary<Guid, UserBasicInfoDto> instructorsById = new Dictionary<Guid, UserBasicInfoDto>();
        if (_userLookup != null && enrollments.Count > 0)
        {
            var instructorIds = enrollments
                .Where(e => e.Course != null && e.Course.InstructorId != Guid.Empty)
                .Select(e => e.Course!.InstructorId)
                .Distinct()
                .ToList();
            if (instructorIds.Count > 0)
            {
                instructorsById = await _userLookup.GetUsersByIdsAsync(instructorIds, cancellationToken);
            }
        }

        return enrollments.Select(e =>
        {
            var instructorName = e.Course != null && instructorsById.TryGetValue(e.Course.InstructorId, out var inst) && !string.IsNullOrWhiteSpace(inst.FullName)
                ? inst.FullName
                : "Pragma Instructor";

            return new EnrollmentDto(
                e.Id,
                e.CourseId,
                e.Course != null ? LanguageResolutionHelper.ResolveTitle(e.Course, lang) : string.Empty,
                e.Course != null ? e.Course.Slug : string.Empty,
                e.Course != null ? e.Course.ThumbnailUrl : null,
                e.Course != null && e.Course.Category != null ? LanguageResolutionHelper.ResolveCategoryName(e.Course.Category, lang) : "Ümumi",
                instructorName,
                e.EnrolledAtUtc,
                e.ProgressPercentage,
                e.IsCompleted,
                e.CompletedAtUtc
            );
        }).ToList();
    }

    public async Task<EnrollmentLimitsDto> GetMyLimitsAsync(Guid studentId, CancellationToken cancellationToken = default)
    {
        var isPro = false;
        if (_userLookup != null)
        {
            var user = await _userLookup.GetUserByIdAsync(studentId, cancellationToken);
            isPro = user?.IsPro ?? false;
        }

        var activeCount = await _context.Enrollments
            .AsNoTracking()
            .CountAsync(e => e.StudentId == studentId && !e.IsCompleted && !e.IsDeleted, cancellationToken);

        int? maxCourses = (!isPro && _settings.FreeMaxActiveCourses > 0) ? _settings.FreeMaxActiveCourses : null;
        int? remaining = maxCourses.HasValue ? Math.Max(0, maxCourses.Value - activeCount) : null;

        return new EnrollmentLimitsDto(isPro, activeCount, maxCourses, remaining);
    }

    public async Task<bool> IsEnrolledAsync(Guid courseId, Guid studentId, CancellationToken cancellationToken = default)
    {
        return await _context.Enrollments
            .AsNoTracking()
            .AnyAsync(e => e.CourseId == courseId && e.StudentId == studentId, cancellationToken);
    }

    public async Task<Result<EnrollmentDto>> ManageEnrollStudentAsync(Guid courseId, Guid studentId, Guid currentUserId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var course = await _context.Courses
            .Include(c => c.Category)
            .FirstOrDefaultAsync(c => c.Id == courseId, cancellationToken);

        if (course == null)
        {
            return Result<EnrollmentDto>.Failure(Error.NotFound("Course.NotFound", "Kurs tapılmadı."));
        }

        if (!isAdmin && course.InstructorId != currentUserId)
        {
            return Result<EnrollmentDto>.Failure(Error.Forbidden("Course.Forbidden", "Yalnız öz kurslarınıza tələbə əlavə edə bilərsiniz."));
        }

        var alreadyEnrolled = await _context.Enrollments
            .AnyAsync(e => e.CourseId == courseId && e.StudentId == studentId && !e.IsDeleted, cancellationToken);

        if (alreadyEnrolled)
        {
            return Result<EnrollmentDto>.Failure(Error.Conflict("Enrollment.AlreadyEnrolled", "Tələbə artıq bu kursa qeydiyyatdan keçib."));
        }

        var enrollment = new Enrollment
        {
            CourseId = courseId,
            StudentId = studentId,
            ProgressPercentage = 0.0,
            IsCompleted = false,
            EnrolledAtUtc = DateTime.UtcNow
        };

        _context.Enrollments.Add(enrollment);
        await _context.SaveChangesAsync(cancellationToken);

        var instructorName = "Pragma Instructor";
        if (_userLookup != null && course.InstructorId != Guid.Empty)
        {
            var inst = await _userLookup.GetUserByIdAsync(course.InstructorId, cancellationToken);
            if (!string.IsNullOrWhiteSpace(inst?.FullName))
            {
                instructorName = inst.FullName;
            }
        }

        var dto = new EnrollmentDto(
            enrollment.Id,
            enrollment.CourseId,
            course.Title,
            course.Slug,
            course.ThumbnailUrl,
            course.Category?.Name ?? "Ümumi",
            instructorName,
            enrollment.EnrolledAtUtc,
            enrollment.ProgressPercentage,
            enrollment.IsCompleted,
            enrollment.CompletedAtUtc
        );

        return Result<EnrollmentDto>.Success(dto);
    }

    public async Task<Result> ManageUnenrollStudentAsync(Guid courseId, Guid studentId, Guid currentUserId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var course = await _context.Courses
            .FirstOrDefaultAsync(c => c.Id == courseId, cancellationToken);

        if (course == null)
        {
            return Result.Failure(Error.NotFound("Course.NotFound", "Kurs tapılmadı."));
        }

        if (!isAdmin && course.InstructorId != currentUserId)
        {
            return Result.Failure(Error.Forbidden("Course.Forbidden", "Yalnız öz kurslarınızdan tələbə çıxara bilərsiniz."));
        }

        var enrollment = await _context.Enrollments
            .FirstOrDefaultAsync(e => e.CourseId == courseId && e.StudentId == studentId && !e.IsDeleted, cancellationToken);

        if (enrollment == null)
        {
            return Result.Failure(Error.NotFound("Enrollment.NotFound", "Tələbənin bu kursa aktiv qeydiyyatı tapılmadı."));
        }

        _context.Enrollments.Remove(enrollment);
        await _context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
