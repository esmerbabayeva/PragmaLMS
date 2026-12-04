extern alias AdminApp;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using AdminApp::Pragma.Admin.Services;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Account;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Courses;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Persistence;
using Pragma.Infrastructure.Services;
using Xunit;

namespace Pragma.IntegrationTests;

public class SmtpUnconfiguredApiFactory : CustomWebApplicationFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, cfg) =>
        {
            cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Smtp:Host"] = "",
                ["Smtp:User"] = "",
                ["Smtp:AppPassword"] = "",
                ["Smtp:Password"] = ""
            });
        });
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddTransient<IEmailSender, SmtpEmailSender>();
        });
    }
}

public class PhaseAIntegrationTests : IClassFixture<AccountIntegrationTestsFactory>, IClassFixture<AdminMvcWebApplicationFactory>
{
    private readonly AccountIntegrationTestsFactory _factory;
    private readonly AdminMvcWebApplicationFactory _adminFactory;
    private readonly HttpClient _client;
    private readonly Dictionary<Guid, string> _refreshTokens = new();

    public PhaseAIntegrationTests(
        AccountIntegrationTestsFactory factory,
        AdminMvcWebApplicationFactory adminFactory)
    {
        _factory = factory;
        _adminFactory = adminFactory;
        _client = factory.CreateClient(new() { HandleCookies = false });
    }

    private static string NewRuntimePassword(string suffix = "1a!") => $"TestPa!{Guid.NewGuid():N}{suffix}";

    private HttpClient CreateAuthedClient(string accessToken)
    {
        var c = _factory.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return c;
    }

    private async Task<(AuthResponseDto Auth, string Password)> CreateUserAndLoginAsync(string role)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = $"{role.ToLowerInvariant()}_{Guid.NewGuid():N}@pragma.edu.az";
        var pw = NewRuntimePassword();
        var user = new ApplicationUser
        {
            Email = email,
            UserName = email,
            FirstName = role,
            LastName = "User",
            IsActive = true,
            IsDeleted = false
        };
        var create = await userManager.CreateAsync(user, pw);
        create.Succeeded.Should().BeTrue();
        await userManager.AddToRoleAsync(user, role);

        var loginRes = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, pw));
        loginRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = await loginRes.Content.ReadFromJsonAsync<AuthResponseDto>();
        auth.Should().NotBeNull();
        _refreshTokens[auth!.User.Id] = RefreshCookie.Read(loginRes);
        return (auth!, pw);
    }

    private async Task<(Guid PublishedFreeId, Guid DraftWithLessonId, Guid EmptyDraftId)> SeedCoursesAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var category = await db.Categories.FirstOrDefaultAsync();
        if (category == null)
        {
            category = new Category { Name = "Software", Slug = $"software-{Guid.NewGuid():N}" };
            db.Categories.Add(category);
        }

        var instructorId = Guid.NewGuid();
        var publishedFree = new Course
        {
            Title = $"A2 Free Course {Guid.NewGuid():N}",
            Slug = $"a2-free-{Guid.NewGuid():N}",
            ShortDescription = "Free course for catalog enrollment test",
            Status = CourseStatus.Published,
            IsFree = true,
            IsPro = false,
            Price = 0,
            Category = category,
            InstructorId = instructorId
        };

        var draftWithLesson = new Course
        {
            Title = $"A3 Draft Course {Guid.NewGuid():N}",
            Slug = $"a3-draft-{Guid.NewGuid():N}",
            ShortDescription = "Draft course ready to publish",
            Status = CourseStatus.Draft,
            IsFree = true,
            Category = category,
            InstructorId = instructorId
        };
        var mod = new Module { Title = "Module 1", OrderIndex = 1, Course = draftWithLesson };
        var lesson = new Lesson { Title = "Lesson 1", OrderIndex = 1, Type = LessonType.Video, Module = mod };

        var emptyDraft = new Course
        {
            Title = $"A3 Empty Course {Guid.NewGuid():N}",
            Slug = $"a3-empty-{Guid.NewGuid():N}",
            ShortDescription = "Empty course cannot be published",
            Status = CourseStatus.Draft,
            IsFree = true,
            Category = category,
            InstructorId = instructorId
        };

        db.Courses.AddRange(publishedFree, draftWithLesson, emptyDraft);
        db.Modules.Add(mod);
        db.Lessons.Add(lesson);
        await db.SaveChangesAsync();

        return (publishedFree.Id, draftWithLesson.Id, emptyDraft.Id);
    }

    // ==========================================
    // A2: Catalog IsEnrolled, Duplicate 409, No Cross-User Leakage
    // ==========================================

    [Fact]
    public async Task A2_CatalogIsEnrolled_ReflectsOnlyCurrentUserAndDuplicateReturns409()
    {
        var (freeCourseId, _, _) = await SeedCoursesAsync();
        var (studentA, _) = await CreateUserAndLoginAsync(UserRoles.Student);
        var (studentB, _) = await CreateUserAndLoginAsync(UserRoles.Student);

        using var clientA = CreateAuthedClient(studentA.AccessToken);
        using var clientB = CreateAuthedClient(studentB.AccessToken);

        // Fresh user sees none enrolled
        var initialA = await clientA.GetFromJsonAsync<PagedResult<CourseSummaryDto>>("/api/courses?pageSize=50");
        initialA.Should().NotBeNull();
        initialA!.Items.Should().OnlyContain(c => !c.IsEnrolled);

        // Enroll in 1 course -> 200 OK
        var enrollRes = await clientA.PostAsync($"/api/courses/{freeCourseId}/enroll", null);
        enrollRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // Only that course is enrolled for A
        var afterEnrollA = await clientA.GetFromJsonAsync<PagedResult<CourseSummaryDto>>("/api/courses?pageSize=50");
        afterEnrollA!.Items.Single(c => c.Id == freeCourseId).IsEnrolled.Should().BeTrue();
        afterEnrollA.Items.Where(c => c.Id != freeCourseId).Should().OnlyContain(c => !c.IsEnrolled);

        // Second enrollment -> 409 Conflict
        var dupRes = await clientA.PostAsync($"/api/courses/{freeCourseId}/enroll", null);
        dupRes.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // User B catalog does NOT leak User A enrollment
        var catalogB = await clientB.GetFromJsonAsync<PagedResult<CourseSummaryDto>>("/api/courses?pageSize=50");
        catalogB!.Items.Single(c => c.Id == freeCourseId).IsEnrolled.Should().BeFalse();
    }

    // ==========================================
    // A3: Admin Publish / Unpublish, Non-Admin 403, Error Surfacing, Audit Log
    // ==========================================

    [Fact]
    public async Task A3_CoursePublishAndUnpublish_EnforcesAdminPolicy_LogsAudit_AndReturns409OnEmpty()
    {
        var (_, draftCourseId, emptyCourseId) = await SeedCoursesAsync();
        var (admin, _) = await CreateUserAndLoginAsync(UserRoles.Admin);
        var (student, _) = await CreateUserAndLoginAsync(UserRoles.Student);
        var (teacher, _) = await CreateUserAndLoginAsync(UserRoles.Teacher);

        using var studentClient = CreateAuthedClient(student.AccessToken);
        using var teacherClient = CreateAuthedClient(teacher.AccessToken);
        using var adminClient = CreateAuthedClient(admin.AccessToken);

        // Non-Admin -> 403
        (await studentClient.PutAsync($"/api/courses/{draftCourseId}/publish", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await teacherClient.PutAsync($"/api/courses/{draftCourseId}/publish", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Empty course -> 409 Conflict with ProblemDetails message
        var emptyRes = await adminClient.PutAsync($"/api/courses/{emptyCourseId}/publish", null);
        emptyRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var emptyBody = await emptyRes.Content.ReadAsStringAsync();
        emptyBody.Should().Contain("Fəsilsiz və ya dərssiz");

        // Draft -> Published -> Draft
        var pubRes = await adminClient.PutAsync($"/api/courses/{draftCourseId}/publish", null);
        pubRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var unpubRes = await adminClient.PutAsync($"/api/courses/{draftCourseId}/unpublish", null);
        unpubRes.StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var entityId = draftCourseId.ToString();
        var logs = await db.AuditLogs.Where(a => a.EntityId == entityId).ToListAsync();
        logs.Should().Contain(l => l.Action == "CoursePublished");
        logs.Should().Contain(l => l.Action == "CourseUnpublished");
    }

    [Fact]
    public async Task A3_AdminMvcPublish_SurfacesApiErrorAndSuccessInsteadOfSwallowing()
    {
        var mvcClient = _adminFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        // Login to Admin MVC
        var getLogin = await mvcClient.GetAsync("/Account/Login");
        var loginToken = ExtractAntiForgeryToken(await getLogin.Content.ReadAsStringAsync());
        var adminPw = CustomWebApplicationFactory.TestAdminPassword;
        _adminFactory.ApiClientMock
            .Setup(x => x.LoginAsync("admin@pragma.edu.az", adminPw, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthResponseDto(
                "fake-admin-jwt", 120,
                new UserDto(Guid.NewGuid(), "admin@pragma.edu.az", "Admin", "Super", "Admin Super", null, [UserRoles.Admin])));

        var loginPost = await mvcClient.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = "admin@pragma.edu.az",
            ["Password"] = adminPw,
            ["__RequestVerificationToken"] = loginToken
        }));
        loginPost.StatusCode.Should().Be(HttpStatusCode.Redirect);

        _adminFactory.ApiClientMock
            .Setup(x => x.GetCoursesAsync(It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedResult<CourseSummaryDto>([], 0, 1, 50));
        _adminFactory.ApiClientMock
            .Setup(x => x.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var getCourses = await mvcClient.GetAsync("/Courses");
        getCourses.StatusCode.Should().Be(HttpStatusCode.OK);
        var csrf = ExtractAntiForgeryToken(await getCourses.Content.ReadAsStringAsync());

        var courseId = Guid.NewGuid();
        const string apiError = "Fəsilsiz və ya dərssiz boş kurs dərc edilə bilməz.";
        _adminFactory.ApiClientMock
            .Setup(x => x.PublishCourseAsync(courseId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((false, apiError));

        var failPublish = await mvcClient.PostAsync($"/Courses/Publish/{courseId}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = csrf
        }));
        failPublish.StatusCode.Should().Be(HttpStatusCode.Redirect);

        var afterErrorHtml = WebUtility.HtmlDecode(await (await mvcClient.GetAsync("/Courses")).Content.ReadAsStringAsync());
        afterErrorHtml.Should().Contain(apiError);
    }

    // ==========================================
    // A6: Password Change Keeps Current Session, Revokes Other Devices
    // ==========================================

    [Fact]
    public async Task A6_ChangePassword_WithCurrentRefreshToken_KeepsCurrentSessionAndRevokesOtherDeviceImmediately()
    {
        var (session1, oldPw) = await CreateUserAndLoginAsync(UserRoles.Student);

        // Log in from a second device
        var login2Res = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(session1.User.Email, oldPw));
        login2Res.StatusCode.Should().Be(HttpStatusCode.OK);
        var session2 = (await login2Res.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        var session2RefreshToken = RefreshCookie.Read(login2Res);

        using var client1 = CreateAuthedClient(session1.AccessToken);
        var newPw = NewRuntimePassword("2b@");

        var changeRes = await client1.PutAsJsonAsync("/api/v1/account/password",
            new ChangePasswordRequest(oldPw, newPw, newPw, _refreshTokens[session1.User.Id]));
        changeRes.StatusCode.Should().Be(HttpStatusCode.OK);

        (await changeRes.Content.ReadAsStringAsync()).Should().NotContainEquivalentOf("\"refreshToken\"");
        var pwResult = await changeRes.Content.ReadFromJsonAsync<PasswordSessionResponseDto>();
        pwResult.Should().NotBeNull();
        pwResult!.Success.Should().BeTrue();
        pwResult.AccessToken.Should().NotBeNullOrWhiteSpace();
        var rotatedRefreshToken = RefreshCookie.Read(changeRes);

        // Current session's new access & refresh tokens continue working
        using var newClient1 = CreateAuthedClient(pwResult.AccessToken!);
        (await newClient1.GetAsync("/api/v1/account/me")).StatusCode.Should().Be(HttpStatusCode.OK);

        var currentRefreshRes = await RefreshCookie.RefreshAsync(_client, rotatedRefreshToken);
        currentRefreshRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // Other device's access token is rejected immediately (SecurityStamp check) and refresh token is revoked
        using var client2 = CreateAuthedClient(session2.AccessToken);
        (await client2.GetAsync("/api/v1/account/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var otherRefreshRes = await RefreshCookie.RefreshAsync(_client, session2RefreshToken);
        otherRefreshRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Old password rejected, new password accepted
        (await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(session1.User.Email, oldPw)))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(session1.User.Email, newPw)))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ==========================================
    // A8: Pending Email, Resend, Cancel, SMTP Unconfigured Error
    // ==========================================

    [Fact]
    public async Task A8_EmailChange_PendingEmailResendAndCancel_WorkEndToEnd()
    {
        var (auth, pw) = await CreateUserAndLoginAsync(UserRoles.Student);
        using var client = CreateAuthedClient(auth.AccessToken);

        // Resend when nothing is pending -> 400
        (await client.PostAsync("/api/v1/account/email/resend", null)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var newEmail = $"pending_{Guid.NewGuid():N}@pragma.edu.az";
        var reqRes = await client.PutAsJsonAsync("/api/v1/account/email", new ChangeEmailRequest(pw, newEmail));
        reqRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var meAfterReq = await client.GetFromJsonAsync<AccountProfileDto>("/api/v1/account/me");
        meAfterReq!.PendingEmail.Should().Be(newEmail);

        int beforeResendCount;
        lock (TestEmailSender.SentEmails)
        {
            beforeResendCount = TestEmailSender.SentEmails.Count(e => e.To == newEmail);
        }

        var resendRes = await client.PostAsync("/api/v1/account/email/resend", null);
        resendRes.StatusCode.Should().Be(HttpStatusCode.OK);

        lock (TestEmailSender.SentEmails)
        {
            TestEmailSender.SentEmails.Count(e => e.To == newEmail).Should().BeGreaterThan(beforeResendCount);
        }

        var cancelRes = await client.DeleteAsync("/api/v1/account/email/pending");
        cancelRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var meAfterCancel = await client.GetFromJsonAsync<AccountProfileDto>("/api/v1/account/me");
        meAfterCancel!.PendingEmail.Should().BeNull();
    }

    [Fact]
    public async Task A8_EmailChange_WhenSmtpUnconfigured_ReturnsErrorAndDoesNotSavePendingEmail()
    {
        using var smtpFactory = new SmtpUnconfiguredApiFactory();
        var client = smtpFactory.CreateClient();

        using var scope = smtpFactory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = $"nosmtp_{Guid.NewGuid():N}@pragma.edu.az";
        var pw = NewRuntimePassword();
        var user = new ApplicationUser
        {
            Email = email,
            UserName = email,
            FirstName = "No",
            LastName = "Smtp",
            IsActive = true,
            IsDeleted = false
        };
        (await userManager.CreateAsync(user, pw)).Succeeded.Should().BeTrue();
        await userManager.AddToRoleAsync(user, UserRoles.Student);

        var loginRes = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, pw));
        loginRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = (await loginRes.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        var newEmail = $"target_{Guid.NewGuid():N}@pragma.edu.az";
        var changeRes = await client.PutAsJsonAsync("/api/v1/account/email", new ChangeEmailRequest(pw, newEmail));
        changeRes.IsSuccessStatusCode.Should().BeFalse();

        var body = await changeRes.Content.ReadAsStringAsync();
        body.Should().Contain("Account.SmtpNotConfigured");

        var me = await client.GetFromJsonAsync<AccountProfileDto>("/api/v1/account/me");
        me!.PendingEmail.Should().BeNull();
    }

    private static string ExtractAntiForgeryToken(string html)
    {
        var match = Regex.Match(html, @"name=""__RequestVerificationToken""\s+type=""hidden""\s+value=""([^""]+)""");
        if (!match.Success)
            match = Regex.Match(html, @"value=""([^""]+)""\s+name=""__RequestVerificationToken""");
        return match.Groups[1].Value;
    }
}
