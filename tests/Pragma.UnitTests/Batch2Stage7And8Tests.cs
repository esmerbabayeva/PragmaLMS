using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.LiveSession;
using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Pragma.Infrastructure.Services;
using Xunit;

namespace Pragma.UnitTests;

public class Batch2Stage7And8Tests
{
    private static AppDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"Pragma_Batch2_{Guid.NewGuid()}")
            .Options;
        return new AppDbContext(options);
    }

    // 1. Jitsi provider must NOT be treated as Daily prebuilt embed and must NOT append ?t= token
    [Fact]
    public async Task JitsiLiveSession_Join_ReturnsIsDailyPrebuiltFalse_AndNoEmptyTokenQueryParam()
    {
        using var context = CreateInMemoryDb();
        var teacherId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        var category = new Category { Name = "Net", Slug = "net" };
        context.Categories.Add(category);
        var course = new Course { Title = "C#", Slug = "csharp", Status = CourseStatus.Published, CategoryId = category.Id, InstructorId = teacherId };
        context.Courses.Add(course);
        var cohort = new Cohort { CourseId = course.Id, Name = "C1", TeacherId = teacherId, StartDate = DateTime.UtcNow.AddDays(-1) };
        context.Cohorts.Add(cohort);
        context.CohortEnrollments.Add(new CohortEnrollment { CohortId = cohort.Id, StudentId = studentId, Status = CohortEnrollmentStatus.Enrolled });

        var session = new LiveSession
        {
            CohortId = cohort.Id,
            Title = "Jitsi Live",
            ScheduledStartUtc = DateTime.UtcNow.AddMinutes(-2),
            DurationMinutes = 60,
            Status = LiveSessionStatus.Live,
            LastHeartbeatUtc = DateTime.UtcNow,
            RoomName = "pragma-jitsi-room-123",
            MeetingUrl = "https://meet.jit.si/pragma-jitsi-room-123"
        };
        context.LiveSessions.Add(session);
        await context.SaveChangesAsync();

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Jitsi:Domain"] = "meet.jit.si" }).Build();
        var jitsiProvider = new JitsiLiveRoomProvider(config, NullLogger<JitsiLiveRoomProvider>.Instance);

        var service = new LiveSessionService(
            context,
            Mock.Of<ICurrentUserService>(),
            Mock.Of<ICourseAccessService>(),
            jitsiProvider,
            NullLogger<LiveSessionService>.Instance);

        var joinRes = await service.JoinLiveSessionAsync(session.Id, studentId, isAdmin: false);
        Assert.True(joinRes.IsSuccess);
        Assert.False(joinRes.Value.IsDailyPrebuilt);
        Assert.Null(joinRes.Value.Token);
        Assert.Equal("https://meet.jit.si/pragma-jitsi-room-123", joinRes.Value.MeetingUrl);
        Assert.DoesNotContain("?t=", joinRes.Value.MeetingUrl);
    }

    // 2. Live sessions: another cohort's teacher cannot create, update or cancel a session
    [Fact]
    public async Task LiveSession_OtherCohortTeacher_CannotCreateUpdateOrCancel()
    {
        using var context = CreateInMemoryDb();
        var ownerTeacherId = Guid.NewGuid();
        var otherTeacherId = Guid.NewGuid();

        var category = new Category { Name = "Net", Slug = "net" };
        context.Categories.Add(category);
        var course = new Course { Title = "C#", Slug = "csharp", Status = CourseStatus.Published, CategoryId = category.Id, InstructorId = ownerTeacherId };
        context.Courses.Add(course);
        var cohort = new Cohort { CourseId = course.Id, Name = "C1", TeacherId = ownerTeacherId, StartDate = DateTime.UtcNow.AddDays(-1) };
        context.Cohorts.Add(cohort);

        var session = new LiveSession
        {
            CohortId = cohort.Id,
            Title = "Owner Session",
            ScheduledStartUtc = DateTime.UtcNow.AddHours(2),
            DurationMinutes = 60,
            Status = LiveSessionStatus.Scheduled,
            MeetingUrl = "https://meet.jit.si/pragma-owner-room"
        };
        context.LiveSessions.Add(session);
        await context.SaveChangesAsync();

        var mockProvider = new Mock<ILiveRoomProvider>();
        mockProvider.Setup(p => p.IsEnabled).Returns(false);

        var service = new LiveSessionService(
            context,
            Mock.Of<ICurrentUserService>(),
            Mock.Of<ICourseAccessService>(),
            mockProvider.Object,
            NullLogger<LiveSessionService>.Instance);

        var createRes = await service.CreateLiveSessionAsync(
            new CreateLiveSessionDto(cohort.Id, "Hijack", DateTime.UtcNow.AddHours(3), 60, "https://meet.jit.si/pragma-hijack"),
            otherTeacherId,
            isAdmin: false);
        Assert.False(createRes.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, createRes.Error.Type);

        var updateRes = await service.UpdateLiveSessionAsync(
            session.Id,
            new UpdateLiveSessionDto("Edited", DateTime.UtcNow.AddHours(3), 60, "https://meet.jit.si/pragma-hijack"),
            otherTeacherId,
            isAdmin: false);
        Assert.False(updateRes.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, updateRes.Error.Type);

        var cancelRes = await service.CancelLiveSessionAsync(session.Id, otherTeacherId, isAdmin: false);
        Assert.False(cancelRes.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, cancelRes.Error.Type);
    }

    // 4. AI Quiz Hint must depend on the actual question (not static Dependency Inversion text) and never reveal the answer
    [Fact]
    public async Task AiMentor_QuizHint_DependsOnActualQuestion_AndNeverRevealsAnswer()
    {
        using var context = CreateInMemoryDb();
        var studentId = Guid.NewGuid();
        var instructorId = Guid.NewGuid();

        var category = new Category { Name = "SQL", Slug = "sql" };
        context.Categories.Add(category);
        var course = new Course { Title = "SQL", Slug = "sql", Status = CourseStatus.Published, CategoryId = category.Id, InstructorId = instructorId };
        context.Courses.Add(course);
        var module = new Pragma.Domain.Entities.Module { CourseId = course.Id, Title = "M1", OrderIndex = 1 };
        context.Modules.Add(module);
        var lesson = new Lesson { ModuleId = module.Id, Title = "L1", Type = LessonType.Video, OrderIndex = 1, IsPreview = true };
        context.Lessons.Add(lesson);
        var quiz = new Quiz { LessonId = lesson.Id, Title = "SQL Quiz" };
        context.Quizzes.Add(quiz);

        var q1 = new Question { QuizId = quiz.Id, Text = "SQL-də CLUSTERED INDEX cədvəldə sətirləri necə saxlayır?", Points = 10, OrderIndex = 1 };
        q1.Options.Add(new AnswerOption { Text = "Fiziki olaraq sıralanmış şəkildə", IsCorrect = true });
        q1.Options.Add(new AnswerOption { Text = "Təsadüfi ardıcıllıqla", IsCorrect = false });

        var q2 = new Question { QuizId = quiz.Id, Text = "HTTP 401 Unauthorized status kodu nəyi bildirir?", Points = 10, OrderIndex = 2 };
        q2.Options.Add(new AnswerOption { Text = "Autentifikasiya tələb olunur", IsCorrect = true });
        q2.Options.Add(new AnswerOption { Text = "Resurs silinib", IsCorrect = false });

        context.Questions.AddRange(q1, q2);
        await context.SaveChangesAsync();

        var mockUser = new Mock<ICurrentUserService>();
        mockUser.Setup(u => u.UserId).Returns(studentId);
        var accessService = new CourseAccessService(context);
        var aiService = new AiMentorService(context, mockUser.Object, accessService, new AiSettings());

        var hint1 = await aiService.GetQuizQuestionHintAsync(quiz.Id, q1.Id);
        var hint2 = await aiService.GetQuizQuestionHintAsync(quiz.Id, q2.Id);

        Assert.True(hint1.IsSuccess);
        Assert.True(hint2.IsSuccess);
        Assert.NotEqual(hint1.Value.SocraticHint, hint2.Value.SocraticHint);
        Assert.DoesNotContain("Fiziki olaraq sıralanmış", hint1.Value.SocraticHint, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Autentifikasiya tələb olunur", hint2.Value.SocraticHint, StringComparison.OrdinalIgnoreCase);
    }
}
