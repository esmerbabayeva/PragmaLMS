using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.AiMentor;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.IntegrationTests;

public class AiMentorRealEndpointIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public AiMentorRealEndpointIntegrationTests(CustomWebApplicationFactory factory) => _factory = factory;

    private async Task<(HttpClient Client, Guid LessonId)> SetupStudentAndLessonAsync(WebApplicationFactory<Program> factory)
    {
        Guid lessonId;
        var email = $"ai_endpoint_{Guid.NewGuid():N}@pragma.edu.az";
        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = new ApplicationUser
            {
                Email = email,
                UserName = email,
                FirstName = "Ai",
                LastName = "Tester",
                IsActive = true
            };
            (await userManager.CreateAsync(user, CustomWebApplicationFactory.TestDefaultPassword)).Succeeded.Should().BeTrue();
            await userManager.AddToRoleAsync(user, UserRoles.Student);

            var cat = new Category { Name = "AiCourseCat", Slug = $"ai-cat-{Guid.NewGuid():N}" };
            var course = new Course
            {
                Title = "EF Core 10",
                ShortDescription = "AsNoTracking və sorğu optimizasiyası",
                Slug = $"ef-{Guid.NewGuid():N}",
                Status = CourseStatus.Published,
                IsFree = true,
                Category = cat,
                InstructorId = Guid.NewGuid()
            };
            var module = new Module { Course = course, Title = "Query Performance", OrderIndex = 1 };
            var lesson = new Lesson { Module = module, Title = "AsNoTracking", Content = "Oxuma sorğularında Change Tracker istifadə edilmir.", OrderIndex = 1 };
            db.AddRange(cat, course, module, lesson);
            db.Enrollments.Add(new Enrollment { Course = course, StudentId = user.Id });
            await db.SaveChangesAsync();
            lessonId = lesson.Id;
        }

        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, CustomWebApplicationFactory.TestDefaultPassword));
        login.EnsureSuccessStatusCode();
        var auth = (await login.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (client, lessonId);
    }

    private sealed class CustomAiHandler(Func<string, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<string> CapturedBodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content != null ? await request.Content.ReadAsStringAsync(cancellationToken) : string.Empty;
            CapturedBodies.Add(body);
            return responder(body);
        }
    }

    [Fact]
    public async Task AskLesson_TooLongQuestion_Returns400ValidationProblem()
    {
        var (client, lessonId) = await SetupStudentAndLessonAsync(_factory);

        var res = await client.PostAsJsonAsync($"/api/lessons/{lessonId}/ai-ask", new AiAskRequestDto(new string('z', 1001)));

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AskLesson_FollowUpConversation_SendsContextAndHistoryToGemini()
    {
        var handler = new CustomAiHandler(_ =>
        {
            var json = JsonSerializer.Serialize(new
            {
                candidates = new[] { new { content = new { parts = new[] { new { text = "AsNoTracking performansı artırır." } } } } }
            });
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        });

        using var customFactory = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.AddHttpClient("AiMentor").ConfigurePrimaryHttpMessageHandler(() => handler);
        }));

        var (client, lessonId) = await SetupStudentAndLessonAsync(customFactory);

        var first = await client.PostAsJsonAsync($"/api/lessons/{lessonId}/ai-ask", new AiAskRequestDto("AsNoTracking nədir?"));
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        var firstDto = await first.Content.ReadFromJsonAsync<AiAskResponseDto>();
        firstDto!.Answer.Should().Be("AsNoTracking performansı artırır.");

        var second = await client.PostAsJsonAsync($"/api/lessons/{lessonId}/ai-ask", new AiAskRequestDto("Bunu daha sadə izah et"));
        second.StatusCode.Should().Be(HttpStatusCode.OK);

        handler.CapturedBodies.Should().HaveCount(2);
        using var secondDoc = JsonDocument.Parse(handler.CapturedBodies[1]);
        var sysText = secondDoc.RootElement.GetProperty("system_instruction").GetProperty("parts")[0].GetProperty("text").GetString()!;
        sysText.Should().Contain("EF Core 10").And.Contain("Query Performance").And.Contain("AsNoTracking");
        var contents = secondDoc.RootElement.GetProperty("contents");
        contents.GetArrayLength().Should().Be(3);
        contents[1].GetProperty("parts")[0].GetProperty("text").GetString().Should().Be("AsNoTracking performansı artırır.");
    }

    [Fact]
    public async Task AskLesson_WithoutApiKey_Returns503ServiceUnavailable()
    {
        using var customFactory = _factory.WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, cfg) =>
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AiMentor:ApiKey"] = "",
                    ["Gemini:ApiKey"] = "",
                    ["Ai:GeminiApiKey"] = ""
                })));

        var (client, lessonId) = await SetupStudentAndLessonAsync(customFactory);
        var res = await client.PostAsJsonAsync($"/api/lessons/{lessonId}/ai-ask", new AiAskRequestDto("AsNoTracking nədir?"));

        res.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        var body = await res.Content.ReadAsStringAsync();
        body.Should().Contain(AiMentorService.ServiceUnavailableMessage);
        body.Should().NotContain("təmiz arxitektura prinsipləridir");
    }

    [Fact]
    public async Task AskLesson_WhenGeminiReturns500_Returns503AndRefundsDailyQuota()
    {
        var failingHandler = new CustomAiHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        using var customFactory = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.AddHttpClient("AiMentor").ConfigurePrimaryHttpMessageHandler(() => failingHandler);
        }));

        var (client, lessonId) = await SetupStudentAndLessonAsync(customFactory);

        var quotaBefore = await client.GetFromJsonAsync<AiQuotaDto>("/api/ai/quota");
        var res = await client.PostAsJsonAsync($"/api/lessons/{lessonId}/ai-ask", new AiAskRequestDto("AsNoTracking nədir?"));
        var quotaAfter = await client.GetFromJsonAsync<AiQuotaDto>("/api/ai/quota");

        res.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        var body = await res.Content.ReadAsStringAsync();
        body.Should().Contain("Ai.ServiceUnavailable");
        body.Should().Contain(AiMentorService.ServiceUnavailableMessage);
        quotaAfter!.UsedToday.Should().Be(quotaBefore!.UsedToday);
    }

    [Fact]
    public async Task AskLesson_PerUserRateLimitExceeded_Returns429()
    {
        using var customFactory = _factory.WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, cfg) =>
                cfg.AddInMemoryCollection(new Dictionary<string, string?> { ["AiMentor:RateLimitPerMinute"] = "2" })));

        var (client, lessonId) = await SetupStudentAndLessonAsync(customFactory);

        (await client.PostAsJsonAsync($"/api/lessons/{lessonId}/ai-ask", new AiAskRequestDto("Sual 1"))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.PostAsJsonAsync($"/api/lessons/{lessonId}/ai-ask", new AiAskRequestDto("Sual 2"))).StatusCode.Should().Be(HttpStatusCode.OK);
        var limited = await client.PostAsJsonAsync($"/api/lessons/{lessonId}/ai-ask", new AiAskRequestDto("Sual 3"));

        limited.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }
}
