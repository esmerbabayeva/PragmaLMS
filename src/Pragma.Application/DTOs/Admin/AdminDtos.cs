namespace Pragma.Application.DTOs.Admin;

public record AdminUserListItemDto(
    Guid Id,
    string Email,
    string FullName,
    IReadOnlyList<string> Roles,
    bool IsLockedOut,
    DateTime CreatedAtUtc,
    bool IsActive = true,
    bool IsPro = false,
    DateTime? ProExpiresAtUtc = null,
    int CohortCount = 0,
    int CourseCount = 0,
    bool IsPendingInstructorApproval = false
);

public record AdminUserCohortItemDto(
    Guid CohortId,
    string CohortName,
    string CourseTitle,
    Pragma.Domain.Enums.CohortStatus Status,
    string ParticipationRole,
    string? EnrollmentStatus = null
);

public record AdminUserCourseItemDto(
    Guid CourseId,
    string Title,
    Pragma.Domain.Enums.CourseStatus Status,
    string ParticipationRole,
    decimal ProgressPercentage = 0m
);

public record AdminUserDetailDto(
    Guid Id,
    string Email,
    string FirstName,
    string LastName,
    string FullName,
    string? PhoneNumber,
    IReadOnlyList<string> Roles,
    bool IsActive,
    bool IsLockedOut,
    DateTimeOffset? LockoutEnd,
    bool IsPro,
    DateTime? ProExpiresAtUtc,
    DateTime CreatedAtUtc,
    IReadOnlyList<AdminUserCohortItemDto> Cohorts,
    IReadOnlyList<AdminUserCourseItemDto> Courses
);

public record CreateStaffUserDto(
    string FullName,
    string Email,
    string Role
);

public record CreateStaffUserResultDto(
    Guid Id,
    string Email,
    string FullName,
    string Role,
    string TemporaryPassword
);

public record GrantProDto(
    int Months
);

public record CreateAdminUserDto(
    string Email,
    string FullName,
    string Password,
    string Role
);

public record UpdateAdminUserDto(
    string FullName,
    string Email
);

public record ChangeUserRolesDto(
    IReadOnlyList<string> Roles
);

public record ResetUserPasswordDto(
    string NewPassword
);

public record AdjustGradeDto(
    Guid EnrollmentId,
    decimal? MiniProjectGrade,
    decimal? FinalGrade,
    int? AbsentCount,
    int? LateCount,
    string Reason
);

public record SystemStatisticsDto(
    int TotalUsers,
    int TotalStudents,
    int TotalInstructors,
    int TotalTeachers,
    int TotalCourses,
    int PublishedCourses,
    int TotalCategories,
    int TotalEnrollments,
    int TotalCompletedCourses,
    int TotalQuizzes,
    decimal AverageScore
);
