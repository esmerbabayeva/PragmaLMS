using Pragma.Domain.Enums;

namespace Pragma.Application.DTOs.Quizzes;

public record PendingQuizReviewItemDto(
    Guid AttemptId,
    Guid QuizId,
    string QuizTitle,
    Guid CourseId,
    string CourseTitle,
    Guid StudentId,
    string StudentFullName,
    int AttemptNumber,
    int OpenAnswersCount,
    bool HasAiSuggestion,
    DateTime SubmittedAtUtc);

public record QuizReviewAnswerDto(
    Guid QuestionId,
    string QuestionText,
    QuestionType Type,
    int MaxPoints,
    string? SampleAnswer,
    string? Rubric,
    string? TextAnswer,
    bool IsCorrect,
    int? AwardedPoints,
    int? AiSuggestedPoints,
    string? AiFeedback,
    string? ReviewerComment,
    bool NeedsReview);

public record QuizReviewDetailDto(
    Guid AttemptId,
    Guid QuizId,
    string QuizTitle,
    string CourseTitle,
    DeliveryMode DeliveryMode,
    Guid StudentId,
    string StudentFullName,
    int AttemptNumber,
    QuizAttemptStatus Status,
    int PassingScorePercentage,
    DateTime SubmittedAtUtc,
    IReadOnlyList<QuizReviewAnswerDto> Answers);

public record GradeOpenAnswerDto(Guid QuestionId, int Points, string? Comment = null);

public record GradeQuizAttemptDto(IReadOnlyCollection<GradeOpenAnswerDto> Answers);
