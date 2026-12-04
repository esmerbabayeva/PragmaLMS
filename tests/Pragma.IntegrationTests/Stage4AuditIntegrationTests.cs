using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Account;
using Pragma.Application.DTOs.AiMentor;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Gamification;
using Pragma.Application.DTOs.Lessons;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.IntegrationTests;

public class Stage4AuditIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public Stage4AuditIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient Client, Guid UserId)> NewStudentAsync()
    {
        var client = _factory.CreateClient();
        var res = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto(
            "Audit", "Tələbə", $"stage4_{Guid.NewGuid():N}@pragma.edu.az", $"St4!{Guid.NewGuid():N}1aA", Role: UserRoles.Student));
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = (await res.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (client, auth.User.Id);
    }

    [Fact]
    public async Task ParallelPreferenceUpdates_BothSucceed_AndBothValuesArePersisted()
    {
        var (client, _) = await NewStudentAsync();

        var responses = await Task.WhenAll(
            client.PutAsJsonAsync("/api/v1/account/preferences", new { preferredLanguage = "en" }),
            client.PutAsJsonAsync("/api/v1/account/preferences", new { themePreference = "light" }),
            client.PutAsJsonAsync("/api/v1/account/preferences", new { dailyGoalMinutes = 45 }));

        responses.Select(r => r.StatusCode).Should().AllBeEquivalentTo(HttpStatusCode.OK);
        var profile = (await client.GetFromJsonAsync<AccountProfileDto>("/api/v1/account/me"))!;
        profile.PreferredLanguage.Should().Be("en");
        profile.ThemePreference.Should().Be("light");
        profile.DailyGoalMinutes.Should().Be(45);
    }

    [Fact]
    public async Task NewStudent_ParallelStatsReads_DoNotCreateStreakOrXp()
    {
        var (client, userId) = await NewStudentAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 3)
            .Select(_ => client.GetAsync("/api/gamification/my-stats")));

        responses.Select(r => r.StatusCode).Should().AllBeEquivalentTo(HttpStatusCode.OK);
        var stats = (await client.GetFromJsonAsync<UserGamificationStatsDto>("/api/gamification/my-stats"))!;
        stats.TotalXp.Should().Be(0);
        stats.CurrentStreak.Should().Be(0);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        (await db.UserStreaks.AsNoTracking().AnyAsync(s => s.UserId == userId)).Should().BeFalse();
    }

    [Fact]
    public async Task LessonDetail_ReturnsLastSavedVideoPosition()
    {
        var (client, userId) = await NewStudentAsync();
        Guid lessonId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            var categoryId = await db.Categories.AsNoTracking().Select(c => c.Id).FirstAsync();
            var course = new Course { Title = "Mövqe", Slug = "pos-" + Guid.NewGuid().ToString("N")[..8], CategoryId = categoryId, InstructorId = Guid.NewGuid(), Status = CourseStatus.Published };
            var module = new Module { Title = "M", OrderIndex = 1, Course = course };
            var lesson = new Lesson { Title = "Video", OrderIndex = 1, Module = module, Type = LessonType.Video, VideoUrl = "https://www.youtube.com/watch?v=2yJgwwDcgV8", DurationSeconds = 600 };
            db.Courses.Add(course);
            db.Modules.Add(module);
            db.Lessons.Add(lesson);
            db.Enrollments.Add(new Enrollment { CourseId = course.Id, StudentId = userId });
            await db.SaveChangesAsync();
            lessonId = lesson.Id;
        }

        var save = await client.PutAsJsonAsync($"/api/lessons/{lessonId}/video-position", new { currentPositionSeconds = 137, durationSeconds = 600 });
        save.StatusCode.Should().Be(HttpStatusCode.OK);

        var detail = (await client.GetFromJsonAsync<LessonDetailDto>($"/api/lessons/{lessonId}"))!;
        detail.LastPositionSeconds.Should().Be(137);
    }

    [Fact]
    public async Task NewStudent_EnrollAndPartialVideoPositions_StaysAtZeroXp()
    {
        var (client, userId) = await NewStudentAsync();
        Guid courseId, lessonId, zeroDurationLessonId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            var categoryId = await db.Categories.AsNoTracking().Select(c => c.Id).FirstAsync();
            var course = new Course { Title = "XP", Slug = "xp-" + Guid.NewGuid().ToString("N")[..8], CategoryId = categoryId, InstructorId = Guid.NewGuid(), Status = CourseStatus.Published };
            var module = new Module { Title = "M", OrderIndex = 1, Course = course };
            var lesson = new Lesson { Title = "V1", OrderIndex = 1, Module = module, Type = LessonType.Video, VideoUrl = "https://www.youtube.com/watch?v=2yJgwwDcgV8", DurationSeconds = 600 };
            var zeroDuration = new Lesson { Title = "V2", OrderIndex = 2, Module = module, Type = LessonType.Video, VideoUrl = "https://www.youtube.com/watch?v=2yJgwwDcgV8", DurationSeconds = 0 };
            db.Courses.Add(course);
            db.Modules.Add(module);
            db.Lessons.AddRange(lesson, zeroDuration);
            await db.SaveChangesAsync();
            (courseId, lessonId, zeroDurationLessonId) = (course.Id, lesson.Id, zeroDuration.Id);
        }

        (await client.PostAsJsonAsync("/api/enrollments", new { courseId })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.PutAsJsonAsync($"/api/lessons/{lessonId}/video-position", new { currentPositionSeconds = 30, durationSeconds = 600 })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.PutAsJsonAsync($"/api/lessons/{lessonId}/video-position", new { currentPositionSeconds = 120, durationSeconds = 600 })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.PutAsJsonAsync($"/api/lessons/{zeroDurationLessonId}/video-position", new { currentPositionSeconds = 45, durationSeconds = 0 })).StatusCode.Should().Be(HttpStatusCode.OK);

        var stats = (await client.GetFromJsonAsync<UserGamificationStatsDto>("/api/gamification/my-stats"))!;
        stats.TotalXp.Should().Be(0);
        stats.CurrentStreak.Should().Be(0);
        stats.TotalCompletedLessons.Should().Be(0);
        stats.Badges.Should().BeEmpty();
        using var verify = _factory.Services.CreateScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<IAppDbContext>();
        (await verifyDb.UserStreaks.AsNoTracking().AnyAsync(s => s.UserId == userId)).Should().BeFalse();
    }

    [Fact]
    public async Task AiAsk_FailedRequest_ReturnsProblemDetailsWithTraceId_AndDoesNotConsumeQuota()
    {
        var (client, _) = await NewStudentAsync();
        var before = (await client.GetFromJsonAsync<AiQuotaDto>("/api/ai/quota"))!;

        var forbidden = await client.PostAsJsonAsync($"/api/lessons/{Guid.NewGuid()}/ai-ask", new { question = "Explain this lesson" });

        ((int)forbidden.StatusCode).Should().BeInRange(400, 599);
        forbidden.Content.Headers.ContentType!.MediaType.Should().Contain("json");
        using (var doc = System.Text.Json.JsonDocument.Parse(await forbidden.Content.ReadAsStringAsync()))
        {
            doc.RootElement.TryGetProperty("title", out _).Should().BeTrue();
            doc.RootElement.TryGetProperty("status", out _).Should().BeTrue();
            doc.RootElement.TryGetProperty("traceId", out _).Should().BeTrue();
        }

        var after = (await client.GetFromJsonAsync<AiQuotaDto>("/api/ai/quota"))!;
        after.UsedToday.Should().Be(before.UsedToday);
    }

    [Fact]
    public async Task GlobalAiAsk_EnglishGradeQuestion_ReturnsGradeRulesNotGreeting()
    {
        var (client, _) = await NewStudentAsync();

        var res = await client.PostAsJsonAsync("/api/ai/ask", new { question = "How is the final grade calculated?" });

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = (await res.Content.ReadFromJsonAsync<AiAskResponseDto>())!;
        body.Answer.Should().NotStartWith("Salam!");
        body.Answer.Should().Contain("Final");
    }
}
