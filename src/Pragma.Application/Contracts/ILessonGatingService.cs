namespace Pragma.Application.Contracts;

/// <summary>
/// Növbəti dərsləri açmaq üçün keçilməli olan quiz.
/// </summary>
public record QuizGate(Guid QuizId, Guid LessonId, string LessonTitle, string QuizTitle, int PassingScorePercentage);

public record CourseGateState(
    IReadOnlyDictionary<Guid, QuizGate> LockedLessons,
    IReadOnlySet<Guid> PassedQuizIds,
    int TotalQuizzes)
{
    public static readonly CourseGateState Open = new(new Dictionary<Guid, QuizGate>(), new HashSet<Guid>(), 0);
    public bool AllQuizzesPassed => PassedQuizIds.Count >= TotalQuizzes;
}

/// <summary>
/// Quiz əsaslı ardıcıl irəliləmə: tələbə quizi olan dərsdən sonrakı dərslərə yalnız həmin quizi keçid balı ilə keçdikdən sonra daxil ola bilir.
/// Qaydalar yalnız Student roluna tətbiq olunur (müəllim, instructor və admin kilidsiz görür).
/// </summary>
public interface ILessonGatingService
{
    Task<CourseGateState> GetCourseStateAsync(Guid courseId, Guid studentId, CancellationToken ct = default);
    Task<QuizGate?> GetLockAsync(Guid lessonId, Guid studentId, CancellationToken ct = default);
    Task<QuizGate?> GetUnpassedLessonQuizAsync(Guid lessonId, Guid studentId, CancellationToken ct = default);
    string DescribeLock(QuizGate gate);
}
