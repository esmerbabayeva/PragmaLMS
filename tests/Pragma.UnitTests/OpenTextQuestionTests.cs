using Microsoft.EntityFrameworkCore;
using Moq;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Quizzes;
using Pragma.Application.Services;
using Pragma.Application.Validators.Quizzes;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class OpenTextQuestionTests
{
    private sealed class FakeGrader(OpenAnswerGrade? grade) : IOpenAnswerGrader
    {
        public int Calls { get; private set; }

        public Task<OpenAnswerGrade?> GradeAsync(OpenAnswerGradingRequest request, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(grade);
        }
    }

    private static AppDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static async Task<(Quiz Quiz, Question Choice, AnswerOption Correct, Question Open)> SeedAsync(AppDbContext db, DeliveryMode mode)
    {
        var course = new Course { Title = "K", Slug = "k-" + Guid.NewGuid().ToString("N")[..6], InstructorId = Guid.NewGuid(), DeliveryMode = mode, Status = CourseStatus.Published };
        var module = new Module { Title = "M", OrderIndex = 1, Course = course };
        var lesson = new Lesson { Title = "L", OrderIndex = 1, Module = module };
        var correct = new AnswerOption { Text = "4", IsCorrect = true };
        var choice = new Question { Text = "2+2?", Points = 10, OrderIndex = 1, Type = QuestionType.SingleChoice };
        choice.Options.Add(correct);
        choice.Options.Add(new AnswerOption { Text = "5" });
        var open = new Question { Text = "DI nədir?", Points = 10, OrderIndex = 2, Type = QuestionType.OpenText, SampleAnswer = "Asılılıqların xaricdən verilməsi." };
        var quiz = new Quiz { Title = "Q", Lesson = lesson, PassingScorePercentage = 60, MaxAttempts = 0 };
        quiz.Questions.Add(choice);
        quiz.Questions.Add(open);
        db.Courses.Add(course);
        db.Quizzes.Add(quiz);
        await db.SaveChangesAsync();
        return (quiz, choice, correct, open);
    }

    private static QuizService Service(AppDbContext db, IOpenAnswerGrader? grader, Mock<IGamificationService>? gamification = null)
    {
        var access = new Mock<ICourseAccessService>();
        access.Setup(a => a.CanAccessLessonAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        return new QuizService(db, access.Object, new CreateQuizValidator(), gamification: gamification?.Object, grader: grader);
    }

    private static SubmitQuizRequestDto Answers(Question choice, AnswerOption correct, Question open, string text) =>
        new([new SubmitQuizAnswerDto(choice.Id, correct.Id), new SubmitQuizAnswerDto(open.Id, null, null, text)]);

    [Fact]
    public void GradeAnswer_OpenText_EmptyGetsZero_TextNeedsReview_ChoiceIsAutoGraded()
    {
        var open = new Question { Type = QuestionType.OpenText, Points = 10 };
        var correct = new AnswerOption { IsCorrect = true };
        var choice = new Question { Points = 5 };
        choice.Options.Add(correct);

        Assert.Equal(0, QuizService.GradeAnswer(open, new SubmitQuizAnswerDto(open.Id, null, null, "   ")).AwardedPoints);
        Assert.Null(QuizService.GradeAnswer(open, new SubmitQuizAnswerDto(open.Id, null, null, "cavab")).AwardedPoints);
        Assert.Equal(5, QuizService.GradeAnswer(choice, new SubmitQuizAnswerDto(choice.Id, correct.Id)).AwardedPoints);
        Assert.Equal(0, QuizService.GradeAnswer(choice, new SubmitQuizAnswerDto(choice.Id, Guid.NewGuid())).AwardedPoints);
    }

    [Fact]
    public void ApplyScore_SumsAwardedPoints_AndUsesPassingScore()
    {
        var q1 = new Question { Points = 10 };
        var q2 = new Question { Points = 10, Type = QuestionType.OpenText };
        var quiz = new Quiz { PassingScorePercentage = 60 };
        quiz.Questions.Add(q1);
        quiz.Questions.Add(q2);
        var attempt = new QuizAttempt { Status = QuizAttemptStatus.PendingReview };
        attempt.Answers.Add(new QuizAttemptAnswer { QuestionId = q1.Id, IsCorrect = false, AwardedPoints = 0 });
        attempt.Answers.Add(new QuizAttemptAnswer { QuestionId = q2.Id, TextAnswer = "x", AwardedPoints = 6 });

        QuizAttemptCompletion.ApplyScore(attempt, quiz);

        Assert.Equal(QuizAttemptStatus.Completed, attempt.Status);
        Assert.Equal(6, attempt.EarnedPoints);
        Assert.Equal(30.0, attempt.ScorePercentage);
        Assert.False(attempt.IsPassed);
    }

    [Theory]
    [InlineData("{\"points\": 7, \"feedback\": \"Yaxşı\"}", 10, 7)]
    [InlineData("```json\n{\"points\": 12.6, \"feedback\": \"x\"}\n```", 10, 10)]
    [InlineData("{\"points\": -3}", 10, 0)]
    [InlineData("{\"points\": 4.5}", 10, 5)]
    public void TryParseGrade_ParsesAndClamps(string text, int max, int expected)
    {
        Assert.Equal(expected, GeminiOpenAnswerGrader.TryParseGrade(text, max)!.Points);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("bal: 7")]
    [InlineData("{\"feedback\": \"no points\"}")]
    [InlineData("{broken")]
    public void TryParseGrade_InvalidAnswer_ReturnsNull(string? text)
    {
        Assert.Null(GeminiOpenAnswerGrader.TryParseGrade(text, 10));
    }

    [Fact]
    public async Task Submit_WithOpenText_AndNoAi_StaysPendingReview_WithoutXpOrPass()
    {
        await using var db = CreateDb();
        var (quiz, choice, correct, open) = await SeedAsync(db, DeliveryMode.Cohort);
        var gamification = new Mock<IGamificationService>();

        var result = await Service(db, null, gamification).SubmitQuizAsync(quiz.Id, Guid.NewGuid(), Answers(choice, correct, open, "Asılılıq inyeksiyası"));

        Assert.True(result.IsSuccess);
        Assert.Equal(QuizAttemptStatus.PendingReview, result.Value.Status);
        Assert.False(result.Value.IsPassed);
        Assert.True(result.Value.QuestionReviews.Single(r => r.QuestionId == open.Id).IsPendingReview);
        gamification.Verify(g => g.RecordActivityAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Submit_SelfPaced_AiGradesAutomatically_AndCompletes()
    {
        await using var db = CreateDb();
        var (quiz, choice, correct, open) = await SeedAsync(db, DeliveryMode.SelfPaced);
        var gamification = new Mock<IGamificationService>();

        var result = await Service(db, new FakeGrader(new OpenAnswerGrade(8, "Yaxşı izah")), gamification)
            .SubmitQuizAsync(quiz.Id, Guid.NewGuid(), Answers(choice, correct, open, "Asılılıqlar konstruktordan verilir"));

        Assert.Equal(QuizAttemptStatus.Completed, result.Value.Status);
        Assert.Equal(90.0, result.Value.ScorePercentage);
        Assert.True(result.Value.IsPassed);
        Assert.Equal(8, result.Value.QuestionReviews.Single(r => r.QuestionId == open.Id).AwardedPoints);
        gamification.Verify(g => g.RecordActivityAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Submit_SelfPaced_AiFails_StaysPendingReview()
    {
        await using var db = CreateDb();
        var (quiz, choice, correct, open) = await SeedAsync(db, DeliveryMode.SelfPaced);

        var result = await Service(db, new FakeGrader(null)).SubmitQuizAsync(quiz.Id, Guid.NewGuid(), Answers(choice, correct, open, "cavab"));

        Assert.Equal(QuizAttemptStatus.PendingReview, result.Value.Status);
    }

    [Fact]
    public async Task Submit_Cohort_AiOnlySuggests_TeacherMustConfirm()
    {
        await using var db = CreateDb();
        var (quiz, choice, correct, open) = await SeedAsync(db, DeliveryMode.Cohort);

        var result = await Service(db, new FakeGrader(new OpenAnswerGrade(9, "Təklif"))).SubmitQuizAsync(quiz.Id, Guid.NewGuid(), Answers(choice, correct, open, "cavab"));

        Assert.Equal(QuizAttemptStatus.PendingReview, result.Value.Status);
        var answer = await db.QuizAttemptAnswers.AsNoTracking().SingleAsync(a => a.QuestionId == open.Id);
        Assert.Equal(9, answer.AiSuggestedPoints);
        Assert.Null(answer.AwardedPoints);
    }

    [Fact]
    public async Task PendingAttempt_DoesNotCountAsPassedForGating()
    {
        await using var db = CreateDb();
        var (quiz, choice, correct, open) = await SeedAsync(db, DeliveryMode.Cohort);
        var studentId = Guid.NewGuid();
        await Service(db, null).SubmitQuizAsync(quiz.Id, studentId, Answers(choice, correct, open, "cavab"));

        var passed = await db.QuizAttempts.AnyAsync(a => a.StudentId == studentId && a.IsPassed && a.Status == QuizAttemptStatus.Completed);

        Assert.False(passed);
    }

    [Fact]
    public void ValidateGrades_RejectsUnknownMissingAndOutOfRange()
    {
        var open = new Question { Points = 10, Type = QuestionType.OpenText };
        var pending = new Dictionary<Guid, QuizAttemptAnswer> { [open.Id] = new() { QuestionId = open.Id, TextAnswer = "x" } };
        var questions = new Dictionary<Guid, Question> { [open.Id] = open };

        Assert.Equal("QuizReview.MissingGrade", QuizReviewService.ValidateGrades(pending, new Dictionary<Guid, GradeOpenAnswerDto>(), questions)!.Code);
        Assert.Equal("QuizReview.UnknownQuestion", QuizReviewService.ValidateGrades(pending, new Dictionary<Guid, GradeOpenAnswerDto> { [open.Id] = new(open.Id, 5), [Guid.Empty] = new(Guid.Empty, 1) }, questions)!.Code);
        Assert.Equal("QuizReview.PointsOutOfRange", QuizReviewService.ValidateGrades(pending, new Dictionary<Guid, GradeOpenAnswerDto> { [open.Id] = new(open.Id, 11) }, questions)!.Code);
        Assert.Null(QuizReviewService.ValidateGrades(pending, new Dictionary<Guid, GradeOpenAnswerDto> { [open.Id] = new(open.Id, 10) }, questions));
    }

    [Fact]
    public void QuizValidator_OpenTextRequiresSampleOrRubric_AndNoOptions()
    {
        var validator = new CreateQuizValidator();
        CreateQuizDto Quiz(CreateQuestionDto q) => new("T", null, 60, null, 0, [q]);

        Assert.False(validator.Validate(Quiz(new CreateQuestionDto("Açıq", 10, 1, null, [], QuestionType.OpenText))).IsValid);
        Assert.False(validator.Validate(Quiz(new CreateQuestionDto("Açıq", 10, 1, null, [new CreateAnswerOptionDto("a", true), new CreateAnswerOptionDto("b", false)], QuestionType.OpenText, "nümunə"))).IsValid);
        Assert.True(validator.Validate(Quiz(new CreateQuestionDto("Açıq", 10, 1, null, [], QuestionType.OpenText, null, "Rubrika"))).IsValid);
        Assert.True(validator.Validate(Quiz(new CreateQuestionDto("Seç", 10, 1, null, [new CreateAnswerOptionDto("a", true), new CreateAnswerOptionDto("b", false)]))).IsValid);
    }
}
