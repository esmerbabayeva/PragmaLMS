using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Courses;
using Pragma.Application.DTOs.Lessons;
using Pragma.Application.DTOs.Modules;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;

namespace Pragma.Application.Services;

public class CourseService : ICourseService
{
    private readonly IAppDbContext _context;
    private readonly ICourseAccessService _accessService;
    private readonly IValidator<CreateCourseDto> _createValidator;
    private readonly IValidator<UpdateCourseDto> _updateValidator;
    private readonly IAuditLogService? _auditLogService;
    private readonly IUserLookupService? _userLookup;

    public CourseService(
        IAppDbContext context,
        ICourseAccessService accessService,
        IValidator<CreateCourseDto> createValidator,
        IValidator<UpdateCourseDto> updateValidator,
        IAuditLogService? auditLogService = null,
        IUserLookupService? userLookup = null)
    {
        _context = context;
        _accessService = accessService;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
        _auditLogService = auditLogService;
        _userLookup = userLookup;
    }

    public Task<PagedResult<CourseSummaryDto>> GetCoursesAsync(CourseFilterDto filter, CancellationToken cancellationToken = default)
        => GetCoursesAsync(filter, null, false, cancellationToken);

    public Task<PagedResult<CourseSummaryDto>> GetCoursesAsync(CourseFilterDto filter, Guid? currentUserId, CancellationToken cancellationToken = default)
        => GetCoursesAsync(filter, currentUserId, false, cancellationToken);

    public async Task<PagedResult<CourseSummaryDto>> GetCoursesAsync(CourseFilterDto filter, Guid? currentUserId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var lang = LanguageResolutionHelper.NormalizeLanguage(filter.Language);

        var query = _context.Courses
            .AsNoTracking()
            .Include(c => c.Translations)
            .Include(c => c.Category)
                .ThenInclude(cat => cat!.Translations)
            .Include(c => c.Reviews)
            .Include(c => c.Modules)
                .ThenInclude(m => m.Lessons)
            .AsQueryable();

        if (filter.Status.HasValue)
        {
            if (isAdmin || filter.Status.Value == CourseStatus.Published)
            {
                query = query.Where(c => c.Status == filter.Status.Value);
            }
            else if (currentUserId.HasValue && currentUserId.Value != Guid.Empty)
            {
                query = query.Where(c => c.Status == filter.Status.Value && c.InstructorId == currentUserId.Value);
            }
            else
            {
                query = query.Where(c => false);
            }
        }
        else if (filter.IncludeAllStatuses)
        {
            if (!isAdmin)
            {
                if (currentUserId.HasValue && currentUserId.Value != Guid.Empty)
                {
                    query = query.Where(c => c.Status == CourseStatus.Published || c.InstructorId == currentUserId.Value);
                }
                else
                {
                    query = query.Where(c => c.Status == CourseStatus.Published);
                }
            }
        }
        else
        {
            query = query.Where(c => c.Status == CourseStatus.Published);
        }

        // Axtarış (Transliterasiya və çoxdilli axtarış)
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var searchTerms = SearchNormalizationHelper.GetSearchTerms(filter.Search);
            var term1 = searchTerms.ElementAtOrDefault(0);
            var term2 = searchTerms.ElementAtOrDefault(1);
            var term3 = searchTerms.ElementAtOrDefault(2);

            query = query.Where(c =>
                (term1 != null && (
                    c.Title.ToLower().Contains(term1) ||
                    (c.ShortDescription != null && c.ShortDescription.ToLower().Contains(term1)) ||
                    c.Translations.Any(t => t.Title.ToLower().Contains(term1) || (t.ShortDescription != null && t.ShortDescription.ToLower().Contains(term1)))
                )) ||
                (term2 != null && (
                    c.Title.ToLower().Contains(term2) ||
                    (c.ShortDescription != null && c.ShortDescription.ToLower().Contains(term2)) ||
                    c.Translations.Any(t => t.Title.ToLower().Contains(term2) || (t.ShortDescription != null && t.ShortDescription.ToLower().Contains(term2)))
                )) ||
                (term3 != null && (
                    c.Title.ToLower().Contains(term3) ||
                    (c.ShortDescription != null && c.ShortDescription.ToLower().Contains(term3)) ||
                    c.Translations.Any(t => t.Title.ToLower().Contains(term3) || (t.ShortDescription != null && t.ShortDescription.ToLower().Contains(term3)))
                ))
            );
        }

        // Kateqoriya filteri
        if (filter.CategoryId.HasValue)
        {
            query = query.Where(c => c.CategoryId == filter.CategoryId.Value);
        }

        // Səviyyə filteri
        if (filter.Level.HasValue)
        {
            query = query.Where(c => c.Level == filter.Level.Value);
        }

        // Qiymət filteri
        if (filter.IsFree.HasValue)
        {
            query = query.Where(c => c.IsFree == filter.IsFree.Value);
        }

        // Tədris modeli (DeliveryMode) filteri
        if (filter.DeliveryMode.HasValue)
        {
            query = query.Where(c => c.DeliveryMode == filter.DeliveryMode.Value);
        }

        // Pro filteri
        if (filter.IsPro.HasValue)
        {
            query = query.Where(c => c.IsPro == filter.IsPro.Value);
        }

        // Instructor filteri
        if (filter.InstructorId.HasValue)
        {
            query = query.Where(c => c.InstructorId == filter.InstructorId.Value);
        }

        // Sıralama
        query = filter.SortBy?.ToLowerInvariant() switch
        {
            "price_asc" => query.OrderBy(c => c.Price),
            "price_desc" => query.OrderByDescending(c => c.Price),
            "rating" => query.OrderByDescending(c => c.Reviews.Any() ? c.Reviews.Average(r => r.Rating) : 0),
            _ => query.OrderByDescending(c => c.CreatedAtUtc)
        };

        var totalCount = await query.CountAsync(cancellationToken);

        var pageNumber = Math.Max(1, filter.PageNumber);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);

        var coursesList = await query
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        // İstifadəçiyə aid üzvlük və giriş hüququ ümumi keşə düşmədən hər istifadəçi üçün ayrıca hesablanır
        HashSet<Guid> enrolledCourseIds = [];
        HashSet<Guid> taughtCohortCourseIds = [];
        var isProUser = false;
        if (currentUserId.HasValue && currentUserId.Value != Guid.Empty && coursesList.Count > 0)
        {
            var courseIds = coursesList.Select(c => c.Id).ToList();
            var directEnrolled = await _context.Enrollments
                .AsNoTracking()
                .Where(e => e.StudentId == currentUserId.Value && !e.IsDeleted && courseIds.Contains(e.CourseId))
                .Select(e => e.CourseId)
                .ToListAsync(cancellationToken);

            var cohortEnrolled = await _context.CohortEnrollments
                .AsNoTracking()
                .Where(ce => ce.StudentId == currentUserId.Value && !ce.IsDeleted && ce.Cohort != null && !ce.Cohort.IsDeleted && courseIds.Contains(ce.Cohort.CourseId))
                .Select(ce => ce.Cohort!.CourseId)
                .ToListAsync(cancellationToken);

            enrolledCourseIds = directEnrolled.Concat(cohortEnrolled).ToHashSet();

            taughtCohortCourseIds = (await _context.Cohorts
                .AsNoTracking()
                .Where(ch => ch.TeacherId == currentUserId.Value && !ch.IsDeleted && courseIds.Contains(ch.CourseId))
                .Select(ch => ch.CourseId)
                .ToListAsync(cancellationToken)).ToHashSet();

            if (!isAdmin && _userLookup != null)
            {
                var uInfo = await _userLookup.GetUserByIdAsync(currentUserId.Value, cancellationToken);
                isProUser = uInfo?.IsPro ?? false;
            }
        }

        IReadOnlyDictionary<Guid, UserBasicInfoDto> instructorsById = new Dictionary<Guid, UserBasicInfoDto>();
        if (_userLookup != null && coursesList.Count > 0)
        {
            var instructorIds = coursesList.Select(c => c.InstructorId).Where(id => id != Guid.Empty).Distinct().ToList();
            if (instructorIds.Count > 0)
            {
                instructorsById = await _userLookup.GetUsersByIdsAsync(instructorIds, cancellationToken);
            }
        }

        var courses = coursesList.Select(c =>
        {
            var isEnrolled = enrolledCourseIds.Contains(c.Id);
            var hasAccess = isAdmin || (currentUserId.HasValue && currentUserId.Value != Guid.Empty && (
                c.InstructorId == currentUserId.Value ||
                taughtCohortCourseIds.Contains(c.Id) ||
                (isEnrolled && (!c.IsPro || isProUser))));
            var instructorName = instructorsById.TryGetValue(c.InstructorId, out var inst) && !string.IsNullOrWhiteSpace(inst.FullName)
                ? inst.FullName
                : "Pragma Instructor";

            return new CourseSummaryDto(
                c.Id,
                LanguageResolutionHelper.ResolveTitle(c, lang),
                c.Slug,
                LanguageResolutionHelper.ResolveShortDescription(c, lang),
                c.ThumbnailUrl,
                c.Price,
                c.IsFree,
                c.Level,
                c.Status,
                c.CategoryId,
                LanguageResolutionHelper.ResolveCategoryName(c.Category, lang),
                c.InstructorId,
                instructorName,
                c.Reviews.Any() ? Math.Round(c.Reviews.Average(r => r.Rating), 1) : 0.0,
                c.Reviews.Count,
                c.Modules.SelectMany(m => m.Lessons).Count(),
                c.Modules.SelectMany(m => m.Lessons).Sum(l => l.DurationSeconds) / 60,
                c.CreatedAtUtc,
                c.Status == CourseStatus.Published,
                c.Translations.Select(t => new CourseTranslationDto(t.Language, t.Title, t.ShortDescription, t.Description)).ToList(),
                c.DeliveryMode,
                c.IsPro,
                isEnrolled,
                hasAccess
            );
        }).ToList();

        return new PagedResult<CourseSummaryDto>(courses, totalCount, pageNumber, pageSize);
    }

    public Task<Result<CourseDetailDto>> GetCourseByIdAsync(Guid id, string? language = null, CancellationToken cancellationToken = default)
        => GetCourseByIdAsync(id, language, null, false, cancellationToken);

    public Task<Result<CourseDetailDto>> GetCourseByIdAsync(Guid id, string? language, Guid? currentUserId, CancellationToken cancellationToken = default)
        => GetCourseByIdAsync(id, language, currentUserId, false, cancellationToken);

    public async Task<Result<CourseDetailDto>> GetCourseByIdAsync(Guid id, string? language, Guid? currentUserId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var lang = LanguageResolutionHelper.NormalizeLanguage(language);

        var course = await _context.Courses
            .AsNoTracking()
            .Include(c => c.Translations)
            .Include(c => c.Category)
                .ThenInclude(cat => cat!.Translations)
            .Include(c => c.Reviews)
            .Include(c => c.Enrollments)
            .Include(c => c.Modules.OrderBy(m => m.OrderIndex))
            .ThenInclude(m => m.Lessons.OrderBy(l => l.OrderIndex))
            .ThenInclude(l => l.Quiz)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

        if (course == null)
        {
            var cohort = await _context.Cohorts
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted, cancellationToken);
            if (cohort != null && cohort.CourseId != Guid.Empty)
            {
                course = await _context.Courses
                    .AsNoTracking()
                    .Include(c => c.Translations)
                    .Include(c => c.Category)
                        .ThenInclude(cat => cat!.Translations)
                    .Include(c => c.Reviews)
                    .Include(c => c.Enrollments)
                    .Include(c => c.Modules.OrderBy(m => m.OrderIndex))
                    .ThenInclude(m => m.Lessons.OrderBy(l => l.OrderIndex))
                    .ThenInclude(l => l.Quiz)
                    .FirstOrDefaultAsync(c => c.Id == cohort.CourseId, cancellationToken);
            }
        }

        if (course == null)
        {
            return Result<CourseDetailDto>.Failure(Error.NotFound("Course.NotFound", "Axtarılan kurs tapılmadı."));
        }

        return await BuildCourseDetailAsync(course, lang, currentUserId, isAdmin, cancellationToken);
    }

    public Task<Result<CourseDetailDto>> GetCourseBySlugAsync(string slug, string? language = null, CancellationToken cancellationToken = default)
        => GetCourseBySlugAsync(slug, language, null, false, cancellationToken);

    public Task<Result<CourseDetailDto>> GetCourseBySlugAsync(string slug, string? language, Guid? currentUserId, CancellationToken cancellationToken = default)
        => GetCourseBySlugAsync(slug, language, currentUserId, false, cancellationToken);

    public async Task<Result<CourseDetailDto>> GetCourseBySlugAsync(string slug, string? language, Guid? currentUserId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var lang = LanguageResolutionHelper.NormalizeLanguage(language);

        var course = await _context.Courses
            .AsNoTracking()
            .Include(c => c.Translations)
            .Include(c => c.Category)
                .ThenInclude(cat => cat!.Translations)
            .Include(c => c.Reviews)
            .Include(c => c.Enrollments)
            .Include(c => c.Modules.OrderBy(m => m.OrderIndex))
            .ThenInclude(m => m.Lessons.OrderBy(l => l.OrderIndex))
            .ThenInclude(l => l.Quiz)
            .FirstOrDefaultAsync(c => c.Slug == slug.ToLowerInvariant(), cancellationToken);

        if (course == null)
        {
            return Result<CourseDetailDto>.Failure(Error.NotFound("Course.NotFound", "Axtarılan kurs tapılmadı."));
        }

        return await BuildCourseDetailAsync(course, lang, currentUserId, isAdmin, cancellationToken);
    }

    private async Task<Result<CourseDetailDto>> BuildCourseDetailAsync(
        Course course, string lang, Guid? currentUserId, bool isAdmin, CancellationToken cancellationToken)
    {
        if (course.Status != CourseStatus.Published &&
            !isAdmin &&
            (!currentUserId.HasValue || course.InstructorId != currentUserId.Value))
        {
            return Result<CourseDetailDto>.Failure(Error.NotFound("Course.NotFound", "Axtarılan kurs tapılmadı."));
        }

        var isEnrolled = false;
        var hasAccess = isAdmin;
        if (currentUserId.HasValue && currentUserId.Value != Guid.Empty)
        {
            var uid = currentUserId.Value;
            isEnrolled = course.Enrollments.Any(e => e.StudentId == uid && !e.IsDeleted)
                || await _context.CohortEnrollments
                    .AsNoTracking()
                    .AnyAsync(ce => ce.StudentId == uid && !ce.IsDeleted && ce.Cohort != null && !ce.Cohort.IsDeleted && ce.Cohort.CourseId == course.Id, cancellationToken);

            if (!hasAccess)
            {
                hasAccess = await _accessService.CanAccessCourseAsync(course.Id, uid, isAdmin: false, cancellationToken);
            }
        }

        var instructorName = "Pragma Instructor";
        if (_userLookup != null && course.InstructorId != Guid.Empty)
        {
            var instructorInfo = await _userLookup.GetUserByIdAsync(course.InstructorId, cancellationToken);
            if (!string.IsNullOrWhiteSpace(instructorInfo?.FullName))
            {
                instructorName = instructorInfo.FullName;
            }
        }

        return Result<CourseDetailDto>.Success(MapToDetailDto(course, lang, isEnrolled, hasAccess, instructorName));
    }

    public async Task<Result<Guid>> CreateCourseAsync(CreateCourseDto dto, Guid instructorId, CancellationToken cancellationToken = default)
    {
        if (_userLookup != null && await _userLookup.IsPendingInstructorAsync(instructorId, cancellationToken))
        {
            return Result<Guid>.Failure(Error.Forbidden("Instructor.PendingApproval", "Müəllim hesabınız admin təsdiqini gözləyir. Təsdiqdən sonra kurs yarada bilərsiniz."));
        }

        var validation = await _createValidator.ValidateAsync(dto, cancellationToken);
        if (!validation.IsValid)
        {
            return Result<Guid>.Failure(Error.Validation("Course.Validation", string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));
        }

        var categoryExists = await _context.Categories.AnyAsync(c => c.Id == dto.CategoryId, cancellationToken);
        if (!categoryExists)
        {
            return Result<Guid>.Failure(Error.NotFound("Category.NotFound", "Seçilmiş kateqoriya tapılmadı."));
        }

        var slug = GenerateSlug(dto.Title);
        if (await _context.Courses.AnyAsync(c => c.Slug == slug, cancellationToken))
        {
            slug = $"{slug}-{Guid.NewGuid().ToString()[..6]}";
        }

        var course = new Course
        {
            Title = dto.Title.Trim(),
            Slug = slug,
            ShortDescription = dto.ShortDescription,
            Description = dto.Description,
            ThumbnailUrl = dto.ThumbnailUrl,
            Price = dto.IsFree ? 0 : dto.Price,
            IsFree = dto.IsFree,
            Level = dto.Level,
            Status = CourseStatus.Draft,
            CategoryId = dto.CategoryId,
            InstructorId = instructorId,
            DeliveryMode = dto.DeliveryMode,
            IsPro = dto.IsPro
        };

        // Çoxdilli tərcümələrin əlavə olunması (AZ məcburi, EN/RU ixtiyari)
        var hasAzTranslation = false;
        if (dto.Translations != null && dto.Translations.Count > 0)
        {
            foreach (var t in dto.Translations)
            {
                if (string.IsNullOrWhiteSpace(t.Title)) continue;
                var tLang = LanguageResolutionHelper.NormalizeLanguage(t.Language);
                if (tLang == "az") hasAzTranslation = true;

                course.Translations.Add(new CourseTranslation
                {
                    CourseId = course.Id,
                    Language = tLang,
                    Title = t.Title.Trim(),
                    ShortDescription = t.ShortDescription,
                    Description = t.Description
                });
            }
        }

        if (!hasAzTranslation)
        {
            course.Translations.Add(new CourseTranslation
            {
                CourseId = course.Id,
                Language = "az",
                Title = dto.Title.Trim(),
                ShortDescription = dto.ShortDescription,
                Description = dto.Description
            });
        }

        _context.Courses.Add(course);
        await _context.SaveChangesAsync(cancellationToken);

        return Result<Guid>.Success(course.Id);
    }

    public async Task<Result> UpdateCourseAsync(Guid id, UpdateCourseDto dto, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var validation = await _updateValidator.ValidateAsync(dto, cancellationToken);
        if (!validation.IsValid)
        {
            return Result.Failure(Error.Validation("Course.Validation", string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));
        }

        var course = await _context.Courses
            .Include(c => c.Translations)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

        if (course == null)
        {
            return Result.Failure(Error.NotFound("Course.NotFound", "Kurs tapılmadı."));
        }

        var canManage = await _accessService.CanManageCourseAsync(id, userId, isAdmin, cancellationToken);
        if (!canManage)
        {
            return Result.Failure(Error.Forbidden("Course.Forbidden", "Bu kursu redaktə etmək icazəniz yoxdur."));
        }

        if (dto.Status == CourseStatus.Published && course.Status != CourseStatus.Published)
        {
            var hasLessons = await _context.Modules
                .AnyAsync(m => m.CourseId == id && !m.IsDeleted && m.Lessons.Any(l => !l.IsDeleted), cancellationToken);
            if (!hasLessons)
            {
                return Result.Failure(Error.Conflict("Course.EmptyCourseCannotBePublished", "Fəsilsiz və ya dərssiz boş kurs dərc edilə bilməz. Əvvəlcə ən azı bir fəsil və dərs əlavə edin."));
            }
        }

        if (course.DeliveryMode == DeliveryMode.Cohort && dto.DeliveryMode != DeliveryMode.Cohort
            && await _context.Cohorts.AnyAsync(c => c.CourseId == id && !c.IsDeleted, cancellationToken))
        {
            return Result.Failure(Error.Conflict("Course.DeliveryModeLocked", "Kohortu olan kursun tədris modeli 'Cohort'dan dəyişdirilə bilməz."));
        }

        course.Title = dto.Title.Trim();
        course.ShortDescription = dto.ShortDescription;
        course.Description = dto.Description;
        course.ThumbnailUrl = dto.ThumbnailUrl;
        course.Price = dto.IsFree ? 0 : dto.Price;
        course.IsFree = dto.IsFree;
        course.Level = dto.Level;
        course.CategoryId = dto.CategoryId;
        course.Status = dto.Status;
        course.DeliveryMode = dto.DeliveryMode;
        course.IsPro = dto.IsPro;

        // Tərcümələrin yenilənməsi
        if (dto.Translations != null)
        {
            foreach (var t in dto.Translations)
            {
                if (string.IsNullOrWhiteSpace(t.Title)) continue;
                var tLang = LanguageResolutionHelper.NormalizeLanguage(t.Language);
                var existing = course.Translations.FirstOrDefault(tr => tr.Language.Equals(tLang, StringComparison.OrdinalIgnoreCase));
                if (existing != null)
                {
                    existing.Title = t.Title.Trim();
                    existing.ShortDescription = t.ShortDescription;
                    existing.Description = t.Description;
                }
                else
                {
                    course.Translations.Add(new CourseTranslation
                    {
                        CourseId = course.Id,
                        Language = tLang,
                        Title = t.Title.Trim(),
                        ShortDescription = t.ShortDescription,
                        Description = t.Description
                    });
                }
            }
        }

        // AZ tərcüməsini əsas sahə ilə sinxron saxla
        var az = course.Translations.FirstOrDefault(t => t.Language == "az");
        if (az != null)
        {
            az.Title = course.Title;
            az.ShortDescription = course.ShortDescription;
            az.Description = course.Description;
        }

        await _context.SaveChangesAsync(cancellationToken);

        if (_auditLogService != null)
        {
            var userInfo = _userLookup != null
                ? await _userLookup.GetUserByIdAsync(userId, cancellationToken)
                : null;
            await _auditLogService.LogAsync(
                userId,
                userInfo?.Email,
                "CourseUpdated",
                "Course",
                course.Id.ToString(),
                $"Kurs yeniləndi: {course.Title} (Status: {course.Status}, Qiymət: {(course.IsFree ? "Pulsuz" : course.Price.ToString("0.00"))})",
                null,
                cancellationToken);
        }

        return Result.Success();
    }

    public async Task<Result> DeleteCourseAsync(Guid id, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var course = await _context.Courses.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (course == null)
        {
            return Result.Failure(Error.NotFound("Course.NotFound", "Kurs tapılmadı."));
        }

        var canManage = await _accessService.CanManageCourseAsync(id, userId, isAdmin, cancellationToken);
        if (!canManage)
        {
            return Result.Failure(Error.Forbidden("Course.Forbidden", "Bu kursu silmək icazəniz yoxdur."));
        }

        var hasActiveCohorts = await _context.Cohorts
            .AnyAsync(c => c.CourseId == id && !c.IsDeleted && (c.Status == CohortStatus.Active || c.Status == CohortStatus.Upcoming), cancellationToken);
        if (hasActiveCohorts)
        {
            return Result.Failure(Error.Conflict("Course.HasActiveCohorts", "Aktiv və ya planlaşdırılmış kohortu olan kurs silinə bilməz."));
        }

        var hasEnrolledStudents = await _context.Enrollments
            .AnyAsync(e => e.CourseId == id && !e.IsDeleted, cancellationToken);
        if (hasEnrolledStudents)
        {
            return Result.Failure(Error.Conflict("Course.HasEnrolledStudents", "Qeydiyyatlı tələbəsi olan kurs silinə bilməz."));
        }

        course.MarkDeleted();
        await _context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    public async Task<Result> PublishCourseAsync(Guid courseId, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var course = await _context.Courses.FirstOrDefaultAsync(c => c.Id == courseId, cancellationToken);
        if (course == null)
        {
            return Result.Failure(Error.NotFound("Course.NotFound", "Kurs tapılmadı."));
        }

        var canManage = await _accessService.CanManageCourseAsync(courseId, userId, isAdmin, cancellationToken);
        if (!canManage)
        {
            return Result.Failure(Error.Forbidden("Course.Forbidden", "Bu kursu dərc etmək icazəniz yoxdur."));
        }

        var hasLessons = await _context.Modules
            .AnyAsync(m => m.CourseId == courseId && !m.IsDeleted && m.Lessons.Any(l => !l.IsDeleted), cancellationToken);
        if (!hasLessons)
        {
            return Result.Failure(Error.Conflict("Course.EmptyCourseCannotBePublished", "Fəsilsiz və ya dərssiz boş kurs dərc edilə bilməz. Əvvəlcə ən azı bir fəsil və dərs əlavə edin."));
        }

        var previousStatus = course.Status;
        course.Status = CourseStatus.Published;
        await _context.SaveChangesAsync(cancellationToken);

        if (_auditLogService != null)
        {
            await _auditLogService.LogAsync(
                userId,
                null,
                "CoursePublished",
                "Course",
                course.Id.ToString(),
                $"Kurs dərc edildi ({previousStatus} → Published): {course.Title}",
                cancellationToken: cancellationToken);
        }

        return Result.Success();
    }

    public async Task<Result> UnpublishCourseAsync(Guid courseId, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var course = await _context.Courses.FirstOrDefaultAsync(c => c.Id == courseId, cancellationToken);
        if (course == null)
        {
            return Result.Failure(Error.NotFound("Course.NotFound", "Kurs tapılmadı."));
        }

        var canManage = await _accessService.CanManageCourseAsync(courseId, userId, isAdmin, cancellationToken);
        if (!canManage)
        {
            return Result.Failure(Error.Forbidden("Course.Forbidden", "Bu kursu qaralamaya qaytarmaq icazəniz yoxdur."));
        }

        var previousStatus = course.Status;
        course.Status = CourseStatus.Draft;
        await _context.SaveChangesAsync(cancellationToken);

        if (_auditLogService != null)
        {
            await _auditLogService.LogAsync(
                userId,
                null,
                "CourseUnpublished",
                "Course",
                course.Id.ToString(),
                $"Kurs qaralamaya qaytarıldı ({previousStatus} → Draft): {course.Title}",
                cancellationToken: cancellationToken);
        }

        return Result.Success();
    }

    public async Task<Result> ReorderModulesAsync(Guid courseId, ReorderItemsRequestDto dto, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var canManage = await _accessService.CanManageCourseAsync(courseId, userId, isAdmin, cancellationToken);
        if (!canManage)
        {
            return Result.Failure(Error.Forbidden("Course.Forbidden", "Bu kursun modullarını nizamlamaq icazəniz yoxdur."));
        }

        var modules = await _context.Modules.Where(m => m.CourseId == courseId).ToListAsync(cancellationToken);
        foreach (var item in dto.Items)
        {
            var module = modules.FirstOrDefault(m => m.Id == item.Id);
            if (module != null)
            {
                module.OrderIndex = item.OrderIndex;
            }
        }

        await _context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private static CourseDetailDto MapToDetailDto(Course course, string language, bool isEnrolled = false, bool hasAccess = false, string instructorName = "Pragma Instructor")
    {
        var modules = course.Modules.OrderBy(m => m.OrderIndex).Select(m => new ModuleDto(
            m.Id,
            m.CourseId,
            m.Title,
            m.Description,
            m.OrderIndex,
            m.Lessons.OrderBy(l => l.OrderIndex).Select(l => new LessonSummaryDto(
                l.Id,
                l.ModuleId,
                l.Title,
                l.OrderIndex,
                l.Type,
                l.DurationSeconds,
                l.IsPreview,
                l.Quiz != null,
                l.Quiz?.Id
            )).ToList()
        )).ToList();

        var avgRating = course.Reviews.Any() ? Math.Round(course.Reviews.Average(r => r.Rating), 1) : 0.0;

        return new CourseDetailDto(
            course.Id,
            LanguageResolutionHelper.ResolveTitle(course, language),
            course.Slug,
            LanguageResolutionHelper.ResolveShortDescription(course, language),
            LanguageResolutionHelper.ResolveDescription(course, language),
            course.ThumbnailUrl,
            course.Price,
            course.IsFree,
            course.Level,
            course.Status,
            course.CategoryId,
            LanguageResolutionHelper.ResolveCategoryName(course.Category, language),
            course.InstructorId,
            instructorName,
            avgRating,
            course.Reviews.Count,
            course.Enrollments.Count,
            modules,
            course.CreatedAtUtc,
            course.Translations.Select(t => new CourseTranslationDto(t.Language, t.Title, t.ShortDescription, t.Description)).ToList(),
            course.DeliveryMode,
            course.IsPro,
            isEnrolled,
            hasAccess
        );
    }

    public async Task<Result<Guid>> CreateModuleAsync(Guid courseId, CreateModuleDto dto, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var canManage = await _accessService.CanManageCourseAsync(courseId, userId, isAdmin, cancellationToken);
        if (!canManage)
        {
            return Result<Guid>.Failure(Error.Forbidden("Course.Forbidden", "Bu kursa fəsil əlavə etmək icazəniz yoxdur."));
        }

        if (string.IsNullOrWhiteSpace(dto.Title))
        {
            return Result<Guid>.Failure(Error.Validation("Module.TitleRequired", "Fəslin adı mütləq daxil edilməlidir."));
        }

        var course = await _context.Courses.FirstOrDefaultAsync(c => c.Id == courseId && !c.IsDeleted, cancellationToken);
        if (course == null)
        {
            return Result<Guid>.Failure(Error.NotFound("Course.NotFound", "Kurs tapılmadı."));
        }

        var module = new Module
        {
            CourseId = courseId,
            Title = dto.Title.Trim(),
            Description = dto.Description,
            OrderIndex = dto.OrderIndex
        };

        _context.Modules.Add(module);
        await _context.SaveChangesAsync(cancellationToken);
        return Result<Guid>.Success(module.Id);
    }

    public async Task<Result> UpdateModuleAsync(Guid courseId, Guid moduleId, UpdateModuleDto dto, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var canManage = await _accessService.CanManageCourseAsync(courseId, userId, isAdmin, cancellationToken);
        if (!canManage)
        {
            return Result.Failure(Error.Forbidden("Course.Forbidden", "Bu kursun fəslini redaktə etmək icazəniz yoxdur."));
        }

        if (string.IsNullOrWhiteSpace(dto.Title))
        {
            return Result.Failure(Error.Validation("Module.TitleRequired", "Fəslin adı mütləq daxil edilməlidir."));
        }

        var module = await _context.Modules.FirstOrDefaultAsync(m => m.Id == moduleId && m.CourseId == courseId && !m.IsDeleted, cancellationToken);
        if (module == null)
        {
            return Result.Failure(Error.NotFound("Module.NotFound", "Fəsil tapılmadı."));
        }

        module.Title = dto.Title.Trim();
        module.Description = dto.Description;
        module.OrderIndex = dto.OrderIndex;

        await _context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> DeleteModuleAsync(Guid courseId, Guid moduleId, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var canManage = await _accessService.CanManageCourseAsync(courseId, userId, isAdmin, cancellationToken);
        if (!canManage)
        {
            return Result.Failure(Error.Forbidden("Course.Forbidden", "Bu kursun fəslini silmək icazəniz yoxdur."));
        }

        var module = await _context.Modules
            .Include(m => m.Lessons)
            .FirstOrDefaultAsync(m => m.Id == moduleId && m.CourseId == courseId && !m.IsDeleted, cancellationToken);
        if (module == null)
        {
            return Result.Failure(Error.NotFound("Module.NotFound", "Fəsil tapılmadı."));
        }

        module.MarkDeleted();
        foreach (var lesson in module.Lessons)
        {
            lesson.MarkDeleted();
        }

        await _context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<Guid>> CreateLessonAsync(Guid courseId, Guid moduleId, CreateLessonDto dto, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var canManage = await _accessService.CanManageCourseAsync(courseId, userId, isAdmin, cancellationToken);
        if (!canManage)
        {
            return Result<Guid>.Failure(Error.Forbidden("Course.Forbidden", "Bu fəslə dərs əlavə etmək icazəniz yoxdur."));
        }

        if (string.IsNullOrWhiteSpace(dto.Title))
        {
            return Result<Guid>.Failure(Error.Validation("Lesson.TitleRequired", "Dərsin adı mütləq daxil edilməlidir."));
        }

        var module = await _context.Modules.FirstOrDefaultAsync(m => m.Id == moduleId && m.CourseId == courseId && !m.IsDeleted, cancellationToken);
        if (module == null)
        {
            return Result<Guid>.Failure(Error.NotFound("Module.NotFound", "Fəsil tapılmadı."));
        }

        var lesson = new Lesson
        {
            ModuleId = moduleId,
            Title = dto.Title.Trim(),
            Type = dto.Type,
            Content = dto.Content,
            VideoUrl = dto.VideoUrl,
            DurationSeconds = dto.DurationSeconds,
            IsPreview = dto.IsPreview,
            OrderIndex = dto.OrderIndex
        };

        _context.Lessons.Add(lesson);
        await _context.SaveChangesAsync(cancellationToken);
        return Result<Guid>.Success(lesson.Id);
    }

    public async Task<Result> UpdateLessonAsync(Guid courseId, Guid moduleId, Guid lessonId, UpdateLessonDto dto, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var canManage = await _accessService.CanManageCourseAsync(courseId, userId, isAdmin, cancellationToken);
        if (!canManage)
        {
            return Result.Failure(Error.Forbidden("Course.Forbidden", "Bu dərsi redaktə etmək icazəniz yoxdur."));
        }

        if (string.IsNullOrWhiteSpace(dto.Title))
        {
            return Result.Failure(Error.Validation("Lesson.TitleRequired", "Dərsin adı mütləq daxil edilməlidir."));
        }

        var lesson = await _context.Lessons
            .Include(l => l.Module)
            .FirstOrDefaultAsync(l => l.Id == lessonId && l.ModuleId == moduleId && !l.IsDeleted && l.Module != null && l.Module.CourseId == courseId, cancellationToken);
        if (lesson == null)
        {
            return Result.Failure(Error.NotFound("Lesson.NotFound", "Dərs tapılmadı."));
        }

        lesson.Title = dto.Title.Trim();
        lesson.Type = dto.Type;
        lesson.Content = dto.Content;
        lesson.VideoUrl = dto.VideoUrl;
        lesson.DurationSeconds = dto.DurationSeconds;
        lesson.IsPreview = dto.IsPreview;
        lesson.OrderIndex = dto.OrderIndex;

        await _context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> DeleteLessonAsync(Guid courseId, Guid moduleId, Guid lessonId, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var canManage = await _accessService.CanManageCourseAsync(courseId, userId, isAdmin, cancellationToken);
        if (!canManage)
        {
            return Result.Failure(Error.Forbidden("Course.Forbidden", "Bu dərsi silmək icazəniz yoxdur."));
        }

        var lesson = await _context.Lessons
            .Include(l => l.Module)
            .FirstOrDefaultAsync(l => l.Id == lessonId && l.ModuleId == moduleId && !l.IsDeleted && l.Module != null && l.Module.CourseId == courseId, cancellationToken);
        if (lesson == null)
        {
            return Result.Failure(Error.NotFound("Lesson.NotFound", "Dərs tapılmadı."));
        }

        lesson.MarkDeleted();
        await _context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private static string GenerateSlug(string title)
    {
        var slug = title.ToLowerInvariant().Trim();
        slug = slug.Replace('ə', 'e').Replace('ı', 'i').Replace('ö', 'o').Replace('ü', 'u').Replace('ğ', 'g').Replace('ş', 's').Replace('ç', 'c');
        slug = Regex.Replace(slug, @"[^a-z0-9\s-]", "");
        slug = Regex.Replace(slug, @"\s+", "-").Trim('-');
        return string.IsNullOrWhiteSpace(slug) ? "kurs-" + Guid.NewGuid().ToString()[..6] : slug;
    }
}
