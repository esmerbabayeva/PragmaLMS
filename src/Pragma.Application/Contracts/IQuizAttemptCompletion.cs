using Pragma.Domain.Entities;

namespace Pragma.Application.Contracts;

public interface IQuizAttemptCompletion
{
    Task CompleteAsync(QuizAttempt attempt, Quiz quiz, CancellationToken ct = default);
}
