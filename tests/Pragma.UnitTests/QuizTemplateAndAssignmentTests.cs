using Microsoft.EntityFrameworkCore;
using Moq;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Quizzes;
using Pragma.Application.Services;
using Pragma.Application.Validators.Quizzes;
using Pragma.Application.Common;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class QuizTemplateAndAssignmentTests
{
    private static AppDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    [Fact]
    public async Task CreateTemplate_WithValidQuestions_ReturnsSuccess()
    {
        // Arrange
        using var context = CreateInMemoryContext();
        var validator = new CreateQuizTemplateValidator();
        var service = new QuizTemplateService(context, validator);

        var teacherId = Guid.NewGuid();
        var dto = new CreateQuizTemplateDto(
            Title: "C# 14 və .NET 10 Giriş Sınağı",
            Description: "Baza biliklərinin yoxlanışı",
            DefaultTimeLimitMinutes: 25,
            DefaultPassingScorePercentage: 70,
            DefaultPointsPerQuestion: 10,
            DefaultMaxAttempts: 3,
            CourseId: null,
            Questions: new List<TemplateQuestionDto>
            {
                new("Record struct nədir?", 10, 1, "C# 10 yeniliyi", new List<TemplateOptionDto>
                {
                    new("Dəyər tipli immutability təmin edən struktur", true),
                    new("Referans tipli sinif", false)
                }),
                new(".NET 10 hansı ildə buraxılıb?", 10, 2, null, new List<TemplateOptionDto>
                {
                    new("2026", true),
                    new("2020", false)
                })
            }
        );

        // Act
        var result = await service.CreateTemplateAsync(dto, teacherId, isAdmin: false);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotEqual(Guid.Empty, result.Value);

        var template = await context.QuizTemplates.FindAsync(result.Value);
        Assert.NotNull(template);
        Assert.Equal("C# 14 və .NET 10 Giriş Sınağı", template.Title);
        Assert.Equal(teacherId, template.TeacherId);
    }

    [Fact]
    public async Task CreateAssignment_FromTemplate_CopiesQuestionsSnapshot()
    {
        // Arrange
        using var context = CreateInMemoryContext();
        var templateValidator = new CreateQuizTemplateValidator();
        var templateService = new QuizTemplateService(context, templateValidator);

        var teacherId = Guid.NewGuid();
        var cohortId = Guid.NewGuid();

        var templateDto = new CreateQuizTemplateDto(
            Title: "Onion Architecture Test",
            Description: "Şablon",
            DefaultTimeLimitMinutes: 20,
            DefaultPassingScorePercentage: 70,
            DefaultPointsPerQuestion: 10,
            DefaultMaxAttempts: 3,
            CourseId: null,
            Questions: new List<TemplateQuestionDto>
            {
                new("Domain qatı xarici asılılıq daşıyırmı?", 10, 1, null, new List<TemplateOptionDto>
                {
                    new("Xeyr, Domain ən daxili qatdır", true),
                    new("Bəli, Infrastructure-dan asılıdır", false)
                })
            }
        );

        var templateResult = await templateService.CreateTemplateAsync(templateDto, teacherId, isAdmin: false);
        Assert.True(templateResult.IsSuccess);
        var templateId = templateResult.Value;

        var assignmentValidator = new CreateQuizAssignmentValidator();
        var legacyQuizMock = new Mock<IQuizService>();
        var assignmentService = new QuizAssignmentService(context, assignmentValidator, legacyQuizMock.Object);

        var assignDto = new CreateQuizAssignmentDto(
            TemplateId: templateId,
            CohortId: cohortId,
            CourseId: null,
            StudentIds: null,
            LessonId: null,
            CustomTitle: "Qrup BE-102 üçün Sınaq İmtahanı",
            CustomDescription: "Fərdi qrup imtahanı",
            CustomTimeLimitMinutes: 35, // 20 əvəzinə 35 dəqiqə
            PassingScorePercentage: 75, // 70 əvəzinə 75%
            PointsPerQuestion: 20,       // 10 əvəzinə 20 bal
            MaxAttempts: 2,
            StartDateUtc: DateTime.UtcNow.AddMinutes(-5),
            EndDateUtc: DateTime.UtcNow.AddDays(7)
        );

        // Act
        var assignResult = await assignmentService.CreateAssignmentAsync(assignDto, teacherId, isAdmin: false);

        // Assert
        Assert.True(assignResult.IsSuccess);
        var assignment = await context.QuizAssignments.FindAsync(assignResult.Value);
        Assert.NotNull(assignment);
        Assert.Equal("Qrup BE-102 üçün Sınaq İmtahanı", assignment.Title);
        Assert.Equal(35, assignment.CustomTimeLimitMinutes);
        Assert.Equal(75, assignment.PassingScorePercentage);
        Assert.Equal(20, assignment.PointsPerQuestion);
        Assert.Contains("Domain qatı xarici asılılıq daşıyırmı?", assignment.QuestionsSnapshotJson);
        Assert.Contains("\"points\":20", assignment.QuestionsSnapshotJson);
    }

    [Fact]
    public async Task DataIntegrity_WhenTemplateQuestionsChange_AssignmentSnapshotRemainsUnchanged()
    {
        // Arrange
        using var context = CreateInMemoryContext();
        var templateValidator = new CreateQuizTemplateValidator();
        var templateService = new QuizTemplateService(context, templateValidator);
        var teacherId = Guid.NewGuid();

        var templateDto = new CreateQuizTemplateDto(
            Title: "Orijinal Şablon",
            Description: null,
            DefaultTimeLimitMinutes: 15,
            DefaultPassingScorePercentage: 70,
            DefaultPointsPerQuestion: 10,
            DefaultMaxAttempts: 3,
            CourseId: null,
            Questions: new List<TemplateQuestionDto>
            {
                new("Sual 1: İlkin sual mətnidir", 10, 1, null, new List<TemplateOptionDto>
                {
                    new("Cavab A", true),
                    new("Cavab B", false)
                })
            }
        );

        var templateResult = await templateService.CreateTemplateAsync(templateDto, teacherId, isAdmin: false);
        var templateId = templateResult.Value;

        var assignmentValidator = new CreateQuizAssignmentValidator();
        var legacyQuizMock = new Mock<IQuizService>();
        var assignmentService = new QuizAssignmentService(context, assignmentValidator, legacyQuizMock.Object);

        var assignDto = new CreateQuizAssignmentDto(
            TemplateId: templateId,
            CohortId: Guid.NewGuid(),
            CourseId: null,
            StudentIds: null,
            LessonId: null,
            CustomTitle: null,
            CustomDescription: null,
            CustomTimeLimitMinutes: null,
            PassingScorePercentage: null,
            PointsPerQuestion: null,
            MaxAttempts: null,
            StartDateUtc: null,
            EndDateUtc: null
        );

        var assignResult = await assignmentService.CreateAssignmentAsync(assignDto, teacherId, isAdmin: false);
        var assignmentId = assignResult.Value;

        // Act: Müəllim şablondakı sualı tamamilə dəyişir
        var updateDto = new UpdateQuizTemplateDto(
            Title: "Dəyişdirilmiş Şablon",
            Description: "Yeni təsvir",
            DefaultTimeLimitMinutes: 30,
            DefaultPassingScorePercentage: 80,
            DefaultPointsPerQuestion: 25,
            DefaultMaxAttempts: 1,
            CourseId: null,
            Questions: new List<TemplateQuestionDto>
            {
                new("TAMAMİLƏ YENİ VƏ FƏRQLİ SUAL", 25, 1, null, new List<TemplateOptionDto>
                {
                    new("Yeni Cavab 1", true),
                    new("Yeni Cavab 2", false)
                })
            }
        );

        var updateResult = await templateService.UpdateTemplateAsync(templateId, updateDto, teacherId, isAdmin: false);
        Assert.True(updateResult.IsSuccess);

        // Assert: Artıq təyin edilmiş Assignment-ın sual snapshot-u toxunulmaz qalmalıdır!
        var assignment = await context.QuizAssignments.FindAsync(assignmentId);
        Assert.NotNull(assignment);
        Assert.Contains("Sual 1: İlkin sual mətnidir", assignment.QuestionsSnapshotJson);
        Assert.DoesNotContain("TAMAMİLƏ YENİ VƏ FƏRQLİ SUAL", assignment.QuestionsSnapshotJson);
    }

    [Fact]
    public async Task GetAssignmentForTaking_WhenDeadlinePassed_ReturnsForbidden()
    {
        // Arrange
        using var context = CreateInMemoryContext();
        var assignmentValidator = new CreateQuizAssignmentValidator();
        var legacyQuizMock = new Mock<IQuizService>();
        var assignmentService = new QuizAssignmentService(context, assignmentValidator, legacyQuizMock.Object);

        var studentId = Guid.NewGuid();
        var expiredAssignment = new QuizAssignment
        {
            TemplateId = Guid.NewGuid(),
            TeacherId = Guid.NewGuid(),
            Title = "Vaxtı Bitmiş İmtahan",
            IsActive = true,
            StartDateUtc = DateTime.UtcNow.AddDays(-10),
            EndDateUtc = DateTime.UtcNow.AddMinutes(-5), // 5 dəqiqə əvvəl bitib!
            StudentIdsJson = System.Text.Json.JsonSerializer.Serialize(new[] { studentId }),
            QuestionsSnapshotJson = "[{\"text\":\"Sual 1\",\"points\":10,\"orderIndex\":1,\"options\":[{\"text\":\"A\",\"isCorrect\":true},{\"text\":\"B\",\"isCorrect\":false}]}]"
        };

        context.QuizAssignments.Add(expiredAssignment);
        await context.SaveChangesAsync();

        // Act
        var result = await assignmentService.GetAssignmentForTakingAsync(expiredAssignment.Id, studentId);

        // Assert
        Assert.False(result.IsSuccess);
        Assert.Equal("QuizAssignment.DeadlinePassed", result.Error.Code);
    }

    [Fact]
    public async Task SubmitAssignment_CorrectOption_ScoresFullPoints()
    {
        using var context = CreateInMemoryContext();
        var (service, assignment, studentId) = await ArrangeAssignmentAsync(context);

        var taking = (await service.GetAssignmentForTakingAsync(assignment.Id, studentId)).Value;
        var question = taking.Questions.Single();
        var correct = question.Options.First(o => o.Text == "A");

        var result = await service.SubmitAssignmentAsync(assignment.Id, studentId,
            new SubmitQuizRequestDto(new List<SubmitQuizAnswerDto> { new(question.Id, correct.Id, new List<Guid> { correct.Id }) }));

        Assert.True(result.IsSuccess);
        Assert.Equal(100.0, result.Value.ScorePercentage);
        Assert.Equal(1, result.Value.CorrectAnswers);
        Assert.True(result.Value.IsPassed);

        var savedAttempt = await context.QuizAttempts.SingleAsync(a => a.QuizAssignmentId == assignment.Id);
        Assert.Equal(studentId, savedAttempt.StudentId);
        Assert.Null(savedAttempt.QuizId);
    }

    [Fact]
    public async Task SubmitAssignment_WrongOrUnknownOption_ScoresZero()
    {
        using var context = CreateInMemoryContext();
        var (service, assignment, studentId) = await ArrangeAssignmentAsync(context, maxAttempts: 3);

        var taking = (await service.GetAssignmentForTakingAsync(assignment.Id, studentId)).Value;
        var question = taking.Questions.Single();
        var wrong = question.Options.First(o => o.Text == "B");

        var wrongResult = await service.SubmitAssignmentAsync(assignment.Id, studentId,
            new SubmitQuizRequestDto(new List<SubmitQuizAnswerDto> { new(question.Id, wrong.Id) }));
        var randomResult = await service.SubmitAssignmentAsync(assignment.Id, studentId,
            new SubmitQuizRequestDto(new List<SubmitQuizAnswerDto> { new(Guid.NewGuid(), Guid.NewGuid()) }));

        Assert.Equal(0.0, wrongResult.Value.ScorePercentage);
        Assert.False(wrongResult.Value.IsPassed);
        Assert.Equal(0.0, randomResult.Value.ScorePercentage);
    }

    [Fact]
    public async Task GetAssignmentForTaking_ReturnsStableIds()
    {
        using var context = CreateInMemoryContext();
        var (service, assignment, studentId) = await ArrangeAssignmentAsync(context);

        var first = (await service.GetAssignmentForTakingAsync(assignment.Id, studentId)).Value;
        var second = (await service.GetAssignmentForTakingAsync(assignment.Id, studentId)).Value;

        Assert.Equal(first.Questions.Single().Id, second.Questions.Single().Id);
        Assert.Equal(first.Questions.Single().Options.Select(o => o.Id), second.Questions.Single().Options.Select(o => o.Id));
    }

    [Fact]
    public async Task TakeAndSubmit_StudentNotAssigned_ReturnsForbidden()
    {
        using var context = CreateInMemoryContext();
        var (service, assignment, _) = await ArrangeAssignmentAsync(context);
        var outsider = Guid.NewGuid();

        var take = await service.GetAssignmentForTakingAsync(assignment.Id, outsider);
        var submit = await service.SubmitAssignmentAsync(assignment.Id, outsider, new SubmitQuizRequestDto(new List<SubmitQuizAnswerDto>()));

        Assert.Equal(ErrorType.Forbidden, take.Error.Type);
        Assert.Equal(ErrorType.Forbidden, submit.Error.Type);
        Assert.Empty(context.QuizAttempts);
    }

    [Theory]
    [InlineData(CohortEnrollmentStatus.Dropped, false)]
    [InlineData(CohortEnrollmentStatus.Enrolled, true)]
    public async Task Take_CohortAssignment_RequiresActiveCohortEnrollment(CohortEnrollmentStatus status, bool allowed)
    {
        using var context = CreateInMemoryContext();
        var (service, assignment, studentId) = await ArrangeAssignmentAsync(context);
        var cohortId = Guid.NewGuid();
        assignment.CohortId = cohortId;
        assignment.StudentIdsJson = null;
        context.CohortEnrollments.Add(new CohortEnrollment { CohortId = cohortId, StudentId = studentId, Status = status });
        await context.SaveChangesAsync();

        var take = await service.GetAssignmentForTakingAsync(assignment.Id, studentId);

        Assert.Equal(allowed, take.IsSuccess);
    }

    [Fact]
    public async Task Submit_InactiveOrNotStartedAssignment_ReturnsForbidden()
    {
        using var context = CreateInMemoryContext();
        var (service, assignment, studentId) = await ArrangeAssignmentAsync(context);
        var empty = new SubmitQuizRequestDto(new List<SubmitQuizAnswerDto>());

        assignment.IsActive = false;
        await context.SaveChangesAsync();
        var inactive = await service.SubmitAssignmentAsync(assignment.Id, studentId, empty);

        assignment.IsActive = true;
        assignment.StartDateUtc = DateTime.UtcNow.AddDays(1);
        await context.SaveChangesAsync();
        var notStarted = await service.SubmitAssignmentAsync(assignment.Id, studentId, empty);

        Assert.Equal("QuizAssignment.Inactive", inactive.Error.Code);
        Assert.Equal("QuizAssignment.NotStarted", notStarted.Error.Code);
    }

    private static async Task<(QuizAssignmentService Service, QuizAssignment Assignment, Guid StudentId)> ArrangeAssignmentAsync(
        AppDbContext context, int maxAttempts = 1)
    {
        var service = new QuizAssignmentService(context, new CreateQuizAssignmentValidator(), new Mock<IQuizService>().Object);
        var studentId = Guid.NewGuid();
        var assignment = new QuizAssignment
        {
            TemplateId = Guid.NewGuid(),
            TeacherId = Guid.NewGuid(),
            Title = "Canlı Sınaq",
            IsActive = true,
            PassingScorePercentage = 70,
            MaxAttempts = maxAttempts,
            StudentIdsJson = System.Text.Json.JsonSerializer.Serialize(new[] { studentId }),
            QuestionsSnapshotJson = "[{\"text\":\"Sual 1\",\"points\":10,\"orderIndex\":1,\"options\":[{\"text\":\"A\",\"isCorrect\":true},{\"text\":\"B\",\"isCorrect\":false}]}]"
        };

        context.QuizAssignments.Add(assignment);
        await context.SaveChangesAsync();
        return (service, assignment, studentId);
    }
}
