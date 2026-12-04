using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Quizzes;
using Pragma.Application.Services;
using Pragma.Application.Validators.Quizzes;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Pragma.Infrastructure.Services;
using Xunit;

namespace Pragma.UnitTests;

/// <summary>
/// Mərhələ 4 auditi: XP yalnız bir dəfə, AI kvotası servisi, kohort qeydiyyatı məlumatı.
/// </summary>
public class Stage4AuditFixesTests
{
    private static AppDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static Mock<ICurrentUserService> User(Guid id, string role = UserRoles.Student)
    {
        var user = new Mock<ICurrentUserService>();
        user.Setup(u => u.UserId).Returns(id);
        user.Setup(u => u.IsInRole(It.IsAny<string>())).Returns((string r) => r == role);
        return user;
    }

    private static Mock<IUserLookupService> Lookup(bool isPro = false)
    {
        var lookup = new Mock<IUserLookupService>();
        lookup.Setup(l => l.GetUserByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync((Guid id, CancellationToken _) => new UserBasicInfoDto(id, "Test", "t@test.az", isPro));
        lookup.Setup(l => l.GetUsersByIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync(new Dictionary<Guid, UserBasicInfoDto>());
        return lookup;
    }

    private static Mock<ICourseAccessService> OpenAccess()
    {
        var access = new Mock<ICourseAccessService>();
        access.Setup(a => a.CanAccessLessonAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        access.Setup(a => a.CanAccessCourseAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        return access;
    }

    private static async Task<int> XpAsync(AppDbContext db, Guid userId) =>
        (await db.UserStreaks.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId))?.TotalXp ?? 0;

    [Fact]
    public async Task ToggleCompleteRepeatedly_AwardsXpOnlyOnFirstCompletion()
    {
        await using var db = CreateDb();
        var studentId = Guid.NewGuid();
        var course = new Course { Title = "K", Slug = "k-" + Guid.NewGuid().ToString("N")[..6], InstructorId = Guid.NewGuid() };
        var module = new Module { Title = "M", OrderIndex = 1, Course = course };
        var lesson = new Lesson { Title = "L1", OrderIndex = 1, Module = module };
        db.AddRange(course, module, lesson);
        db.Enrollments.Add(new Enrollment { CourseId = course.Id, StudentId = studentId });
        await db.SaveChangesAsync();
        var user = User(studentId);
        var gamification = new GamificationService(db, user.Object, Lookup().Object);
        var progress = new LearningProgressService(db, user.Object, OpenAccess().Object, null, gamification);

        Assert.True((await progress.ToggleLessonCompleteAsync(lesson.Id)).IsSuccess);
        var afterFirst = await XpAsync(db, studentId);
        for (var i = 0; i < 5; i++)
            Assert.True((await progress.ToggleLessonCompleteAsync(lesson.Id)).IsSuccess);

        Assert.True(afterFirst > 0);
        Assert.Equal(afterFirst, await XpAsync(db, studentId));
        var row = await db.LessonProgresses.AsNoTracking().SingleAsync();
        Assert.False(row.IsCompleted);
        Assert.NotNull(row.CompletedAtUtc);
    }

    [Fact]
    public async Task QuizSubmit_FailedAttemptsGiveNoXp_OnlyFirstPassDoes()
    {
        await using var db = CreateDb();
        var studentId = Guid.NewGuid();
        var course = new Course { Title = "K", Slug = "k-" + Guid.NewGuid().ToString("N")[..6], InstructorId = Guid.NewGuid() };
        var module = new Module { Title = "M", OrderIndex = 1, Course = course };
        var lesson = new Lesson { Title = "L1", OrderIndex = 1, Module = module };
        var correct = new AnswerOption { Text = "4", IsCorrect = true };
        var wrong = new AnswerOption { Text = "5", IsCorrect = false };
        var question = new Question { Text = "2+2", Points = 10, OrderIndex = 1 };
        question.Options.Add(correct);
        question.Options.Add(wrong);
        var quiz = new Quiz { Title = "Q", Lesson = lesson, PassingScorePercentage = 60, MaxAttempts = 0 };
        quiz.Questions.Add(question);
        db.AddRange(course, module, lesson, quiz);
        db.Enrollments.Add(new Enrollment { CourseId = course.Id, StudentId = studentId });
        await db.SaveChangesAsync();
        var user = User(studentId);
        var gamification = new GamificationService(db, user.Object, Lookup().Object);
        var service = new QuizService(db, OpenAccess().Object, new CreateQuizValidator(), null, null, gamification);
        SubmitQuizRequestDto Answer(AnswerOption o) => new(new[] { new SubmitQuizAnswerDto(question.Id, o.Id) });

        for (var i = 0; i < 4; i++)
            await service.SubmitQuizAsync(quiz.Id, studentId, Answer(wrong));
        var afterFails = await XpAsync(db, studentId);
        await service.SubmitQuizAsync(quiz.Id, studentId, Answer(correct));
        var afterFirstPass = await XpAsync(db, studentId);
        await service.SubmitQuizAsync(quiz.Id, studentId, Answer(correct));

        Assert.Equal(0, afterFails);
        Assert.True(afterFirstPass > 0);
        Assert.Equal(afterFirstPass, await XpAsync(db, studentId));
    }

    private static AiQuotaService Quota(IMemoryCache cache, Guid userId, string role = UserRoles.Student, bool isPro = false, int limit = 2) =>
        new(cache, User(userId, role).Object, new AiSettings { FreeDailyLimit = limit }, Lookup(isPro).Object);

    [Fact]
    public async Task AiQuota_FreeStudentLimited_RefundRestoresSlot()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var quota = Quota(cache, Guid.NewGuid());

        Assert.True(await quota.TryConsumeAsync());
        Assert.True(await quota.TryConsumeAsync());
        Assert.False(await quota.TryConsumeAsync());
        quota.Refund();
        var dto = await quota.GetQuotaAsync();

        Assert.Equal(1, dto.UsedToday);
        Assert.Equal(1, dto.RemainingToday);
        Assert.True(await quota.TryConsumeAsync());
    }

    [Theory]
    [InlineData(UserRoles.Student, true)]
    [InlineData(UserRoles.Teacher, false)]
    [InlineData(UserRoles.Instructor, false)]
    public async Task AiQuota_ProAndStaffAreUnlimited(string role, bool isPro)
    {
        var quota = Quota(new MemoryCache(new MemoryCacheOptions()), Guid.NewGuid(), role, isPro, limit: 1);

        for (var i = 0; i < 5; i++)
            Assert.True(await quota.TryConsumeAsync());
        Assert.True((await quota.GetQuotaAsync()).IsUnlimited);
    }

    [Fact]
    public async Task EnrollInCohortCourse_ReportsJoinedCohortOrNoOpenCohort()
    {
        await using var db = CreateDb();
        var withCohort = new Course { Title = "A", Slug = "a-" + Guid.NewGuid().ToString("N")[..6], InstructorId = Guid.NewGuid(), Status = CourseStatus.Published, DeliveryMode = DeliveryMode.Cohort };
        var withoutCohort = new Course { Title = "B", Slug = "b-" + Guid.NewGuid().ToString("N")[..6], InstructorId = Guid.NewGuid(), Status = CourseStatus.Published, DeliveryMode = DeliveryMode.Cohort };
        var category = new Category { Name = "Test" };
        withCohort.Category = category;
        withoutCohort.Category = category;
        db.Courses.AddRange(withCohort, withoutCohort);
        db.Cohorts.Add(new Cohort { Name = "FE-1", Course = withCohort, TeacherId = Guid.NewGuid(), Status = CohortStatus.Active, StartDate = DateTime.UtcNow.AddDays(-1) });
        await db.SaveChangesAsync();
        var service = new EnrollmentService(db, Lookup().Object, new EnrollmentSettings { FreeMaxActiveCourses = 5 });
        var studentId = Guid.NewGuid();

        var joined = await service.EnrollAsync(withCohort.Id, studentId);
        var none = await service.EnrollAsync(withoutCohort.Id, studentId);

        Assert.True(joined.IsSuccess, joined.IsSuccess ? null : joined.Error.Message);
        Assert.Equal("FE-1", joined.Value.JoinedCohortName);
        Assert.False(joined.Value.NoOpenCohort);
        Assert.True(none.Value.NoOpenCohort);
        Assert.Null(none.Value.JoinedCohortId);
    }
}
