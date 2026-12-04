using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Admin;
using Pragma.Application.DTOs.Announcements;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Categories;
using Pragma.Application.DTOs.Certificates;
using Pragma.Application.DTOs.Cohorts;
using Pragma.Application.DTOs.Courses;
using Pragma.Application.DTOs.Gamification;
using Pragma.Application.DTOs.Gradebook;
using Pragma.Application.DTOs.Lessons;
using Pragma.Application.DTOs.Modules;
using Pragma.Domain.Enums;

namespace Pragma.Admin.Services;

public interface IPragmaApiClient
{
    // Auth & Dashboard
    Task<AuthResponseDto?> LoginAsync(string email, string password, CancellationToken ct = default);
    Task<ApiLoginOutcome> LoginDetailedAsync(string email, string password, CancellationToken ct = default);
    Task<SystemStatisticsDto?> GetSystemStatisticsAsync(CancellationToken ct = default);
    Task<(byte[] Bytes, string FileName)?> DownloadSystemReportExcelAsync(CancellationToken ct = default);

    // Courses & Categories
    Task<PagedResult<CourseSummaryDto>?> GetCoursesAsync(string? search = null, int pageNumber = 1, int pageSize = 50, CancellationToken ct = default);
    Task<CourseDetailDto?> GetCourseByIdAsync(Guid id, CancellationToken ct = default);
    Task<Guid?> CreateCourseAsync(CreateCourseDto dto, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> UpdateCourseAsync(Guid id, UpdateCourseDto dto, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> DeleteCourseAsync(Guid id, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> PublishCourseAsync(Guid id, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> UnpublishCourseAsync(Guid id, CancellationToken ct = default);
    Task<Guid?> CreateModuleAsync(Guid courseId, CreateModuleDto dto, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> UpdateModuleAsync(Guid courseId, Guid moduleId, UpdateModuleDto dto, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> DeleteModuleAsync(Guid courseId, Guid moduleId, CancellationToken ct = default);
    Task<Guid?> CreateLessonAsync(Guid courseId, Guid moduleId, CreateLessonDto dto, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> UpdateLessonAsync(Guid courseId, Guid moduleId, Guid lessonId, UpdateLessonDto dto, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> DeleteLessonAsync(Guid courseId, Guid moduleId, Guid lessonId, CancellationToken ct = default);
    Task<IReadOnlyList<CategoryDto>?> GetCategoriesAsync(CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> CreateCategoryAsync(CreateCategoryDto dto, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> UpdateCategoryAsync(Guid id, CreateCategoryDto dto, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> DeleteCategoryAsync(Guid id, CancellationToken ct = default);

    // Cohorts (Groups, Schedule & Attendance)
    Task<PagedResult<CohortSummaryDto>?> GetCohortsAsync(Guid? courseId = null, Guid? teacherId = null, CohortStatus? status = null, int pageNumber = 1, int pageSize = 50, CancellationToken ct = default);
    Task<CohortDetailDto?> GetCohortByIdAsync(Guid id, CancellationToken ct = default);
    Task<(Guid? Id, string? ErrorMessage)> CreateCohortAsync(CreateCohortDto dto, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> UpdateCohortAsync(Guid id, UpdateCohortDto dto, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> DeleteCohortAsync(Guid id, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> EnrollStudentInCohortAsync(Guid cohortId, Guid studentId, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> ReinstateStudentInCohortAsync(Guid cohortId, Guid studentId, string reason, CancellationToken ct = default);
    Task<(IReadOnlyCollection<CohortStudentEligibilityDto>? Students, string? ErrorMessage)> GetCohortEligibilityAsync(Guid cohortId, CancellationToken ct = default);
    Task<(int? Issued, string? ErrorMessage)> IssueCohortCertificatesAsync(Guid cohortId, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> FinalizeCohortAsync(Guid cohortId, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> AdjustAttendanceAsync(Guid cohortId, Guid studentId, DateOnly date, AttendanceStatus status, CancellationToken ct = default);
    Task<IReadOnlyCollection<CohortStudentDto>?> GetCohortStudentsAsync(Guid cohortId, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> AdjustGradeAsync(AdjustGradeDto dto, CancellationToken ct = default);

    // Certificates Registry & Revocation
    Task<PagedResult<CertificateAdminListItemDto>?> GetCertificatesAsync(string? search = null, bool? isRevoked = null, int pageNumber = 1, int pageSize = 20, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> RevokeCertificateAsync(string code, string reason, CancellationToken ct = default);

    // Users & Roles Management
    Task<PagedResult<AdminUserListItemDto>?> GetUsersAsync(string? search = null, string? role = null, int pageNumber = 1, int pageSize = 20, CancellationToken ct = default);
    Task<AdminUserDetailDto?> GetUserByIdAsync(Guid id, CancellationToken ct = default);
    Task<(CreateStaffUserResultDto? Result, string? ErrorMessage)> CreateStaffUserAsync(CreateStaffUserDto dto, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> GrantUserProAsync(Guid id, int months, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> RevokeUserProAsync(Guid id, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> ApproveInstructorAsync(Guid id, CancellationToken ct = default);
    Task<Guid?> CreateUserAsync(CreateAdminUserDto dto, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> UpdateUserAsync(Guid id, UpdateAdminUserDto dto, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> DeleteUserAsync(Guid id, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> ToggleUserLockAsync(Guid id, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> ResetUserPasswordAsync(Guid id, string newPassword, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> AssignUserRolesAsync(Guid id, IReadOnlyList<string> roles, CancellationToken ct = default);

    // Audit Logs
    Task<PagedResult<AuditLogDto>?> GetAuditLogsAsync(
        int pageNumber = 1,
        int pageSize = 20,
        string? action = null,
        DateTime? from = null,
        DateTime? to = null,
        string? user = null,
        CancellationToken ct = default);

    // Announcements
    Task<PagedResult<AnnouncementDto>?> GetAnnouncementsAsync(Guid? cohortId = null, int page = 1, int pageSize = 20, CancellationToken ct = default);
    Task<(AnnouncementDto? Result, string? ErrorMessage)> CreateAnnouncementAsync(CreateAnnouncementDto dto, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> DeleteAnnouncementAsync(Guid id, CancellationToken ct = default);

    // Gradebook & Leaderboard
    Task<CourseGradebookDto?> GetGradebookAsync(Guid courseId, CancellationToken ct = default);
    Task<(byte[] Bytes, string ContentType, string FileName)?> DownloadGradebookExcelAsync(Guid courseId, CancellationToken ct = default);
    Task<IReadOnlyList<LeaderboardEntryDto>?> GetLeaderboardAsync(int top = 10, CancellationToken ct = default);

    // Account (Profilim) - P1
    Task<AdminAccountProfileDto?> GetMyProfileAsync(CancellationToken ct = default);
    Task<AdminAccountProfileDto?> UpdateMyProfileAsync(AdminUpdateProfileRequest request, CancellationToken ct = default);
    Task<AdminChangePasswordResponse> ChangeMyPasswordAsync(AdminChangePasswordRequest request, CancellationToken ct = default);
    Task<(string? AvatarUrl, string? ErrorMessage)> UploadMyAvatarAsync(Stream content, string fileName, string contentType, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> DeleteMyAvatarAsync(CancellationToken ct = default);
    Task<(byte[] Bytes, string ContentType)?> GetAvatarBytesAsync(string avatarUrl, CancellationToken ct = default);
}
