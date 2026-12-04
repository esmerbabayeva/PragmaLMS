namespace Pragma.Domain.Enums;

/// <summary>
/// Quiz imtahan cəhdinin vəziyyəti.
/// </summary>
public enum QuizAttemptStatus
{
    InProgress = 1,
    Completed = 2,
    TimedOut = 3,
    PendingReview = 4
}
