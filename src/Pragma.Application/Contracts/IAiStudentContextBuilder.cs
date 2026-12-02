using Pragma.Application.DTOs.AiMentor;

namespace Pragma.Application.Contracts;

public interface IAiStudentContextBuilder
{
    Task<AiStudentContext> BuildAsync(Guid studentId, CancellationToken ct = default);
}
