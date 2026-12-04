namespace Pragma.Application.DTOs.Reviews;

public record ReviewDto(
    Guid Id,
    Guid CourseId,
    Guid StudentId,
    string StudentName,
    string? StudentAvatarUrl,
    int Rating,
    string Comment,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    bool IsMine
);

public record CourseReviewSummaryDto(
    Guid CourseId,
    double AverageRating,
    int ReviewCount,
    IReadOnlyDictionary<int, int> Distribution,
    bool CanReview,
    ReviewDto? MyReview
);

public record UpsertReviewRequestDto(int Rating, string? Comment);
