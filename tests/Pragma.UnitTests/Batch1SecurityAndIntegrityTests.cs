using System.Reflection;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Pragma.API.Controllers;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.LiveSession;
using Pragma.Application.DTOs.Quizzes;
using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class Batch1SecurityAndIntegrityTests
{
    private static AppDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"Pragma_Batch1_{Guid.NewGuid()}")
            .Options;
        return new AppDbContext(options);
    }

    // =========================================================================
    // F01: CourseAccessService.CanManageCourseAsync ownership
    // =========================================================================

    [Fact]
    public async Task F01_CanManageCourseAsync_DeniesUnrelatedTeacherAndCohortTeacherAndEmptyInstructor()
    {
        using var context = CreateInMemoryDb();
        var ownerInstructorId = Guid.NewGuid();
        var unrelatedTeacherId = Guid.NewGuid();
        var cohortTeacherId = Guid.NewGuid();

        var category = new Category { Name = "Cat", Slug = "cat" };
        context.Categories.Add(category);

        var ownedCourse = new Course
        {
            Title = "Owned Course",
            Slug = "owned-course",
            Status = CourseStatus.Published,
            CategoryId = category.Id,
            InstructorId = ownerInstructorId
        };
        var emptyInstructorCourse = new Course
        {
            Title = "Orphan Course",
            Slug = "orphan-course",
            Status = CourseStatus.Published,
            CategoryId = category.Id,
            InstructorId = Guid.Empty
        };
        context.Courses.AddRange(ownedCourse, emptyInstructorCourse);

        var cohort = new Cohort
        {
            CourseId = ownedCourse.Id,
            Name = "Cohort 1",
            TeacherId = cohortTeacherId,
            StartDate = DateTime.UtcNow
        };
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var mockUserLookup = new Mock<IUserLookupService>();
        mockUserLookup.Setup(u => u.GetUserIdsInRoleAsync(UserRoles.Teacher, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid> { unrelatedTeacherId, cohortTeacherId });
        mockUserLookup.Setup(u => u.GetUserIdsInRoleAsync(UserRoles.Instructor, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid> { ownerInstructorId });

        var accessService = new CourseAccessService(context, mockUserLookup.Object);

        Assert.True(await accessService.CanManageCourseAsync(ownedCourse.Id, ownerInstructorId, isAdmin: false));
        Assert.True(await accessService.CanManageCourseAsync(ownedCourse.Id, Guid.NewGuid(), isAdmin: true));

        // Unrelated teacher must NOT manage another instructor's course
        Assert.False(await accessService.CanManageCourseAsync(ownedCourse.Id, unrelatedTeacherId, isAdmin: false));
        // Cohort teacher must NOT edit course content unless they are Course.InstructorId
        Assert.False(await accessService.CanManageCourseAsync(ownedCourse.Id, cohortTeacherId, isAdmin: false));
        // Empty InstructorId must NOT grant access to non-admins
        Assert.False(await accessService.CanManageCourseAsync(emptyInstructorCourse.Id, unrelatedTeacherId, isAdmin: false));
    }

    // =========================================================================
    // F03 (O13): Official score counts missing components as 0, provisional redistributes
    // =========================================================================

    [Fact]
    public void F03a_CalculateFinalScore_FinishedCohortWithMissingMini_IsOfficialAndMiniCountsAsZero()
    {
        var (score, isProvisional) = AcademicGradeService.CalculateFinalScore(
            quizAvg: 80m,
            miniScore: null,
            finalScore: 90m,
            quizWeight: 30m,
            miniWeight: 30m,
            finalWeight: 40m,
            isCohortFinished: true);

        Assert.False(isProvisional);
        Assert.Equal(60.0m, score); // 80*0.3 + 0*0.3 + 90*0.4
    }

    [Fact]
    public void F03b_CalculateFinalScore_FinalGradedWithMissingComponents_IsOfficial()
    {
        var (score, isProvisional) = AcademicGradeService.CalculateFinalScore(
            quizAvg: null,
            miniScore: null,
            finalScore: 90m,
            quizWeight: 30m,
            miniWeight: 30m,
            finalWeight: 40m,
            isCohortFinished: false);

        Assert.False(isProvisional);
        Assert.Equal(36.0m, score); // 0*0.3 + 0*0.3 + 90*0.4
    }

    [Fact]
    public void F03c_CalculateFinalScore_NotFinishedWithMissingComponent_IsProvisionalOverPresentComponents()
    {
        var (score, isProvisional) = AcademicGradeService.CalculateFinalScore(
            quizAvg: 80m,
            miniScore: 70m,
            finalScore: null,
            quizWeight: 30m,
            miniWeight: 30m,
            finalWeight: 40m,
            isCohortFinished: false);

        Assert.True(isProvisional);
        Assert.Equal(75.0m, score); // (80*30 + 70*30) / 60
    }

    [Fact]
    public void F03d_CalculateFinalScore_AllComponentsFinished_IsOfficial()
    {
        var (score, isProvisional) = AcademicGradeService.CalculateFinalScore(
            quizAvg: 80m,
            miniScore: 85m,
            finalScore: 90m,
            quizWeight: 30m,
            miniWeight: 30m,
            finalWeight: 40m,
            isCohortFinished: true);

        Assert.False(isProvisional);
        Assert.Equal(85.5m, score);
    }

    [Fact]
    public void F03e_CalculateFinalScore_RoundsOnlyOnceAtTheEnd()
    {
        // Quiz ortalaması 66.84 əvvəlcədən yuvarlaqlaşdırılsaydı (66.8) nəticə 20.0 olardı; düzgün nəticə 20.1-dir.
        var (score, _) = AcademicGradeService.CalculateFinalScore(
            quizAvg: 66.84m,
            miniScore: 0m,
            finalScore: 0m,
            quizWeight: 30m,
            miniWeight: 30m,
            finalWeight: 40m,
            isCohortFinished: true);

        Assert.Equal(20.0m, Math.Round(66.8m * 0.3m, 1, MidpointRounding.AwayFromZero));
        Assert.Equal(20.1m, score);
    }

    // =========================================================================
    // F04: Central Pro access check (QuizService.SubmitQuizAsync & LearningProgressService.GetResumeStateAsync)
    // =========================================================================

    [Fact]
    public async Task F04_QuizSubmitAndProgressResume_BlockExpiredProUserOnProCourse()
    {
        using var context = CreateInMemoryDb();
        var studentId = Guid.NewGuid();
        var instructorId = Guid.NewGuid();

        var category = new Category { Name = "AI", Slug = "ai" };
        context.Categories.Add(category);

        var course = new Course
        {
            Title = "Pro Course",
            Slug = "pro-course",
            Status = CourseStatus.Published,
            IsPro = true,
            CategoryId = category.Id,
            InstructorId = instructorId
        };
        context.Courses.Add(course);

        var module = new Pragma.Domain.Entities.Module { CourseId = course.Id, Title = "Mod 1", OrderIndex = 1 };
        context.Modules.Add(module);

        var lesson = new Lesson { ModuleId = module.Id, Title = "Lesson 1", Type = LessonType.Video, OrderIndex = 1, IsPreview = false };
        context.Lessons.Add(lesson);

        var quiz = new Quiz { LessonId = lesson.Id, Title = "Quiz 1", PassingScorePercentage = 70, MaxAttempts = 3 };
        context.Quizzes.Add(quiz);

        var question = new Question { QuizId = quiz.Id, Text = "Q1?", Points = 10, OrderIndex = 1 };
        context.Questions.Add(question);
        var option = new AnswerOption { QuestionId = question.Id, Text = "A", IsCorrect = true };
        context.AnswerOptions.Add(option);

        context.Enrollments.Add(new Enrollment { CourseId = course.Id, StudentId = studentId });
        await context.SaveChangesAsync();

        var mockUserLookup = new Mock<IUserLookupService>();
        mockUserLookup.Setup(u => u.GetUserByIdAsync(studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserBasicInfoDto(studentId, "Expired Pro", "exp@pragma.edu.az", IsPro: false));

        var mockCurrentUser = new Mock<ICurrentUserService>();
        mockCurrentUser.Setup(u => u.UserId).Returns(studentId);

        var accessService = new CourseAccessService(context, mockUserLookup.Object);
        var quizService = new QuizService(context, accessService, new Mock<IValidator<CreateQuizDto>>().Object);
        var progressService = new LearningProgressService(context, mockCurrentUser.Object, accessService);

        var submitResult = await quizService.SubmitQuizAsync(
            quiz.Id,
            studentId,
            new SubmitQuizRequestDto(new List<SubmitQuizAnswerDto> { new(question.Id, option.Id) }));

        Assert.False(submitResult.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, submitResult.Error.Type);

        var resumeResult = await progressService.GetResumeStateAsync(course.Id);
        Assert.False(resumeResult.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, resumeResult.Error.Type);
    }

    // =========================================================================
    // F05: LiveSessionService blocks Dropped students, Ended & past-end-time sessions
    // =========================================================================

    [Fact]
    public async Task F05_LiveSessionService_BlocksDroppedStudents_And_EndedOrPastEndSessions()
    {
        using var context = CreateInMemoryDb();
        var teacherId = Guid.NewGuid();
        var droppedStudentId = Guid.NewGuid();
        var activeStudentId = Guid.NewGuid();

        var category = new Category { Name = "Net", Slug = "net" };
        context.Categories.Add(category);

        var course = new Course { Title = "C#", Slug = "csharp", Status = CourseStatus.Published, CategoryId = category.Id, InstructorId = teacherId };
        context.Courses.Add(course);

        var cohort = new Cohort { CourseId = course.Id, Name = "C1", TeacherId = teacherId, StartDate = DateTime.UtcNow.AddDays(-1) };
        context.Cohorts.Add(cohort);

        context.CohortEnrollments.Add(new CohortEnrollment
        {
            CohortId = cohort.Id,
            StudentId = droppedStudentId,
            Status = CohortEnrollmentStatus.Dropped
        });
        context.CohortEnrollments.Add(new CohortEnrollment
        {
            CohortId = cohort.Id,
            StudentId = activeStudentId,
            Status = CohortEnrollmentStatus.Enrolled
        });

        var endedSession = new LiveSession
        {
            CohortId = cohort.Id,
            Title = "Ended Session",
            ScheduledStartUtc = DateTime.UtcNow.AddMinutes(-10),
            DurationMinutes = 60,
            Status = LiveSessionStatus.Ended,
            MeetingUrl = "https://meet.jit.si/pragma-ended"
        };
        var pastEndSession = new LiveSession
        {
            CohortId = cohort.Id,
            Title = "Past End Session",
            ScheduledStartUtc = DateTime.UtcNow.AddMinutes(-120),
            DurationMinutes = 60,
            Status = LiveSessionStatus.Live,
            LastHeartbeatUtc = DateTime.UtcNow.AddMinutes(-10),
            MeetingUrl = "https://meet.jit.si/pragma-past"
        };
        var activeSession = new LiveSession
        {
            CohortId = cohort.Id,
            Title = "Active Session",
            ScheduledStartUtc = DateTime.UtcNow.AddMinutes(-5),
            DurationMinutes = 60,
            Status = LiveSessionStatus.Live,
            MeetingUrl = "https://meet.jit.si/pragma-active"
        };
        context.LiveSessions.AddRange(endedSession, pastEndSession, activeSession);
        await context.SaveChangesAsync();

        var mockUser = new Mock<ICurrentUserService>();
        var mockAccess = new Mock<ICourseAccessService>();
        var mockProvider = new Mock<ILiveRoomProvider>();
        mockProvider.Setup(p => p.IsEnabled).Returns(false);

        var service = new LiveSessionService(context, mockUser.Object, mockAccess.Object, mockProvider.Object, NullLogger<LiveSessionService>.Instance);

        // Dropped student blocked on list, get, join
        var listRes = await service.GetCohortLiveSessionsAsync(cohort.Id, droppedStudentId, isAdmin: false);
        Assert.False(listRes.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, listRes.Error.Type);

        var getRes = await service.GetLiveSessionByIdAsync(activeSession.Id, droppedStudentId, isAdmin: false);
        Assert.False(getRes.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, getRes.Error.Type);

        var joinDroppedRes = await service.JoinLiveSessionAsync(activeSession.Id, droppedStudentId, isAdmin: false);
        Assert.False(joinDroppedRes.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, joinDroppedRes.Error.Type);

        // Ended session blocked even for teacher
        var joinEndedRes = await service.JoinLiveSessionAsync(endedSession.Id, teacherId, isAdmin: false);
        Assert.False(joinEndedRes.IsSuccess);

        // Past-end-time session blocked for active student and teacher
        var joinPastStudentRes = await service.JoinLiveSessionAsync(pastEndSession.Id, activeStudentId, isAdmin: false);
        Assert.False(joinPastStudentRes.IsSuccess);

        var joinPastTeacherRes = await service.JoinLiveSessionAsync(pastEndSession.Id, teacherId, isAdmin: false);
        Assert.False(joinPastTeacherRes.IsSuccess);
    }

    // =========================================================================
    // F07: FinalizeCohortGrades has [Authorize] policy
    // =========================================================================

    [Fact]
    public void F07_CohortsController_FinalizeCohortGrades_HasAuthorizePolicy()
    {
        var method = typeof(CohortsController).GetMethod(nameof(CohortsController.FinalizeCohortGrades));
        Assert.NotNull(method);
        var authAttr = method!.GetCustomAttribute<AuthorizeAttribute>();
        Assert.NotNull(authAttr);
        Assert.Equal(AuthorizationPolicies.CanManageCohorts, authAttr!.Policy);
    }

    // =========================================================================
    // F08 (access only): Quiz hint requires access to that quiz
    // =========================================================================

    [Fact]
    public async Task F08_GetQuizQuestionHintAsync_BlocksUnauthorizedStudent()
    {
        using var context = CreateInMemoryDb();
        var unauthorizedStudentId = Guid.NewGuid();
        var instructorId = Guid.NewGuid();

        var category = new Category { Name = "Sec", Slug = "sec" };
        context.Categories.Add(category);

        var course = new Course { Title = "Private", Slug = "private", Status = CourseStatus.Published, CategoryId = category.Id, InstructorId = instructorId };
        context.Courses.Add(course);
        var module = new Pragma.Domain.Entities.Module { CourseId = course.Id, Title = "M1", OrderIndex = 1 };
        context.Modules.Add(module);
        var lesson = new Lesson { ModuleId = module.Id, Title = "L1", Type = LessonType.Video, OrderIndex = 1, IsPreview = false };
        context.Lessons.Add(lesson);
        var quiz = new Quiz { LessonId = lesson.Id, Title = "Q1" };
        context.Quizzes.Add(quiz);
        var question = new Question { QuizId = quiz.Id, Text = "What is DI?", Points = 10, OrderIndex = 1 };
        context.Questions.Add(question);
        await context.SaveChangesAsync();

        var mockUser = new Mock<ICurrentUserService>();
        mockUser.Setup(u => u.UserId).Returns(unauthorizedStudentId);

        var accessService = new CourseAccessService(context);
        var aiService = new AiMentorService(context, mockUser.Object, accessService, new AiSettings());

        var result = await aiService.GetQuizQuestionHintAsync(quiz.Id, question.Id);
        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
    }
}
