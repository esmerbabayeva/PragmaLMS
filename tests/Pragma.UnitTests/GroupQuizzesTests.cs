using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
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

public class GroupQuizzesTests
{
    private static AppDbContext CreateContext()
    {
        return new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options);
    }

    private static HybridCache CreateHybridCache()
    {
        var services = new ServiceCollection();
        #pragma warning disable EXTEXP0018
        services.AddHybridCache();
        #pragma warning restore EXTEXP0018
        return services.BuildServiceProvider().GetRequiredService<HybridCache>();
    }

    [Fact]
    public async Task TeacherAssignsQuiz_GroupStudentSeesIt_OtherGroupAndDroppedStudentDoNot_AndCacheInvalidates()
    {
        using var context = CreateContext();
        var cache = CreateHybridCache();

        var teacherId = Guid.NewGuid();
        var studentAId = Guid.NewGuid();
        var studentBId = Guid.NewGuid();
        var droppedStudentId = Guid.NewGuid();

        var category = new Category { Name = "Backend", Slug = $"backend-{Guid.NewGuid():N}" };
        var course = new Course
        {
            Title = ".NET 10",
            Slug = $"dotnet-{Guid.NewGuid():N}",
            Status = CourseStatus.Published,
            CategoryId = category.Id,
            InstructorId = teacherId
        };
        var cohortA = new Cohort { CourseId = course.Id, Name = "Group A", TeacherId = teacherId, StartDate = DateTime.UtcNow.AddDays(-5) };
        var cohortB = new Cohort { CourseId = course.Id, Name = "Group B", TeacherId = teacherId, StartDate = DateTime.UtcNow.AddDays(-5) };

        context.AddRange(category, course, cohortA, cohortB);
        context.CohortEnrollments.AddRange(
            new CohortEnrollment { CohortId = cohortA.Id, StudentId = studentAId, Status = CohortEnrollmentStatus.Enrolled },
            new CohortEnrollment { CohortId = cohortA.Id, StudentId = droppedStudentId, Status = CohortEnrollmentStatus.Dropped },
            new CohortEnrollment { CohortId = cohortB.Id, StudentId = studentBId, Status = CohortEnrollmentStatus.Enrolled }
        );
        await context.SaveChangesAsync();

        var lookup = new Mock<IUserLookupService>();
        lookup.Setup(l => l.GetUsersByIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, UserBasicInfoDto>());

        var groupService = new GroupService(context, lookup.Object, cache);
        var templateService = new QuizTemplateService(context, new CreateQuizTemplateValidator());
        var assignmentService = new QuizAssignmentService(context, new CreateQuizAssignmentValidator(), Mock.Of<IQuizService>(), cache);

        // Warm up cache before quiz exists
        var initialDetail = await groupService.GetGroupDetailAsync(cohortA.Id, studentAId, isAdmin: false);
        Assert.True(initialDetail.IsSuccess);
        Assert.Empty(initialDetail.Value.Quizzes!);

        // Teacher creates template and assigns quiz to Group A
        var tplRes = await templateService.CreateTemplateAsync(new CreateQuizTemplateDto(
            Title: "Midterm Template",
            Description: null,
            DefaultTimeLimitMinutes: 20,
            DefaultPassingScorePercentage: 70,
            DefaultPointsPerQuestion: 10,
            DefaultMaxAttempts: 2,
            CourseId: course.Id,
            Questions: new List<TemplateQuestionDto>
            {
                new("2+2?", 10, 1, null, new List<TemplateOptionDto> { new("4", true), new("5", false) })
            }), teacherId, isAdmin: false);
        Assert.True(tplRes.IsSuccess);

        var assignRes = await assignmentService.CreateAssignmentAsync(new CreateQuizAssignmentDto(
            TemplateId: tplRes.Value,
            CohortId: cohortA.Id,
            CourseId: null,
            StudentIds: null,
            LessonId: null,
            CustomTitle: "Group A Midterm",
            CustomDescription: null,
            CustomTimeLimitMinutes: 25,
            PassingScorePercentage: 70,
            PointsPerQuestion: 10,
            MaxAttempts: 2,
            StartDateUtc: DateTime.UtcNow.AddMinutes(-5),
            EndDateUtc: DateTime.UtcNow.AddDays(2)), teacherId, isAdmin: false);
        Assert.True(assignRes.IsSuccess);

        // Student A sees it in GetGroupDetailAsync and GetMyGroupsAsync
        var detailA = await groupService.GetGroupDetailAsync(cohortA.Id, studentAId, isAdmin: false);
        Assert.True(detailA.IsSuccess);
        var quizA = Assert.Single(detailA.Value.Quizzes!);
        Assert.Equal("Group A Midterm", quizA.Title);
        Assert.Equal("active", quizA.Status);
        Assert.True(quizA.CanStart);

        var myGroupsA = await groupService.GetMyGroupsAsync(studentAId, isAdmin: false, isTeacher: false, isInstructor: false);
        Assert.True(myGroupsA.IsSuccess);
        var cardA = Assert.Single(myGroupsA.Value);
        Assert.Single(cardA.Quizzes!);

        // Student B does NOT see Group A's quiz
        var myGroupsB = await groupService.GetMyGroupsAsync(studentBId, isAdmin: false, isTeacher: false, isInstructor: false);
        Assert.True(myGroupsB.IsSuccess);
        var cardB = Assert.Single(myGroupsB.Value);
        Assert.Empty(cardB.Quizzes!);

        var detailBOnA = await groupService.GetGroupDetailAsync(cohortA.Id, studentBId, isAdmin: false);
        Assert.False(detailBOnA.IsSuccess);

        // Dropped student does NOT see it in GetActiveAssignmentsForStudentAsync
        var droppedAssignments = await assignmentService.GetActiveAssignmentsForStudentAsync(droppedStudentId);
        Assert.True(droppedAssignments.IsSuccess);
        Assert.Empty(droppedAssignments.Value);

        // Pausing (toggle active) invalidates cache immediately
        var toggleRes = await assignmentService.ToggleActiveStatusAsync(assignRes.Value, teacherId, isAdmin: false);
        Assert.True(toggleRes.IsSuccess);
        Assert.False(toggleRes.Value);

        var detailAfterPause = await groupService.GetGroupDetailAsync(cohortA.Id, studentAId, isAdmin: false);
        Assert.Empty(detailAfterPause.Value.Quizzes!);

        // Re-activating and deleting also invalidates cache
        await assignmentService.ToggleActiveStatusAsync(assignRes.Value, teacherId, isAdmin: false);
        var detailAfterResume = await groupService.GetGroupDetailAsync(cohortA.Id, studentAId, isAdmin: false);
        Assert.Single(detailAfterResume.Value.Quizzes!);

        var deleteRes = await assignmentService.DeleteAssignmentAsync(assignRes.Value, teacherId, isAdmin: false);
        Assert.True(deleteRes.IsSuccess);
        var detailAfterDelete = await groupService.GetGroupDetailAsync(cohortA.Id, studentAId, isAdmin: false);
        Assert.Empty(detailAfterDelete.Value.Quizzes!);
    }

    [Fact]
    public async Task CreateQuizAssignmentValidator_RejectsEmptyCohortIdWithoutCourseOrStudents()
    {
        var validator = new CreateQuizAssignmentValidator();
        var dto = new CreateQuizAssignmentDto(
            TemplateId: Guid.NewGuid(),
            CohortId: Guid.Empty,
            CourseId: null,
            StudentIds: null,
            LessonId: null,
            CustomTitle: "Test",
            CustomDescription: null,
            CustomTimeLimitMinutes: null,
            PassingScorePercentage: 70,
            PointsPerQuestion: null,
            MaxAttempts: 1,
            StartDateUtc: null,
            EndDateUtc: null);

        var result = await validator.ValidateAsync(dto);
        Assert.False(result.IsValid);
    }
}
