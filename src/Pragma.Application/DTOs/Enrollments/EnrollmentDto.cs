namespace Pragma.Application.DTOs.Enrollments;

public record EnrollmentDto(
    Guid Id,
    Guid CourseId,
    string CourseTitle,
    string CourseSlug,
    string? CourseThumbnailUrl,
    string? CategoryName,
    string InstructorName,
    DateTime EnrolledAtUtc,
    double ProgressPercentage,
    bool IsCompleted,
    DateTime? CompletedAtUtc,
    Guid? JoinedCohortId = null,
    string? JoinedCohortName = null,
    bool NoOpenCohort = false
);

public record EnrollCourseDto(
    Guid CourseId
);

public record ManageEnrollmentDto(
    Guid CourseId,
    Guid StudentId
);

public record EnrollmentLimitsDto(
    bool IsPro,
    int ActiveCourseCount,
    int? MaxActiveCourses,
    int? RemainingActiveSlots
);
