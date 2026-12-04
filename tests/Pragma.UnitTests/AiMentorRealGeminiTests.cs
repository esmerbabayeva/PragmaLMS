using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.AiMentor;
using Pragma.Application.Services;
using Pragma.Application.Validators.AiMentor;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;

namespace Pragma.UnitTests;

public class AiMentorRealGeminiTests
{
    private sealed class DelegatingStubHandler(Func<HttpRequestMessage, string, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content != null ? await request.Content.ReadAsStringAsync(cancellationToken) : string.Empty;
            return handler(request, body);
        }
    }

    private static AppDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static async Task<(Guid StudentId, Guid LessonId)> SeedLessonAsync(AppDbContext db)
    {
        var studentId = Guid.NewGuid();
        var cat = new Category { Name = "Architecture", Slug = "arch-" + Guid.NewGuid().ToString("N")[..6] };
        var course = new Course
        {
            Title = "Clean Architecture .NET 10",
            ShortDescription = "Onion Architecture və SOLID prinsipləri",
            Slug = "clean-arch-" + Guid.NewGuid().ToString("N")[..6],
            Status = CourseStatus.Published,
            InstructorId = Guid.NewGuid(),
            Category = cat
        };
        var module = new Module
        {
            Course = course,
            Title = "Dependency Injection",
            Description = "IoC Container və Lifetime mövzuları",
            OrderIndex = 1
        };
        var lesson = new Lesson
        {
            Module = module,
            Title = "Scoped vs Transient",
            Content = "AddScoped hər HTTP sorğusu üçün bir nümunə yaradır.",
            OrderIndex = 1
        };
        db.AddRange(cat, course, module, lesson);
        await db.SaveChangesAsync();
        return (studentId, lesson.Id);
    }

    private static HttpResponseMessage OkGeminiJson(string replyText) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { candidates = new[] { new { content = new { parts = new[] { new { text = replyText } } } } } }),
                Encoding.UTF8,
                "application/json")
        };

    [Fact]
    public async Task AskLessonQuestion_SendsSystemPromptContextAndLastSixHistoryTurns_ToGemini()
    {
        await using var db = CreateDb();
        var (studentId, lessonId) = await SeedLessonAsync(db);

        var currentUser = new Mock<ICurrentUserService>();
        currentUser.Setup(u => u.UserId).Returns(studentId);
        var access = new Mock<ICourseAccessService>();
        access.Setup(a => a.CanAccessLessonAsync(lessonId, studentId, false, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        string? capturedBody = null;
        string? capturedApiKey = null;
        string? capturedUrl = null;

        var httpClient = new HttpClient(new DelegatingStubHandler((req, body) =>
        {
            capturedBody = body;
            capturedUrl = req.RequestUri?.ToString();
            capturedApiKey = req.Headers.TryGetValues("x-goog-api-key", out var vals) ? vals.FirstOrDefault() : null;
            return OkGeminiJson("AddScoped hər HTTP sorğusu üçün eyni instansiyanı qaytarır:\n```csharp\nbuilder.Services.AddScoped<IMyService, MyService>();\n```");
        }));

        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient("AiMentor")).Returns(httpClient);

        var settings = new AiSettings
        {
            Provider = "Gemini",
            GeminiApiKey = "unit-secret-key",
            GeminiModel = "gemini-2.5-flash"
        };

        var sut = new AiMentorService(db, currentUser.Object, access.Object, settings, factory.Object, memoryCache: new MemoryCache(new MemoryCacheOptions()));

        var eightTurnHistory = new List<AiChatTurnDto>
        {
            new("user", "1-ci sual (köhnə)"),
            new("model", "1-ci cavab (köhnə)"),
            new("user", "DI nədir?"),
            new("model", "Dependency Injection asılılıqların kənardan verilməsidir."),
            new("user", "Singleton nə vaxt işlənir?"),
            new("model", "Tətbiq boyunca tək instansiya lazım olanda."),
            new("user", "Scoped ilə fərqi nədir?"),
            new("model", "Scoped yalnız 1 sorğu boyu yaşayır.")
        };

        var res = await sut.AskLessonQuestionAsync(lessonId, "Bunu daha sadə izah et", eightTurnHistory);

        Assert.True(res.IsSuccess);
        Assert.Contains("AddScoped", res.Value.Answer);
        Assert.DoesNotContain("proqram təminatının dayanıqlığı və təmiz arxitektura prinsipləridir", res.Value.Answer);
        Assert.Equal("unit-secret-key", capturedApiKey);
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent", capturedUrl);

        using var doc = JsonDocument.Parse(capturedBody!);
        var sysText = doc.RootElement.GetProperty("system_instruction").GetProperty("parts")[0].GetProperty("text").GetString()!;
        Assert.Contains("Sən Pragma LMS platformasının AI mentorusan.", sysText);
        Assert.Contains("Clean Architecture .NET 10", sysText);
        Assert.Contains("Dependency Injection", sysText);
        Assert.Contains("Scoped vs Transient", sysText);
        Assert.Contains("AddScoped hər HTTP sorğusu üçün bir nümunə yaradır.", sysText);

        var contents = doc.RootElement.GetProperty("contents");
        // 6 preserved history turns + 1 current user turn = 7
        Assert.Equal(7, contents.GetArrayLength());
        Assert.DoesNotContain("1-ci sual (köhnə)", capturedBody);
        Assert.Contains("DI nədir?", contents[0].GetProperty("parts")[0].GetProperty("text").GetString());
        Assert.Equal("model", contents[5].GetProperty("role").GetString());
        var latestText = contents[6].GetProperty("parts")[0].GetProperty("text").GetString()!;
        Assert.Contains("Bunu daha sadə izah et", latestText);
        Assert.Contains("Clean Architecture .NET 10", latestText);
    }

    [Fact]
    public async Task AskLessonQuestion_WithoutApiKey_ReturnsServiceUnavailable_NotMockAnswer()
    {
        await using var db = CreateDb();
        var (studentId, lessonId) = await SeedLessonAsync(db);

        var currentUser = new Mock<ICurrentUserService>();
        currentUser.Setup(u => u.UserId).Returns(studentId);
        var access = new Mock<ICourseAccessService>();
        access.Setup(a => a.CanAccessLessonAsync(lessonId, studentId, false, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var sut = new AiMentorService(db, currentUser.Object, access.Object, new AiSettings { GeminiApiKey = "" });

        var res = await sut.AskLessonQuestionAsync(lessonId, "Bu dərsi izah et");

        Assert.True(res.IsFailure);
        Assert.Equal(ErrorType.ServiceUnavailable, res.Error.Type);
        Assert.Equal(AiMentorService.ServiceUnavailableMessage, res.Error.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task AskLessonQuestion_OnGeminiHttpErrors_LogsAndReturnsUnavailable(HttpStatusCode statusCode)
    {
        await using var db = CreateDb();
        var (studentId, lessonId) = await SeedLessonAsync(db);

        var currentUser = new Mock<ICurrentUserService>();
        currentUser.Setup(u => u.UserId).Returns(studentId);
        var access = new Mock<ICourseAccessService>();
        access.Setup(a => a.CanAccessLessonAsync(lessonId, studentId, false, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient("AiMentor")).Returns(new HttpClient(new DelegatingStubHandler((_, _) => new HttpResponseMessage(statusCode))));

        var logger = new Mock<ILogger<AiMentorService>>();
        var sut = new AiMentorService(
            db,
            currentUser.Object,
            access.Object,
            new AiSettings { GeminiApiKey = "secret-key" },
            factory.Object,
            logger: logger.Object);

        var res = await sut.AskLessonQuestionAsync(lessonId, "İzah ver");

        Assert.True(res.IsFailure);
        Assert.Equal(ErrorType.ServiceUnavailable, res.Error.Type);
        Assert.Equal(AiMentorService.ServiceUnavailableMessage, res.Error.Message);

        logger.Verify(l => l.Log(
            LogLevel.Warning,
            It.IsAny<EventId>(),
            It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.AtLeastOnce);
    }

    [Fact]
    public async Task AskLessonQuestion_OnTimeout_ReturnsServiceUnavailableGracefully()
    {
        await using var db = CreateDb();
        var (studentId, lessonId) = await SeedLessonAsync(db);

        var currentUser = new Mock<ICurrentUserService>();
        currentUser.Setup(u => u.UserId).Returns(studentId);
        var access = new Mock<ICourseAccessService>();
        access.Setup(a => a.CanAccessLessonAsync(lessonId, studentId, false, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient("AiMentor")).Returns(
            new HttpClient(new DelegatingStubHandler((_, _) => throw new TaskCanceledException("Simulated timeout"))));

        var sut = new AiMentorService(
            db,
            currentUser.Object,
            access.Object,
            new AiSettings { GeminiApiKey = "secret-key" },
            factory.Object);

        var res = await sut.AskLessonQuestionAsync(lessonId, "İzah ver");

        Assert.True(res.IsFailure);
        Assert.Equal(ErrorType.ServiceUnavailable, res.Error.Type);
        Assert.Equal(AiMentorService.ServiceUnavailableMessage, res.Error.Message);
    }

    [Fact]
    public async Task AskLessonQuestion_SequentialCallsWithoutExplicitHistory_UsesCachedHistory()
    {
        await using var db = CreateDb();
        var (studentId, lessonId) = await SeedLessonAsync(db);

        var currentUser = new Mock<ICurrentUserService>();
        currentUser.Setup(u => u.UserId).Returns(studentId);
        var access = new Mock<ICourseAccessService>();
        access.Setup(a => a.CanAccessLessonAsync(lessonId, studentId, false, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        string? secondBody = null;
        var callCount = 0;
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient("AiMentor")).Returns(() => new HttpClient(new DelegatingStubHandler((_, body) =>
        {
            callCount++;
            if (callCount == 2) secondBody = body;
            return OkGeminiJson($"Cavab #{callCount}");
        })));

        var sut = new AiMentorService(
            db,
            currentUser.Object,
            access.Object,
            new AiSettings { GeminiApiKey = "secret-key" },
            factory.Object,
            memoryCache: new MemoryCache(new MemoryCacheOptions()));

        Assert.True((await sut.AskLessonQuestionAsync(lessonId, "AddScoped nədir?")).IsSuccess);
        Assert.True((await sut.AskLessonQuestionAsync(lessonId, "Bunu daha sadə izah et")).IsSuccess);

        using var doc = JsonDocument.Parse(secondBody!);
        var contents = doc.RootElement.GetProperty("contents");
        Assert.Equal(3, contents.GetArrayLength());
        Assert.Contains("AddScoped nədir?", contents[0].GetProperty("parts")[0].GetProperty("text").GetString());
        Assert.Equal("Cavab #1", contents[1].GetProperty("parts")[0].GetProperty("text").GetString());
        Assert.Contains("Bunu daha sadə izah et", contents[2].GetProperty("parts")[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task AskLessonQuestion_QuestionOver1000Chars_IsRejectedByValidatorAndService()
    {
        var validator = new AiAskRequestDtoValidator();
        Assert.False(validator.Validate(new AiAskRequestDto(new string('x', 1001))).IsValid);
        Assert.True(validator.Validate(new AiAskRequestDto(new string('x', 1000))).IsValid);

        await using var db = CreateDb();
        var (studentId, lessonId) = await SeedLessonAsync(db);
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.Setup(u => u.UserId).Returns(studentId);
        var access = new Mock<ICourseAccessService>();
        var sut = new AiMentorService(db, currentUser.Object, access.Object, new AiSettings { GeminiApiKey = "key" });

        var res = await sut.AskLessonQuestionAsync(lessonId, new string('a', 1001));
        Assert.True(res.IsFailure);
        Assert.Equal(ErrorType.Validation, res.Error.Type);
        Assert.Equal("Ai.QuestionTooLong", res.Error.Code);
    }
}
