namespace Pragma.Application.Contracts;

public record ActiveQuizSessionDto(Guid SessionId, Guid? QuizId, Guid? QuizAssignmentId, DateTime StartedAtUtc, DateTime ExpiresAtUtc);

public interface IQuizSessionService
{
    Task<ActiveQuizSessionDto> StartAsync(Guid studentId, Guid? quizId, Guid? quizAssignmentId, int? timeLimitMinutes, CancellationToken ct = default);
    Task EndAsync(Guid studentId, Guid? quizId, Guid? quizAssignmentId, CancellationToken ct = default);
    Task<ActiveQuizSessionDto?> GetActiveAsync(Guid studentId, CancellationToken ct = default);
}
