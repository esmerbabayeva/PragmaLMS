using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Quizzes;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.IntegrationTests;

public class QuizSessionAiBlockIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public QuizSessionAiBlockIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient Client, Guid LessonId, Guid QuizId, Guid QuestionId, Guid CorrectId)> ArrangeAsync()
    {
        var client = _factory.CreateClient();
        var reg = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto(
            "Quiz", "Tələbə", $"qs_{Guid.NewGuid():N}@pragma.edu.az", $"Qs!{Guid.NewGuid():N}1aA", Role: UserRoles.Student));
        var auth = (await reg.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        var categoryId = await db.Categories.AsNoTracking().Select(c => c.Id).FirstAsync();
        var course = new Course { Title = "Sessiya kursu", Slug = "qs-" + Guid.NewGuid().ToString("N")[..8], CategoryId = categoryId, InstructorId = Guid.NewGuid(), Status = CourseStatus.Published, IsFree = true };
        var module = new Module { Title = "M1", OrderIndex = 1, Course = course };
        var lesson = new Lesson { Title = "Dərs", OrderIndex = 1, Module = module, Type = LessonType.Markdown, Content = "Mətn" };
        var correct = new AnswerOption { Text = "4", IsCorrect = true };
        var question = new Question { Text = "2 + 2 = ?", Points = 10, OrderIndex = 1 };
        question.Options.Add(correct);
        question.Options.Add(new AnswerOption { Text = "5" });
        var quiz = new Quiz { Title = "Test", Lesson = lesson, PassingScorePercentage = 60, MaxAttempts = 0, TimeLimitMinutes = 10 };
        quiz.Questions.Add(question);
        db.Courses.Add(course);
        db.Modules.Add(module);
        db.Lessons.Add(lesson);
        db.Quizzes.Add(quiz);
        db.Enrollments.Add(new Enrollment { CourseId = course.Id, StudentId = auth.User.Id });
        await db.SaveChangesAsync();
        return (client, lesson.Id, quiz.Id, question.Id, correct.Id);
    }

    private static async Task ShouldBeBlockedAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Ai.BlockedDuringQuiz");
    }

    [Fact]
    public async Task ActiveQuizSession_BlocksAiUntilSubmit()
    {
        var (client, lessonId, quizId, questionId, correctId) = await ArrangeAsync();

        (await client.PostAsJsonAsync("/api/ai/ask", new { question = "Yekun bal necə hesablanır?" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/api/quizzes/session/active")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await client.GetAsync($"/api/quizzes/{quizId}/for-taking")).StatusCode.Should().Be(HttpStatusCode.OK);

        var active = (await client.GetFromJsonAsync<ActiveQuizSessionDto>("/api/quizzes/session/active"))!;
        active.QuizId.Should().Be(quizId);
        active.ExpiresAtUtc.Should().BeAfter(DateTime.UtcNow.AddMinutes(10));
        await ShouldBeBlockedAsync(await client.PostAsJsonAsync("/api/ai/ask", new { question = "Yekun bal necə hesablanır?" }));
        await ShouldBeBlockedAsync(await client.PostAsJsonAsync($"/api/lessons/{lessonId}/ai-ask", new { question = "Bu dərsi izah et" }));

        var submit = await client.PostAsJsonAsync($"/api/quizzes/{quizId}/submit", new SubmitQuizRequestDto(new[] { new SubmitQuizAnswerDto(questionId, correctId) }));
        submit.StatusCode.Should().Be(HttpStatusCode.OK);

        (await client.GetAsync("/api/quizzes/session/active")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.PostAsJsonAsync("/api/ai/ask", new { question = "Yekun bal necə hesablanır?" })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SocraticHint_IsAlwaysForbiddenForStudent()
    {
        var (client, _, quizId, questionId, _) = await ArrangeAsync();

        await ShouldBeBlockedAsync(await client.GetAsync($"/api/quizzes/{quizId}/questions/{questionId}/hint"));
    }

    [Fact]
    public async Task ViewingLessonQuizWithoutOpeningIt_DoesNotStartSession()
    {
        var (client, lessonId, _, _, _) = await ArrangeAsync();

        (await client.GetAsync($"/api/lessons/{lessonId}/quiz")).StatusCode.Should().Be(HttpStatusCode.OK);

        (await client.GetAsync("/api/quizzes/session/active")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }
}
