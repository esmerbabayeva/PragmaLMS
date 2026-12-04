using Pragma.Application.Common;
using Pragma.Application.DTOs.Reviews;

namespace Pragma.Application.Contracts;

public interface IReviewService
{
    Task<Result<PagedResult<ReviewDto>>> GetCourseReviewsAsync(Guid courseId, int page, int pageSize, CancellationToken ct = default);
    Task<Result<CourseReviewSummaryDto>> GetSummaryAsync(Guid courseId, CancellationToken ct = default);
    Task<Result<ReviewDto>> UpsertMyReviewAsync(Guid courseId, UpsertReviewRequestDto dto, CancellationToken ct = default);
    Task<Result> DeleteMyReviewAsync(Guid courseId, CancellationToken ct = default);
    Task<Result> DeleteReviewAsync(Guid courseId, Guid reviewId, CancellationToken ct = default);
}
