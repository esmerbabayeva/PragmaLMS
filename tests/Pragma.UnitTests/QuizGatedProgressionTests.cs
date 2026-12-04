using Microsoft.EntityFrameworkCore;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Quizzes;
using Pragma.Application.Services;
using Pragma.Application.Validators.Quizzes;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

/// <summary>
/// Quiz əsaslı ardıcıl irəliləmə: quizi olan dərsdən sonrakı dərslər quiz ≥ keçid balı ilə keçilənə qədər kilidlidir.
/// </summary>
public class QuizGatedProgressionTests
{
    private sealed class Fixture
    {
        public AppDbContext Db = null!;
        public Guid StudentId = Guid.NewGuid();
        public Course Course = null!;
        public Lesson[] Lessons = null!;
        public Quiz Quiz = null!;
        public Question Question = null!;
        public AnswerOption Correct = null!;
        public AnswerOption Wrong = null!;
        public Mock<ICurrentUserService> User = new();
        public LessonGatingService Gating = null!;
        public LearningProgressService Progress = null!;
        public QuizService QuizService = null!;
    }

    private static async Task<Fixture> CreateAsync(string role = UserRoles.Student, int maxAttempts = 0)
    {
        var f = new Fixture { Db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options) };
        f.Course = new Course { Title = "Kurs", Slug = "kurs-" + Guid.NewGuid().ToString("N")[..6], InstructorId = Guid.NewGuid() };
        var module = new Module { Title = "M1", OrderIndex = 1, Course = f.Course };
        f.Lessons = Enumerable.Range(1, 4).Select(i => new Lesson { Title = "L" + i, OrderIndex = i, Module = module }).ToArray();
        f.Correct = new AnswerOption { Text = "Düz", IsCorrect = true };
        f.Wrong = new AnswerOption { Text = "Səhv", IsCorrect = false };
        f.Question = new Question { Text = "Sual", Points = 10, OrderIndex = 1 };
        f.Question.Options.Add(f.Correct);
        f.Question.Options.Add(f.Wrong);
        f.Quiz = new Quiz { Title = "Bölmə testi", Lesson = f.Lessons[1], PassingScorePercentage = 60, MaxAttempts = maxAttempts };
        f.Quiz.Questions.Add(f.Question);
        f.Db.AddRange(f.Course, module);
        f.Db.Lessons.AddRange(f.Lessons);
        f.Db.Quizzes.Add(f.Quiz);
        f.Db.Enrollments.Add(new Enrollment { CourseId = f.Course.Id, StudentId = f.StudentId });
        await f.Db.SaveChangesAsync();

        f.User.Setup(u => u.UserId).Returns(f.StudentId);
        f.User.Setup(u => u.IsInRole(It.IsAny<string>())).Returns((string r) => r == role);
        var access = new Mock<ICourseAccessService>();
        access.Setup(a => a.CanAccessLessonAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        access.Setup(a => a.CanAccessCourseAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        f.Gating = new LessonGatingService(f.Db, f.User.Object);
        f.Progress = new LearningProgressService(f.Db, f.User.Object, access.Object, f.Gating);
        f.QuizService = new QuizService(f.Db, access.Object, new CreateQuizValidator(), f.Gating, f.Progress);
        return f;
    }

    private static SubmitQuizRequestDto Answer(Fixture f, bool correct) =>
        new(new[] { new SubmitQuizAnswerDto(f.Question.Id, correct ? f.Correct.Id : f.Wrong.Id) });

    [Fact]
    public async Task LessonsAfterUnpassedQuiz_AreLocked_QuizLessonItselfIsOpen()
    {
        var f = await CreateAsync();

        var state = await f.Gating.GetCourseStateAsync(f.Course.Id, f.StudentId);

        Assert.DoesNotContain(f.Lessons[0].Id, state.LockedLessons.Keys);
        Assert.DoesNotContain(f.Lessons[1].Id, state.LockedLessons.Keys);
        Assert.Contains(f.Lessons[2].Id, state.LockedLessons.Keys);
        Assert.Contains(f.Lessons[3].Id, state.LockedLessons.Keys);
        Assert.False(state.AllQuizzesPassed);
        Assert.Contains("ən azı 60%", f.Gating.DescribeLock(state.LockedLessons[f.Lessons[2].Id]));
    }

    [Fact]
    public async Task FailingAttempt_KeepsLock_PassingAttempt_UnlocksAndCompletesQuizLesson()
    {
        var f = await CreateAsync();

        var fail = await f.QuizService.SubmitQuizAsync(f.Quiz.Id, f.StudentId, Answer(f, correct: false));
        var stillLocked = await f.Gating.GetLockAsync(f.Lessons[2].Id, f.StudentId);
        var pass = await f.QuizService.SubmitQuizAsync(f.Quiz.Id, f.StudentId, Answer(f, correct: true));
        var afterPass = await f.Gating.GetCourseStateAsync(f.Course.Id, f.StudentId);

        Assert.True(fail.IsSuccess);
        Assert.False(fail.Value.IsPassed);
        Assert.NotNull(stillLocked);
        Assert.True(pass.Value.IsPassed);
        Assert.Empty(afterPass.LockedLessons);
        Assert.True(afterPass.AllQuizzesPassed);
        Assert.True(await f.Db.LessonProgresses.AnyAsync(p => p.LessonId == f.Lessons[1].Id && p.StudentId == f.StudentId && p.IsCompleted));
    }

    [Fact]
    public async Task UnlimitedAttempts_WhenMaxAttemptsIsZero_LimitedOtherwise()
    {
        var unlimited = await CreateAsync(maxAttempts: 0);
        for (var i = 0; i < 5; i++)
            Assert.True((await unlimited.QuizService.SubmitQuizAsync(unlimited.Quiz.Id, unlimited.StudentId, Answer(unlimited, false))).IsSuccess);

        var limited = await CreateAsync(maxAttempts: 1);
        await limited.QuizService.SubmitQuizAsync(limited.Quiz.Id, limited.StudentId, Answer(limited, false));
        var blocked = await limited.QuizService.SubmitQuizAsync(limited.Quiz.Id, limited.StudentId, Answer(limited, true));
        Assert.Equal("Quiz.MaxAttempts", blocked.Error.Code);
    }

    [Fact]
    public async Task LockedLesson_CannotBeCompleted_AndQuizLessonRequiresPassingQuiz()
    {
        var f = await CreateAsync();

        var locked = await f.Progress.ToggleLessonCompleteAsync(f.Lessons[2].Id);
        var quizLesson = await f.Progress.ToggleLessonCompleteAsync(f.Lessons[1].Id);
        var openLesson = await f.Progress.ToggleLessonCompleteAsync(f.Lessons[0].Id);

        Assert.Equal("Lesson.Locked", locked.Error.Code);
        Assert.Equal("Lesson.QuizRequired", quizLesson.Error.Code);
        Assert.True(openLesson.IsSuccess);
    }

    [Fact]
    public async Task GatingDoesNotApplyToInstructorOrTeacher()
    {
        var f = await CreateAsync(role: UserRoles.Instructor);

        var state = await f.Gating.GetCourseStateAsync(f.Course.Id, f.StudentId);

        Assert.Empty(state.LockedLessons);
        Assert.Null(await f.Gating.GetLockAsync(f.Lessons[3].Id, f.StudentId));
    }

    [Fact]
    public async Task CourseProgress_ReportsLockedLessonsAndUnlockHint()
    {
        var f = await CreateAsync();

        var progress = await f.Progress.GetCourseProgressAsync(f.Course.Id);

        Assert.True(progress.IsSuccess, progress.IsSuccess ? null : progress.Error.Message);
        Assert.Equal(new[] { f.Lessons[2].Id, f.Lessons[3].Id }.OrderBy(x => x), progress.Value.LockedLessonIds!.OrderBy(x => x));
        Assert.Contains("«L2»", progress.Value.UnlockHint);
        Assert.False(progress.Value.AllQuizzesPassed);
    }
}
