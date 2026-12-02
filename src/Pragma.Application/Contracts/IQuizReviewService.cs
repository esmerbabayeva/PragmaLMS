using Pragma.Application.Common;
using Pragma.Application.DTOs.Quizzes;

namespace Pragma.Application.Contracts;

public interface IQuizReviewService
{
    Task<PagedResult<PendingQuizReviewItemDto>> GetPendingAsync(Guid reviewerId, bool isAdmin, int pageNumber, int pageSize, CancellationToken ct = default);
    Task<Result<QuizReviewDetailDto>> GetDetailAsync(Guid attemptId, Guid reviewerId, bool isAdmin, CancellationToken ct = default);
    Task<Result<QuizResultDto>> GradeAsync(Guid attemptId, GradeQuizAttemptDto dto, Guid reviewerId, bool isAdmin, CancellationToken ct = default);
}
