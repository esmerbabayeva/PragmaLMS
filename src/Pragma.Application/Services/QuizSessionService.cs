using Microsoft.EntityFrameworkCore;
using Pragma.Application.Contracts;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;

namespace Pragma.Application.Services;

public class QuizSessionService : IQuizSessionService
{
    public const int DefaultSessionMinutes = 30;
    public const int GraceMinutes = 1;

    private readonly IAppDbContext _context;
    private readonly TimeProvider _clock;

    public QuizSessionService(IAppDbContext context, TimeProvider? clock = null)
    {
        _context = context;
        _clock = clock ?? TimeProvider.System;
    }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public static TimeSpan SessionLength(int? timeLimitMinutes) =>
        TimeSpan.FromMinutes((timeLimitMinutes is > 0 ? timeLimitMinutes.Value : DefaultSessionMinutes) + GraceMinutes);

    public async Task<ActiveQuizSessionDto> StartAsync(Guid studentId, Guid? quizId, Guid? quizAssignmentId, int? timeLimitMinutes, CancellationToken ct = default)
    {
        await ExpireStaleAsync(studentId, ct);

        var existing = await _context.QuizSessions
            .FirstOrDefaultAsync(s => s.StudentId == studentId && s.Status == QuizSessionStatus.Active
                && s.QuizId == quizId && s.QuizAssignmentId == quizAssignmentId, ct);
        if (existing != null)
            return ToDto(existing);

        var now = Now;
        var session = new QuizSession
        {
            StudentId = studentId,
            QuizId = quizId,
            QuizAssignmentId = quizAssignmentId,
            StartedAtUtc = now,
            ExpiresAtUtc = now.Add(SessionLength(timeLimitMinutes))
        };
        _context.QuizSessions.Add(session);
        await _context.SaveChangesAsync(ct);
        return ToDto(session);
    }

    public async Task EndAsync(Guid studentId, Guid? quizId, Guid? quizAssignmentId, CancellationToken ct = default)
    {
        var sessions = await _context.QuizSessions
            .Where(s => s.StudentId == studentId && s.Status == QuizSessionStatus.Active
                && s.QuizId == quizId && s.QuizAssignmentId == quizAssignmentId)
            .ToListAsync(ct);
        if (sessions.Count == 0)
            return;

        var now = Now;
        foreach (var session in sessions)
            Close(session, now <= session.ExpiresAtUtc ? QuizSessionStatus.Submitted : QuizSessionStatus.Expired, now);
        await _context.SaveChangesAsync(ct);
    }

    public async Task<ActiveQuizSessionDto?> GetActiveAsync(Guid studentId, CancellationToken ct = default)
    {
        await ExpireStaleAsync(studentId, ct);
        var session = await _context.QuizSessions
            .AsNoTracking()
            .Where(s => s.StudentId == studentId && s.Status == QuizSessionStatus.Active)
            .OrderByDescending(s => s.StartedAtUtc)
            .FirstOrDefaultAsync(ct);
        return session == null ? null : ToDto(session);
    }

    private async Task ExpireStaleAsync(Guid studentId, CancellationToken ct)
    {
        var now = Now;
        var stale = await _context.QuizSessions
            .Where(s => s.StudentId == studentId && s.Status == QuizSessionStatus.Active && s.ExpiresAtUtc < now)
            .ToListAsync(ct);
        if (stale.Count == 0)
            return;

        foreach (var session in stale)
            Close(session, QuizSessionStatus.Expired, now);
        await _context.SaveChangesAsync(ct);
    }

    private static void Close(QuizSession session, QuizSessionStatus status, DateTime now)
    {
        session.Status = status;
        session.EndedAtUtc = now;
        session.MarkUpdated();
    }

    private static ActiveQuizSessionDto ToDto(QuizSession s) =>
        new(s.Id, s.QuizId, s.QuizAssignmentId, s.StartedAtUtc, s.ExpiresAtUtc);
}
