using Microsoft.EntityFrameworkCore;
using Pragma.Application.Contracts;
using Pragma.Domain.Enums;

namespace Pragma.Application.Services;

/// <summary>
/// Kurslara və dərslərə giriş icazələrini və müəllim sahibliyini (Ownership) yoxlayan servis.
/// </summary>
public class CourseAccessService : ICourseAccessService
{
    private readonly IAppDbContext _context;
    private readonly IUserLookupService? _userLookup;

    public CourseAccessService(IAppDbContext context, IUserLookupService? userLookup = null)
    {
        _context = context;
        _userLookup = userLookup;
    }

    public async Task<bool> CanManageCourseAsync(Guid courseId, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        if (isAdmin) return true;
        if (userId == Guid.Empty) return false;

        return await _context.Courses
            .AsNoTracking()
            .AnyAsync(c => c.Id == courseId && !c.IsDeleted && c.InstructorId == userId, cancellationToken);
    }

    public async Task<bool> CanAccessCourseAsync(Guid courseId, Guid? userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        if (isAdmin) return true;
        if (!userId.HasValue || userId.Value == Guid.Empty) return false;

        var course = await _context.Courses
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == courseId && !c.IsDeleted, cancellationToken);

        if (course == null) return false;

        if (course.InstructorId == userId.Value) return true;

        var isCohortTeacher = await _context.Cohorts
            .AsNoTracking()
            .AnyAsync(c => c.CourseId == courseId && c.TeacherId == userId.Value && !c.IsDeleted, cancellationToken);
        if (isCohortTeacher) return true;

        if (course.IsPro && _userLookup != null)
        {
            var userInfo = await _userLookup.GetUserByIdAsync(userId.Value, cancellationToken);
            if (userInfo == null || !userInfo.IsPro)
            {
                return false;
            }
        }

        var hasEnrollment = await _context.Enrollments
            .AsNoTracking()
            .AnyAsync(e => e.CourseId == courseId && e.StudentId == userId.Value && !e.IsDeleted, cancellationToken);
        if (hasEnrollment) return true;

        return await _context.CohortEnrollments
            .AsNoTracking()
            .AnyAsync(ce => ce.Cohort != null && ce.Cohort.CourseId == courseId && ce.StudentId == userId.Value && !ce.IsDeleted, cancellationToken);
    }

    public Task<bool> CanAccessLessonAsync(Guid lessonId, Guid? userId, CancellationToken cancellationToken = default)
    {
        return CanAccessLessonAsync(lessonId, userId, isAdmin: false, cancellationToken);
    }

    public async Task<bool> CanAccessLessonAsync(Guid lessonId, Guid? userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        if (isAdmin) return true;

        var lesson = await _context.Lessons
            .AsNoTracking()
            .Include(l => l.Module)
            .ThenInclude(m => m!.Course)
            .FirstOrDefaultAsync(l => l.Id == lessonId, cancellationToken);

        if (lesson == null) return false;

        // Pulsuz önbaxış dərslərinə hər kəs baxa bilər
        if (lesson.IsPreview) return true;

        if (!userId.HasValue) return false;

        var course = lesson.Module?.Course;
        if (course == null) return false;

        // Kursun müəllimi öz dərslərinə hər zaman baxa bilər
        if (course.InstructorId == userId.Value) return true;

        var isCohortTeacher = await _context.Cohorts
            .AsNoTracking()
            .AnyAsync(c => c.CourseId == course.Id && c.TeacherId == userId.Value && !c.IsDeleted, cancellationToken);
        if (isCohortTeacher) return true;

        // Pro kursdursa, tələbənin cari aktiv Pro abunəliyi olmalıdır (vaxtı bitibsə və ya Pro deyilsə dərslər bağlanır)
        if (course.IsPro && _userLookup != null)
        {
            var userInfo = await _userLookup.GetUserByIdAsync(userId.Value, cancellationToken);
            if (userInfo == null || !userInfo.IsPro)
            {
                return false;
            }
        }

        // Tələbənin qeydiyyatı (Enrollment və ya CohortEnrollment) yoxlanılır
        var hasEnrollment = await _context.Enrollments
            .AsNoTracking()
            .AnyAsync(e => e.CourseId == course.Id && e.StudentId == userId.Value && !e.IsDeleted, cancellationToken);
        if (hasEnrollment) return true;

        return await _context.CohortEnrollments
            .AsNoTracking()
            .AnyAsync(ce => ce.Cohort != null && ce.Cohort.CourseId == course.Id && ce.StudentId == userId.Value && !ce.IsDeleted && !ce.Cohort.IsDeleted, cancellationToken);
    }
}
