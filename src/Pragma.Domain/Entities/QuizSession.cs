using Pragma.Domain.Common;
using Pragma.Domain.Enums;

namespace Pragma.Domain.Entities;

public class QuizSession : BaseEntity
{
    public Guid StudentId { get; set; }
    public Guid? QuizId { get; set; }
    public Guid? QuizAssignmentId { get; set; }
    public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? EndedAtUtc { get; set; }
    public QuizSessionStatus Status { get; set; } = QuizSessionStatus.Active;
}
