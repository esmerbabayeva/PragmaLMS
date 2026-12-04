using Pragma.Application.Common;
using Pragma.Application.DTOs.Courses;
using Pragma.Application.DTOs.Lessons;
using Pragma.Application.DTOs.Modules;

namespace Pragma.Application.Contracts;

public interface ICourseService
{
    Task<PagedResult<CourseSummaryDto>> GetCoursesAsync(CourseFilterDto filter, CancellationToken cancellationToken = default);
    Task<PagedResult<CourseSummaryDto>> GetCoursesAsync(CourseFilterDto filter, Guid? currentUserId, CancellationToken cancellationToken = default);
    Task<PagedResult<CourseSummaryDto>> GetCoursesAsync(CourseFilterDto filter, Guid? currentUserId, bool isAdmin, CancellationToken cancellationToken = default);
    Task<Result<CourseDetailDto>> GetCourseByIdAsync(Guid id, string? language = null, CancellationToken cancellationToken = default);
    Task<Result<CourseDetailDto>> GetCourseByIdAsync(Guid id, string? language, Guid? currentUserId, CancellationToken cancellationToken = default);
    Task<Result<CourseDetailDto>> GetCourseByIdAsync(Guid id, string? language, Guid? currentUserId, bool isAdmin, CancellationToken cancellationToken = default);
    Task<Result<CourseDetailDto>> GetCourseBySlugAsync(string slug, string? language = null, CancellationToken cancellationToken = default);
    Task<Result<CourseDetailDto>> GetCourseBySlugAsync(string slug, string? language, Guid? currentUserId, CancellationToken cancellationToken = default);
    Task<Result<CourseDetailDto>> GetCourseBySlugAsync(string slug, string? language, Guid? currentUserId, bool isAdmin, CancellationToken cancellationToken = default);
    Task<Result<Guid>> CreateCourseAsync(CreateCourseDto dto, Guid instructorId, CancellationToken cancellationToken = default);
    Task<Result> UpdateCourseAsync(Guid id, UpdateCourseDto dto, Guid userId, bool isAdmin, CancellationToken cancellationToken = default);
    Task<Result> DeleteCourseAsync(Guid id, Guid userId, bool isAdmin, CancellationToken cancellationToken = default);
    Task<Result> PublishCourseAsync(Guid courseId, Guid userId, bool isAdmin, CancellationToken cancellationToken = default);
    Task<Result> UnpublishCourseAsync(Guid courseId, Guid userId, bool isAdmin, CancellationToken cancellationToken = default);
    Task<Result> ReorderModulesAsync(Guid courseId, ReorderItemsRequestDto dto, Guid userId, bool isAdmin, CancellationToken cancellationToken = default);

    Task<Result<Guid>> CreateModuleAsync(Guid courseId, CreateModuleDto dto, Guid userId, bool isAdmin, CancellationToken cancellationToken = default);
    Task<Result> UpdateModuleAsync(Guid courseId, Guid moduleId, UpdateModuleDto dto, Guid userId, bool isAdmin, CancellationToken cancellationToken = default);
    Task<Result> DeleteModuleAsync(Guid courseId, Guid moduleId, Guid userId, bool isAdmin, CancellationToken cancellationToken = default);

    Task<Result<Guid>> CreateLessonAsync(Guid courseId, Guid moduleId, CreateLessonDto dto, Guid userId, bool isAdmin, CancellationToken cancellationToken = default);
    Task<Result> UpdateLessonAsync(Guid courseId, Guid moduleId, Guid lessonId, UpdateLessonDto dto, Guid userId, bool isAdmin, CancellationToken cancellationToken = default);
    Task<Result> DeleteLessonAsync(Guid courseId, Guid moduleId, Guid lessonId, Guid userId, bool isAdmin, CancellationToken cancellationToken = default);
}
