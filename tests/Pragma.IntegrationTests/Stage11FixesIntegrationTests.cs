extern alias AdminApp;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using AdminApp::Pragma.Admin.Services;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Courses;
using Pragma.Application.DTOs.Lessons;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Xunit;

namespace Pragma.IntegrationTests;

public class Stage11FixesIntegrationTests : IClassFixture<CustomWebApplicationFactory>, IClassFixture<AdminMvcWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly AdminMvcWebApplicationFactory _adminFactory;
    private readonly HttpClient _client;
    private readonly Dictionary<Guid, string> _refreshTokens = new();

    public Stage11FixesIntegrationTests(
        CustomWebApplicationFactory factory,
        AdminMvcWebApplicationFactory adminFactory)
    {
        _factory = factory;
        _adminFactory = adminFactory;
        _client = factory.CreateClient(new() { HandleCookies = false });
    }

    private static string RuntimePassword() => $"TestStg11!{Guid.NewGuid():N}1a";

    private async Task<(AuthResponseDto Auth, string Password)> CreateStudentAndLoginAsync()
    {
        var pw = RuntimePassword();
        var email = $"stg11_{Guid.NewGuid():N}@pragma.edu.az";
        var res = await _client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto(
            FirstName: "Test",
            LastName: "Student",
            Email: email,
            Password: pw,
            Role: UserRoles.Student));
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = await res.Content.ReadFromJsonAsync<AuthResponseDto>();
        auth.Should().NotBeNull();
        _refreshTokens[auth!.User.Id] = RefreshCookie.Read(res);
        return (auth!, pw);
    }

    [Theory]
    [InlineData("az")]
    [InlineData("en")]
    [InlineData("ru")]
    public async Task CourseDetail_ByIdAndSlug_ReturnsNonEmptyModuleLessonTitlesAndRealInstructorName(string lang)
    {
        Guid courseId;
        string slug;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            var course = await db.Courses
                .AsNoTracking()
                .Include(c => c.Modules)
                .ThenInclude(m => m.Lessons)
                .FirstAsync(c => c.Slug == "csharp-14-net-10-onion-architecture");
            courseId = course.Id;
            slug = course.Slug;
        }

        var byIdRes = await _client.GetAsync($"/api/courses/{courseId}?lang={lang}");
        byIdRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var byId = await byIdRes.Content.ReadFromJsonAsync<CourseDetailDto>();

        byId.Should().NotBeNull();
        byId!.InstructorName.Should().NotBeNullOrWhiteSpace();
        byId.InstructorName.Should().NotBe("Instructor");
        byId.InstructorName.Should().Contain("Kənan");
        byId.Modules.Should().NotBeEmpty();
        foreach (var mod in byId.Modules)
        {
            mod.Title.Should().NotBeNullOrWhiteSpace();
            mod.Lessons.Should().NotBeEmpty();
            foreach (var lesson in mod.Lessons)
            {
                lesson.Title.Should().NotBeNullOrWhiteSpace();
            }
        }

        var bySlugRes = await _client.GetAsync($"/api/courses/by-slug/{slug}?lang={lang}");
        bySlugRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var bySlug = await bySlugRes.Content.ReadFromJsonAsync<CourseDetailDto>();

        bySlug.Should().NotBeNull();
        bySlug!.InstructorName.Should().Be(byId.InstructorName);
        bySlug.Modules.Count.Should().Be(byId.Modules.Count);
    }

    [Fact]
    public async Task PreviewLesson_IsAccessibleToGuestAndNonEnrolledUser_WhileNonPreviewIsBlocked()
    {
        Guid previewLessonId;
        Guid nonPreviewLessonId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            var course = await db.Courses
                .AsNoTracking()
                .Include(c => c.Modules)
                .ThenInclude(m => m.Lessons)
                .FirstAsync(c => c.Slug == "csharp-14-net-10-onion-architecture");
            var lessons = course.Modules.SelectMany(m => m.Lessons).ToList();
            previewLessonId = lessons.First(l => l.IsPreview).Id;
            nonPreviewLessonId = lessons.First(l => !l.IsPreview).Id;
        }

        // Anonymous guest can open preview lesson
        var anonPreviewRes = await _client.GetAsync($"/api/lessons/{previewLessonId}");
        anonPreviewRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var previewDto = await anonPreviewRes.Content.ReadFromJsonAsync<LessonDetailDto>();
        previewDto.Should().NotBeNull();
        previewDto!.IsPreview.Should().BeTrue();
        previewDto.Title.Should().NotBeNullOrWhiteSpace();

        // Anonymous guest cannot open non-preview lesson
        var anonLockedRes = await _client.GetAsync($"/api/lessons/{nonPreviewLessonId}");
        anonLockedRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Non-enrolled student can open preview lesson, blocked from non-preview
        var (auth, _) = await CreateStudentAndLoginAsync();
        using var studentClient = _factory.CreateClient();
        studentClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        var studentPreviewRes = await studentClient.GetAsync($"/api/lessons/{previewLessonId}");
        studentPreviewRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var studentLockedRes = await studentClient.GetAsync($"/api/lessons/{nonPreviewLessonId}");
        studentLockedRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Seeder_DemoLiveSession_IsScheduledInFuture()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        var demoSession = await db.LiveSessions
            .AsNoTracking()
            .FirstOrDefaultAsync(ls => ls.RoomName == "pragma-fe101-reactive-ui");

        demoSession.Should().NotBeNull();
        demoSession!.ScheduledStartUtc.Should().BeAfter(DateTime.UtcNow.AddHours(12));
        demoSession.Status.Should().Be(LiveSessionStatus.Scheduled);
    }

    [Fact]
    public async Task AuthAndEnrollErrors_ReturnProblemDetails_AndRefreshTokenRotatesCleanly()
    {
        var (auth, _) = await CreateStudentAndLoginAsync();

        // 1. Wrong password returns 401 with ProblemDetails detail
        var wrongLoginRes = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(
            auth.User.Email,
            RuntimePassword()));
        wrongLoginRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var loginErrJson = await wrongLoginRes.Content.ReadFromJsonAsync<JsonElement>();
        loginErrJson.GetProperty("detail").GetString().Should().NotBeNullOrWhiteSpace();

        // 2. Refresh token rotates and produces working access token
        var refreshRes = await RefreshCookie.RefreshAsync(_client, _refreshTokens[auth.User.Id]);
        refreshRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var refreshed = await refreshRes.Content.ReadFromJsonAsync<AuthResponseDto>();
        refreshed.Should().NotBeNull();
        refreshed!.AccessToken.Should().NotBeNullOrWhiteSpace();

        using var authedClient = _factory.CreateClient();
        authedClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", refreshed.AccessToken);
        var meRes = await authedClient.GetAsync("/api/v1/account/me");
        meRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // 3. Enroll duplicate returns 409 Conflict with ProblemDetails detail; Pro without Pro returns 403 Enrollment.ProRequired
        Guid freeCourseId;
        Guid proCourseId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            freeCourseId = await db.Courses.Where(c => c.Slug == "modern-frontend-alpine-tailwind").Select(c => c.Id).FirstAsync();
            proCourseId = await db.Courses.Where(c => c.Slug == "generative-ai-google-gemini-integration").Select(c => c.Id).FirstAsync();
        }

        var firstEnroll = await authedClient.PostAsync($"/api/courses/{freeCourseId}/enroll", null);
        firstEnroll.StatusCode.Should().Be(HttpStatusCode.OK);

        var dupEnroll = await authedClient.PostAsync($"/api/courses/{freeCourseId}/enroll", null);
        dupEnroll.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var dupJson = await dupEnroll.Content.ReadFromJsonAsync<JsonElement>();
        dupJson.GetProperty("title").GetString().Should().Be("Enrollment.AlreadyEnrolled");
        dupJson.GetProperty("detail").GetString().Should().NotBeNullOrWhiteSpace();

        var proEnroll = await authedClient.PostAsync($"/api/courses/{proCourseId}/enroll", null);
        proEnroll.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var proJson = await proEnroll.Content.ReadFromJsonAsync<JsonElement>();
        proJson.GetProperty("title").GetString().Should().Be("Enrollment.ProRequired");
        proJson.GetProperty("detail").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task AdminProfileView_WithAvatar_RendersTwoStepConfirmationControls()
    {
        var adminId = Guid.NewGuid();
        var pw = RuntimePassword();
        _adminFactory.ApiClientMock.Setup(x => x.LoginAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthResponseDto(
                "token",
                60,
                new UserDto(adminId, "admin@pragma.edu.az", "Admin", "User", "Admin User", null, ["Admin"], false)));
        _adminFactory.ApiClientMock.Setup(x => x.GetMyProfileAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AdminApp::Pragma.Admin.Services.AdminAccountProfileDto(
                adminId, "admin@pragma.edu.az", "Admin", "User", "Admin User", null, null, "/media/avatars/sample.png"));

        var client = _adminFactory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var loginGet = await client.GetAsync("/Account/Login");
        var loginHtml = await loginGet.Content.ReadAsStringAsync();
        var m = System.Text.RegularExpressions.Regex.Match(loginHtml, @"name=""__RequestVerificationToken""\s+type=""hidden""\s+value=""([^""]+)""");
        var csrf = m.Groups[1].Value;

        var loginPost = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = "admin@pragma.edu.az",
            ["Password"] = pw,
            ["__RequestVerificationToken"] = csrf
        }));
        loginPost.StatusCode.Should().Be(HttpStatusCode.Redirect);

        var profileRes = await client.GetAsync("/Profile");
        profileRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var profileHtml = await profileRes.Content.ReadAsStringAsync();

        profileHtml.Should().Contain("id=\"adminAvatarDeleteAskBtn\"");
        profileHtml.Should().Contain("id=\"adminAvatarDeleteConfirmBox\"");
        profileHtml.Should().Contain("id=\"adminAvatarDeleteCancelBtn\"");
    }
}
