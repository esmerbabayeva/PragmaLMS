using Microsoft.EntityFrameworkCore;
using Pragma.Application.Contracts;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;

namespace Pragma.Application.Services;

public class QuizAttemptCompletion : IQuizAttemptCompletion
{
    private readonly IAppDbContext _context;
    private readonly ILearningProgressService? _progress;
    private readonly IGamificationService? _gamification;

    public QuizAttemptCompletion(IAppDbContext context, ILearningProgressService? progress = null, IGamificationService? gamification = null)
    {
        _context = context;
        _progress = progress;
        _gamification = gamification;
    }

    public static void ApplyScore(QuizAttempt attempt, Quiz quiz)
    {
        var points = quiz.Questions.ToDictionary(q => q.Id, q => q.Points);
        foreach (var answer in attempt.Answers.Where(a => a.TextAnswer != null && a.AwardedPoints.HasValue))
            answer.IsCorrect = points.TryGetValue(answer.QuestionId, out var max) && answer.AwardedPoints >= max;

        attempt.TotalQuestions = quiz.Questions.Count;
        attempt.TotalPoints = quiz.Questions.Sum(q => q.Points);
        attempt.EarnedPoints = attempt.Answers.Sum(a => a.AwardedPoints ?? 0);
        attempt.CorrectAnswers = attempt.Answers.Count(a => a.IsCorrect);
        attempt.ScorePercentage = attempt.TotalPoints > 0 ? Math.Round((double)attempt.EarnedPoints / attempt.TotalPoints * 100, 1) : 0.0;
        attempt.IsPassed = attempt.ScorePercentage >= quiz.PassingScorePercentage;
        attempt.Status = QuizAttemptStatus.Completed;
        attempt.CompletedAtUtc ??= DateTime.UtcNow;
    }

    public async Task CompleteAsync(QuizAttempt attempt, Quiz quiz, CancellationToken ct = default)
    {
        var alreadyPassed = await _context.QuizAttempts.AnyAsync(a =>
            a.QuizId == quiz.Id && a.StudentId == attempt.StudentId && a.Id != attempt.Id &&
            a.IsPassed && a.Status == QuizAttemptStatus.Completed, ct);

        ApplyScore(attempt, quiz);
        await _context.SaveChangesAsync(ct);

        if (attempt.IsPassed && _progress != null)
            await _progress.MarkLessonCompletedAsync(attempt.StudentId, quiz.LessonId, ct);

        // XP yalnız quiz ilk dəfə keçiləndə verilir
        if (attempt.IsPassed && !alreadyPassed && _gamification != null)
            await _gamification.RecordActivityAsync(attempt.StudentId, ct);
    }
}
