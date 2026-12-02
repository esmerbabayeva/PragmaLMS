using Microsoft.EntityFrameworkCore;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.Services;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class QuizSessionServiceTests
{
    private sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static AppDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public async Task Start_IsIdempotent_AndUsesTimeLimitPlusGrace()
    {
        await using var db = CreateDb();
        var clock = new FakeClock();
        var service = new QuizSessionService(db, clock);
        var studentId = Guid.NewGuid();
        var quizId = Guid.NewGuid();

        var first = await service.StartAsync(studentId, quizId, null, 10);
        var second = await service.StartAsync(studentId, quizId, null, 10);

        Assert.Equal(first.SessionId, second.SessionId);
        Assert.Equal(clock.Now.UtcDateTime.AddMinutes(11), first.ExpiresAtUtc);
        Assert.Equal(1, await db.QuizSessions.CountAsync());
    }

    [Fact]
    public void Start_WithoutTimeLimit_UsesDefaultLength()
    {
        Assert.Equal(TimeSpan.FromMinutes(QuizSessionService.DefaultSessionMinutes + QuizSessionService.GraceMinutes), QuizSessionService.SessionLength(null));
        Assert.Equal(TimeSpan.FromMinutes(6), QuizSessionService.SessionLength(5));
    }

    [Fact]
    public async Task End_ClosesSessionAsSubmitted()
    {
        await using var db = CreateDb();
        var service = new QuizSessionService(db, new FakeClock());
        var studentId = Guid.NewGuid();
        var quizId = Guid.NewGuid();
        await service.StartAsync(studentId, quizId, null, null);

        await service.EndAsync(studentId, quizId, null);

        Assert.Null(await service.GetActiveAsync(studentId));
        Assert.Equal(QuizSessionStatus.Submitted, (await db.QuizSessions.SingleAsync()).Status);
    }

    [Fact]
    public async Task ExpiredSession_IsNotActive_AndIsMarkedExpired()
    {
        await using var db = CreateDb();
        var clock = new FakeClock();
        var service = new QuizSessionService(db, clock);
        var studentId = Guid.NewGuid();
        await service.StartAsync(studentId, null, Guid.NewGuid(), 5);

        clock.Now = clock.Now.AddMinutes(7);

        Assert.Null(await service.GetActiveAsync(studentId));
        Assert.Equal(QuizSessionStatus.Expired, (await db.QuizSessions.SingleAsync()).Status);
    }

    [Fact]
    public async Task AiMentor_WithActiveSession_ReturnsBlockedDuringQuiz()
    {
        await using var db = CreateDb();
        var studentId = Guid.NewGuid();
        var sessions = new QuizSessionService(db);
        await sessions.StartAsync(studentId, Guid.NewGuid(), null, null);
        var user = new Mock<ICurrentUserService>();
        user.Setup(u => u.UserId).Returns(studentId);
        user.Setup(u => u.IsInRole(UserRoles.Student)).Returns(true);
        var service = new AiMentorService(db, user.Object, new Mock<ICourseAccessService>().Object, new AiSettings { Provider = "Fallback" }, quizSessions: sessions);

        var global = await service.AskGlobalQuestionAsync("Yekun bal necə hesablanır?");
        var lesson = await service.AskLessonQuestionAsync(Guid.NewGuid(), "İzah et");

        Assert.Equal(AiMentorService.BlockedDuringQuizCode, global.Error.Code);
        Assert.Equal(ErrorType.Forbidden, global.Error.Type);
        Assert.Equal(AiMentorService.BlockedDuringQuizCode, lesson.Error.Code);
    }

    [Fact]
    public async Task SocraticHint_ForStudent_IsAlwaysBlocked()
    {
        await using var db = CreateDb();
        var user = new Mock<ICurrentUserService>();
        user.Setup(u => u.UserId).Returns(Guid.NewGuid());
        user.Setup(u => u.IsInRole(UserRoles.Student)).Returns(true);
        var service = new AiMentorService(db, user.Object, new Mock<ICourseAccessService>().Object, new AiSettings());

        var hint = await service.GetQuizQuestionHintAsync(Guid.NewGuid(), Guid.NewGuid());

        Assert.Equal(AiMentorService.BlockedDuringQuizCode, hint.Error.Code);
    }
}
