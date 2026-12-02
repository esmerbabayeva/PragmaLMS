using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Quizzes;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Xunit;

namespace Pragma.IntegrationTests;

public class OpenTextReviewIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public OpenTextReviewIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient Client, Guid UserId)> CreateUserClientAsync(string role)
    {
        _factory.CreateClient();
        Guid userId;
        var email = $"ot_{role.ToLowerInvariant()}_{Guid.NewGuid():N}@pragma.edu.az";
        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { Email = email, UserName = email, FirstName = "Açıq", LastName = role, IsActive = true, EmailConfirmed = true };
            (await users.CreateAsync(user, CustomWebApplicationFactory.TestDefaultPassword)).Succeeded.Should().BeTrue();
            await users.AddToRoleAsync(user, role);
            userId = user.Id;
        }

        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, CustomWebApplicationFactory.TestDefaultPassword));
        login.EnsureSuccessStatusCode();
        var auth = (await login.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (client, userId);
    }

    [Fact]
    public async Task OpenTextAnswer_Submit_Pending_TeacherGrades_ThenPassedAndNextLessonUnlocked()
    {
        var (teacher, teacherId) = await CreateUserClientAsync(UserRoles.Teacher);
        var (otherTeacher, _) = await CreateUserClientAsync(UserRoles.Teacher);
        var (student, studentId) = await CreateUserClientAsync(UserRoles.Student);

        Guid quizId, openId, nextLessonId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            var categoryId = await db.Categories.AsNoTracking().Select(c => c.Id).FirstAsync();
            var course = new Course { Title = "Açıq suallar", Slug = "ot-" + Guid.NewGuid().ToString("N")[..8], CategoryId = categoryId, InstructorId = teacherId, Status = CourseStatus.Published, DeliveryMode = DeliveryMode.Cohort };
            var module = new Module { Title = "M", OrderIndex = 1, Course = course };
            var quizLesson = new Lesson { Title = "Quiz dərsi", OrderIndex = 1, Module = module, Type = LessonType.Markdown, Content = "x" };
            var nextLesson = new Lesson { Title = "Növbəti", OrderIndex = 2, Module = module, Type = LessonType.Markdown, Content = "y" };
            var open = new Question { Text = "SOLID-in S hərfi nədir?", Points = 10, OrderIndex = 1, Type = QuestionType.OpenText, SampleAnswer = "Single Responsibility" };
            var quiz = new Quiz { Title = "Açıq test", Lesson = quizLesson, PassingScorePercentage = 60, MaxAttempts = 0 };
            quiz.Questions.Add(open);
            db.Courses.Add(course);
            db.Lessons.AddRange(quizLesson, nextLesson);
            db.Quizzes.Add(quiz);
            db.Enrollments.Add(new Enrollment { CourseId = course.Id, StudentId = studentId });
            await db.SaveChangesAsync();
            (quizId, openId, nextLessonId) = (quiz.Id, open.Id, nextLesson.Id);
        }

        var taking = (await student.GetFromJsonAsync<QuizTakingDto>($"/api/quizzes/{quizId}"))!;
        taking.Questions.Single().Type.Should().Be(QuestionType.OpenText);
        taking.Questions.Single().Options.Should().BeEmpty();

        var submit = await student.PostAsJsonAsync($"/api/quizzes/{quizId}/submit",
            new SubmitQuizRequestDto([new SubmitQuizAnswerDto(openId, null, null, "Single Responsibility: hər sinfin bir məsuliyyəti olur.")]));
        submit.StatusCode.Should().Be(HttpStatusCode.OK);
        var pendingResult = (await submit.Content.ReadFromJsonAsync<QuizResultDto>())!;
        pendingResult.Status.Should().Be(QuizAttemptStatus.PendingReview);
        pendingResult.IsPassed.Should().BeFalse();
        (await student.GetAsync($"/api/lessons/{nextLessonId}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var list = (await teacher.GetFromJsonAsync<PagedResult<PendingQuizReviewItemDto>>("/api/quiz-reviews/pending?pageSize=100"))!;
        list.Items.Should().Contain(i => i.AttemptId == pendingResult.AttemptId);
        var foreign = (await otherTeacher.GetFromJsonAsync<PagedResult<PendingQuizReviewItemDto>>("/api/quiz-reviews/pending?pageSize=100"))!;
        foreign.Items.Should().NotContain(i => i.AttemptId == pendingResult.AttemptId);
        (await otherTeacher.GetAsync($"/api/quiz-reviews/{pendingResult.AttemptId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await student.GetAsync("/api/quiz-reviews/pending")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var detail = (await teacher.GetFromJsonAsync<QuizReviewDetailDto>($"/api/quiz-reviews/{pendingResult.AttemptId}"))!;
        detail.Answers.Single().NeedsReview.Should().BeTrue();
        detail.Answers.Single().SampleAnswer.Should().Be("Single Responsibility");

        var tooMany = await teacher.PostAsJsonAsync($"/api/quiz-reviews/{pendingResult.AttemptId}/grade", new GradeQuizAttemptDto([new GradeOpenAnswerDto(openId, 11)]));
        tooMany.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var grade = await teacher.PostAsJsonAsync($"/api/quiz-reviews/{pendingResult.AttemptId}/grade", new GradeQuizAttemptDto([new GradeOpenAnswerDto(openId, 9, "Düzgün, qısa izah.")]));
        grade.StatusCode.Should().Be(HttpStatusCode.OK);
        var graded = (await grade.Content.ReadFromJsonAsync<QuizResultDto>())!;
        graded.Status.Should().Be(QuizAttemptStatus.Completed);
        graded.ScorePercentage.Should().Be(90.0);
        graded.IsPassed.Should().BeTrue();

        (await teacher.PostAsJsonAsync($"/api/quiz-reviews/{pendingResult.AttemptId}/grade", new GradeQuizAttemptDto([new GradeOpenAnswerDto(openId, 9)])))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await student.GetAsync($"/api/lessons/{nextLessonId}")).StatusCode.Should().Be(HttpStatusCode.OK);
        var attempts = (await student.GetFromJsonAsync<List<QuizAttemptSummaryDto>>($"/api/quizzes/{quizId}/my-attempts"))!;
        attempts.Single().Status.Should().Be(QuizAttemptStatus.Completed);
    }
}
