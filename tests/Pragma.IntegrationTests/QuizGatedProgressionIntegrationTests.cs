using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Progress;
using Pragma.Application.DTOs.Quizzes;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.IntegrationTests;

public class QuizGatedProgressionIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public QuizGatedProgressionIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task LessonAfterQuiz_IsLockedUntilQuizPassedWithPassingScore()
    {
        var client = _factory.CreateClient();
        var reg = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto(
            "Ardıcıl", "Tələbə", $"gate_{Guid.NewGuid():N}@pragma.edu.az", $"Gt!{Guid.NewGuid():N}1aA", Role: UserRoles.Student));
        var auth = (await reg.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        Guid courseId, lesson3Id, quizId, questionId, correctId, wrongId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            var categoryId = await db.Categories.AsNoTracking().Select(c => c.Id).FirstAsync();
            var course = new Course { Title = "Ardıcıl kurs", Slug = "gate-" + Guid.NewGuid().ToString("N")[..8], CategoryId = categoryId, InstructorId = Guid.NewGuid(), Status = CourseStatus.Published, IsFree = true };
            var module = new Module { Title = "M1", OrderIndex = 1, Course = course };
            var lessons = Enumerable.Range(1, 3).Select(i => new Lesson { Title = "Dərs " + i, OrderIndex = i, Module = module, Type = LessonType.Markdown, Content = "Mətn " + i }).ToArray();
            var correct = new AnswerOption { Text = "4", IsCorrect = true };
            var wrong = new AnswerOption { Text = "5", IsCorrect = false };
            var question = new Question { Text = "2 + 2 = ?", Points = 10, OrderIndex = 1 };
            question.Options.Add(correct);
            question.Options.Add(wrong);
            var quiz = new Quiz { Title = "Bölmə testi", Lesson = lessons[1], PassingScorePercentage = 60, MaxAttempts = 0 };
            quiz.Questions.Add(question);
            db.Courses.Add(course);
            db.Modules.Add(module);
            db.Lessons.AddRange(lessons);
            db.Quizzes.Add(quiz);
            db.Enrollments.Add(new Enrollment { CourseId = course.Id, StudentId = auth.User.Id });
            await db.SaveChangesAsync();
            (courseId, lesson3Id, quizId, questionId, correctId, wrongId) = (course.Id, lessons[2].Id, quiz.Id, question.Id, correct.Id, wrong.Id);
        }

        var lockedRes = await client.GetAsync($"/api/lessons/{lesson3Id}");
        lockedRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await lockedRes.Content.ReadAsStringAsync()).Should().Contain("Lesson.Locked");

        var progress = (await client.GetFromJsonAsync<CourseProgressSummaryDto>($"/api/courses/{courseId}/progress"))!;
        progress.LockedLessonIds.Should().Contain(lesson3Id);
        progress.UnlockHint.Should().Contain("60%");

        var fail = await client.PostAsJsonAsync($"/api/quizzes/{quizId}/submit", new SubmitQuizRequestDto(new[] { new SubmitQuizAnswerDto(questionId, wrongId) }));
        fail.StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync($"/api/lessons/{lesson3Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var pass = await client.PostAsJsonAsync($"/api/quizzes/{quizId}/submit", new SubmitQuizRequestDto(new[] { new SubmitQuizAnswerDto(questionId, correctId) }));
        (await pass.Content.ReadFromJsonAsync<QuizResultDto>())!.IsPassed.Should().BeTrue();

        (await client.GetAsync($"/api/lessons/{lesson3Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        var after = (await client.GetFromJsonAsync<CourseProgressSummaryDto>($"/api/courses/{courseId}/progress"))!;
        after.LockedLessonIds.Should().BeEmpty();
        after.AllQuizzesPassed.Should().BeTrue();
        after.CompletedLessonIds.Should().HaveCount(1, "quizi keçmək quiz dərsini avtomatik tamamlayır");
    }
}
