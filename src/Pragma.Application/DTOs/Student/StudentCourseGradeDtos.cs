namespace Pragma.Application.DTOs.Student;

public record StudentQuizScoreDto(
    Guid QuizId,
    string QuizTitle,
    Guid LessonId,
    string LessonTitle,
    double? BestScorePercentage,
    bool IsPassed,
    int AttemptCount,
    int MaxAttempts,
    int PassingScorePercentage,
    DateTime? LastAttemptAtUtc
);

public record StudentCourseGradeDto(
    Guid CourseId,
    string CourseTitle,
    string CourseSlug,
    double ProgressPercentage,
    int CompletedLessons,
    int TotalLessons,
    bool IsCompleted,
    double? AverageQuizScore,
    int QuizzesAttempted,
    int TotalQuizzes,
    IReadOnlyList<StudentQuizScoreDto> Quizzes
);
