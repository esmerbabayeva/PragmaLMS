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
using Pragma.Application.DTOs.Admin;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Courses;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Persistence;
using Pragma.Infrastructure.Services;
using Xunit;

namespace Pragma.IntegrationTests;

public class DevSmtpUnconfiguredApiFactory : CustomWebApplicationFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseEnvironment("Development");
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

public class PhaseBIntegrationTests : IClassFixture<AccountIntegrationTestsFactory>, IClassFixture<AdminMvcWebApplicationFactory>
{
    private readonly AccountIntegrationTestsFactory _factory;
    private readonly AdminMvcWebApplicationFactory _adminFactory;
    private readonly HttpClient _client;
    private readonly Dictionary<Guid, string> _refreshTokens = new();

    public PhaseBIntegrationTests(
        AccountIntegrationTestsFactory factory,
        AdminMvcWebApplicationFactory adminFactory)
    {
        _factory = factory;
        _adminFactory = adminFactory;
        _client = factory.CreateClient(new() { HandleCookies = false });
    }

    private static string NewRuntimePassword(string suffix = "1a!") => $"TestPb!{Guid.NewGuid():N}{suffix}";

    private HttpClient CreateAuthedClient(string token)
    {
        var c = _factory.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    private async Task<(AuthResponseDto Auth, string Password)> CreateUserAndLoginAsync(string role, string? customEmailPrefix = null)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = $"{(customEmailPrefix ?? role.ToLowerInvariant())}_{Guid.NewGuid():N}@pragma.edu.az";
        var pw = NewRuntimePassword();
        var user = new ApplicationUser
        {
            Email = email,
            UserName = email,
            FirstName = role,
            LastName = "Tester",
            IsActive = true,
            IsDeleted = false
        };
        (await userManager.CreateAsync(user, pw)).Succeeded.Should().BeTrue();
        await userManager.AddToRoleAsync(user, role);

        var loginRes = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, pw));
        loginRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = (await loginRes.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        _refreshTokens[auth.User.Id] = RefreshCookie.Read(loginRes);
        return (auth, pw);
    }

    // ==========================================
    // PRE-CHECKS 1, 2, 3 INTEGRATION TESTS
    // ==========================================

    [Fact]
    public async Task PreCheck1_DraftCourses_HiddenFromAnonAndStudents_VisibleOnlyToAdminAndOwnerInstructor()
    {
        var (admin, _) = await CreateUserAndLoginAsync(UserRoles.Admin);
        var (instructorA, _) = await CreateUserAndLoginAsync(UserRoles.Instructor);
        var (instructorB, _) = await CreateUserAndLoginAsync(UserRoles.Instructor);
        var (student, _) = await CreateUserAndLoginAsync(UserRoles.Student);

        Guid draftByAId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var cat = await db.Categories.FirstOrDefaultAsync()
                ?? db.Categories.Add(new Category { Name = "PreCheckCat", Slug = $"pc-{Guid.NewGuid():N}" }).Entity;
            var draft = new Course
            {
                Title = $"Secret Draft {Guid.NewGuid():N}",
                Slug = $"secret-draft-{Guid.NewGuid():N}",
                Status = CourseStatus.Draft,
                Category = cat,
                InstructorId = instructorA.User.Id
            };
            db.Courses.Add(draft);
            await db.SaveChangesAsync();
            draftByAId = draft.Id;
        }

        // Anonymous & Student cannot see Draft via includeAllStatuses, status=0, or by id
        (await _factory.CreateClient().GetFromJsonAsync<PagedResult<CourseSummaryDto>>("/api/courses?includeAllStatuses=true&pageSize=100"))!
            .Items.Should().NotContain(c => c.Id == draftByAId);
        (await _factory.CreateClient().GetAsync($"/api/courses/{draftByAId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        using var studentClient = CreateAuthedClient(student.AccessToken);
        (await studentClient.GetFromJsonAsync<PagedResult<CourseSummaryDto>>("/api/courses?includeAllStatuses=true&pageSize=100"))!
            .Items.Should().NotContain(c => c.Id == draftByAId);
        (await studentClient.GetFromJsonAsync<PagedResult<CourseSummaryDto>>("/api/courses?status=Draft&pageSize=100"))!
            .Items.Should().BeEmpty();
        (await studentClient.GetAsync($"/api/courses/{draftByAId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Other instructor cannot see instructorA's Draft
        using var instrBClient = CreateAuthedClient(instructorB.AccessToken);
        (await instrBClient.GetFromJsonAsync<PagedResult<CourseSummaryDto>>("/api/courses?includeAllStatuses=true&pageSize=100"))!
            .Items.Should().NotContain(c => c.Id == draftByAId);

        // Owner instructorA and Admin see it
        using var instrAClient = CreateAuthedClient(instructorA.AccessToken);
        (await instrAClient.GetFromJsonAsync<PagedResult<CourseSummaryDto>>("/api/courses?includeAllStatuses=true&pageSize=100"))!
            .Items.Should().Contain(c => c.Id == draftByAId);

        using var adminClient = CreateAuthedClient(admin.AccessToken);
        (await adminClient.GetFromJsonAsync<PagedResult<CourseSummaryDto>>("/api/courses?includeAllStatuses=true&pageSize=100"))!
            .Items.Should().Contain(c => c.Id == draftByAId);
    }

    [Fact]
    public async Task PreCheck2_CohortEnrollment_SetsIsEnrolledAndHasAccessInCatalog()
    {
        var (cohortStudent, _) = await CreateUserAndLoginAsync(UserRoles.Student);
        var (otherStudent, _) = await CreateUserAndLoginAsync(UserRoles.Student);
        var (cohortTeacher, _) = await CreateUserAndLoginAsync(UserRoles.Teacher);

        Guid courseId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var cat = await db.Categories.FirstOrDefaultAsync()
                ?? db.Categories.Add(new Category { Name = "CohortCat", Slug = $"cc-{Guid.NewGuid():N}" }).Entity;
            var course = new Course
            {
                Title = $"Cohort Course {Guid.NewGuid():N}",
                Slug = $"cohort-course-{Guid.NewGuid():N}",
                Status = CourseStatus.Published,
                DeliveryMode = DeliveryMode.Cohort,
                Category = cat,
                InstructorId = Guid.NewGuid()
            };
            var cohort = new Cohort
            {
                Name = $"G-{Guid.NewGuid():N}"[..8],
                Course = course,
                TeacherId = cohortTeacher.User.Id,
                StartDate = DateTime.UtcNow.AddDays(-2),
                Status = CohortStatus.Active
            };
            var ce = new CohortEnrollment
            {
                Cohort = cohort,
                StudentId = cohortStudent.User.Id,
                Status = CohortEnrollmentStatus.Enrolled
            };
            db.Courses.Add(course);
            db.Cohorts.Add(cohort);
            db.CohortEnrollments.Add(ce);
            await db.SaveChangesAsync();
            courseId = course.Id;
        }

        using var csClient = CreateAuthedClient(cohortStudent.AccessToken);
        var csCatalog = await csClient.GetFromJsonAsync<PagedResult<CourseSummaryDto>>("/api/courses?pageSize=100");
        var csItem = csCatalog!.Items.Single(c => c.Id == courseId);
        csItem.IsEnrolled.Should().BeTrue();
        csItem.HasAccess.Should().BeTrue();

        using var ctClient = CreateAuthedClient(cohortTeacher.AccessToken);
        var ctDetail = await ctClient.GetFromJsonAsync<CourseDetailDto>($"/api/courses/{courseId}");
        ctDetail!.HasAccess.Should().BeTrue();

        using var osClient = CreateAuthedClient(otherStudent.AccessToken);
        var osItem = (await osClient.GetFromJsonAsync<PagedResult<CourseSummaryDto>>("/api/courses?pageSize=100"))!.Items.Single(c => c.Id == courseId);
        osItem.IsEnrolled.Should().BeFalse();
        osItem.HasAccess.Should().BeFalse();
    }

    [Fact]
    public async Task PreCheck3_EmailChange_InDevelopmentWithoutSmtp_SavesPendingEmailAndCompletesFlow()
    {
        using var devFactory = new DevSmtpUnconfiguredApiFactory();
        var client = devFactory.CreateClient();

        using var scope = devFactory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = $"devsmtp_{Guid.NewGuid():N}@pragma.edu.az";
        var pw = NewRuntimePassword();
        var user = new ApplicationUser
        {
            Email = email,
            UserName = email,
            FirstName = "Dev",
            LastName = "User",
            IsActive = true,
            IsDeleted = false
        };
        (await userManager.CreateAsync(user, pw)).Succeeded.Should().BeTrue();
        await userManager.AddToRoleAsync(user, UserRoles.Student);

        var loginRes = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, pw));
        var auth = (await loginRes.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        var targetEmail = $"devtarget_{Guid.NewGuid():N}@pragma.edu.az";
        var res = await client.PutAsJsonAsync("/api/v1/account/email", new ChangeEmailRequest(pw, targetEmail));
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        var initiated = await res.Content.ReadFromJsonAsync<EmailChangeInitiatedDto>();
        initiated!.ConfirmationSent.Should().BeFalse();
        initiated.DevConsoleFallback.Should().BeTrue();
        initiated.PendingEmail.Should().Be(targetEmail);

        var me = await client.GetFromJsonAsync<AccountProfileDto>("/api/v1/account/me");
        me!.PendingEmail.Should().Be(targetEmail);
    }

    // ==========================================
    // PHASE B: ADMIN USER MANAGEMENT API & MVC TESTS
    // ==========================================

    [Fact]
    public async Task PhaseB_NonAdmin_Receives403_OnAllAdminUserEndpoints()
    {
        var (student, _) = await CreateUserAndLoginAsync(UserRoles.Student);
        var (teacher, _) = await CreateUserAndLoginAsync(UserRoles.Teacher);
        var targetId = Guid.NewGuid();

        foreach (var token in new[] { student.AccessToken, teacher.AccessToken })
        {
            using var c = CreateAuthedClient(token);
            (await c.GetAsync("/api/admin/users")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await c.GetAsync($"/api/admin/users/{targetId}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await c.PostAsJsonAsync("/api/admin/users/staff", new CreateStaffUserDto("A", "a@b.az", UserRoles.Teacher))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await c.PostAsync($"/api/admin/users/{targetId}/toggle-lock", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await c.PostAsJsonAsync($"/api/admin/users/{targetId}/grant-pro", new GrantProDto(1))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await c.PostAsync($"/api/admin/users/{targetId}/revoke-pro", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task PhaseB_FilterSearchPagination_TeacherCounts_Details_LockUnlock_Pro_CreateStaff_AuditLogs()
    {
        var (admin, _) = await CreateUserAndLoginAsync(UserRoles.Admin);
        var (student, studentPw) = await CreateUserAndLoginAsync(UserRoles.Student, "pb_student");
        var (teacher, _) = await CreateUserAndLoginAsync(UserRoles.Teacher, "pb_teacher");
        using var adminClient = CreateAuthedClient(admin.AccessToken);

        // Seed 1 authored course and 1 cohort taught by teacher, plus student enrollment
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var cat = await db.Categories.FirstOrDefaultAsync()
                ?? db.Categories.Add(new Category { Name = "PB Cat", Slug = $"pbcat-{Guid.NewGuid():N}" }).Entity;
            var course = new Course
            {
                Title = "Teacher Authored Course",
                Slug = $"tc-{Guid.NewGuid():N}",
                Status = CourseStatus.Published,
                Category = cat,
                InstructorId = teacher.User.Id
            };
            var cohort = new Cohort
            {
                Name = "PB-Cohort-1",
                Course = course,
                TeacherId = teacher.User.Id,
                StartDate = DateTime.UtcNow,
                Status = CohortStatus.Active
            };
            db.Courses.Add(course);
            db.Cohorts.Add(cohort);
            db.Enrollments.Add(new Enrollment { Course = course, StudentId = student.User.Id });
            await db.SaveChangesAsync();
        }

        // 1. Role filter & search & teacher cohort/course counts
        var teacherList = await adminClient.GetFromJsonAsync<PagedResult<AdminUserListItemDto>>(
            $"/api/admin/users?role=Teacher&search={Uri.EscapeDataString(teacher.User.Email)}&pageNumber=1&pageSize=10");
        teacherList!.TotalCount.Should().Be(1);
        var tItem = teacherList.Items.Single();
        tItem.CohortCount.Should().BeGreaterThanOrEqualTo(1);
        tItem.CourseCount.Should().BeGreaterThanOrEqualTo(1);

        // 2. Detail endpoint
        var detailRes = await adminClient.GetAsync($"/api/admin/users/{student.User.Id}");
        detailRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var detailJson = await detailRes.Content.ReadAsStringAsync();
        detailJson.Should().NotContainEquivalentOf("passwordHash");
        detailJson.Should().NotContainEquivalentOf("securityStamp");
        var detail = (await adminClient.GetFromJsonAsync<AdminUserDetailDto>($"/api/admin/users/{student.User.Id}"))!;
        detail.Courses.Should().Contain(c => c.Title == "Teacher Authored Course");

        // 3. Grant & Revoke Pro
        var grantRes = await adminClient.PostAsJsonAsync($"/api/admin/users/{student.User.Id}/grant-pro", new GrantProDto(3));
        grantRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var afterGrant = (await adminClient.GetFromJsonAsync<AdminUserDetailDto>($"/api/admin/users/{student.User.Id}"))!;
        afterGrant.IsPro.Should().BeTrue();
        afterGrant.ProExpiresAtUtc.Should().NotBeNull();

        var revokeRes = await adminClient.PostAsync($"/api/admin/users/{student.User.Id}/revoke-pro", null);
        revokeRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var afterRevoke = (await adminClient.GetFromJsonAsync<AdminUserDetailDto>($"/api/admin/users/{student.User.Id}"))!;
        afterRevoke.IsPro.Should().BeFalse();

        // 4. Block student: token revoked immediately, refresh fails, login fails; then Unblock
        using var studentClient = CreateAuthedClient(student.AccessToken);
        var lockRes = await adminClient.PostAsync($"/api/admin/users/{student.User.Id}/toggle-lock", null);
        lockRes.StatusCode.Should().Be(HttpStatusCode.OK);

        (await studentClient.GetAsync("/api/v1/account/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await RefreshCookie.RefreshAsync(_client, _refreshTokens[student.User.Id])).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(student.User.Email, studentPw))).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var unlockRes = await adminClient.PostAsync($"/api/admin/users/{student.User.Id}/toggle-lock", null);
        unlockRes.StatusCode.Should().Be(HttpStatusCode.OK);
        (await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(student.User.Email, studentPw))).StatusCode.Should().Be(HttpStatusCode.OK);

        // 5. Self-block forbidden
        (await adminClient.PostAsync($"/api/admin/users/{admin.User.Id}/toggle-lock", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 6. Create Staff (Teacher / Instructor) with one-time temporary password -> login works!
        var staffEmail = $"staff_{Guid.NewGuid():N}@pragma.edu.az";
        var staffCreateRes = await adminClient.PostAsJsonAsync("/api/admin/users/staff",
            new CreateStaffUserDto("Kənan Müəllim", staffEmail, UserRoles.Instructor));
        staffCreateRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var staffCreated = (await staffCreateRes.Content.ReadFromJsonAsync<CreateStaffUserResultDto>())!;
        staffCreated.Role.Should().Be(UserRoles.Instructor);
        staffCreated.TemporaryPassword.Should().NotBeNullOrWhiteSpace();
        PasswordPolicy.Validate(staffCreated.TemporaryPassword).Should().BeEmpty();

        var staffLogin = await _client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequestDto(staffEmail, staffCreated.TemporaryPassword));
        staffLogin.StatusCode.Should().Be(HttpStatusCode.OK);
        var staffAuth = (await staffLogin.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        staffAuth.User.Roles.Should().Contain(UserRoles.Instructor);

        // 7. Audit logs written & never contain temporary password
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var targetIdStr = student.User.Id.ToString();
        var studentLogs = await verifyDb.AuditLogs.Where(l => l.EntityId == targetIdStr).ToListAsync();
        studentLogs.Should().Contain(l => l.Action == "UserProGranted");
        studentLogs.Should().Contain(l => l.Action == "UserProRevoked");
        studentLogs.Should().Contain(l => l.Action == "UserBlocked");
        studentLogs.Should().Contain(l => l.Action == "UserUnblocked");

        var staffLog = await verifyDb.AuditLogs.FirstAsync(l => l.EntityId == staffCreated.Id.ToString() && l.Action == "StaffUserCreated");
        staffLog.Details.Should().NotContain(staffCreated.TemporaryPassword);
    }

    [Fact]
    public async Task PhaseB_AdminMvc_DashboardAndUsersViews_RenderLinksDetailsAndOneTimePasswordWithoutDeleteOrNativeConfirm()
    {
        var mvcClient = _adminFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        // Login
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

        // Dashboard cards link to lists + Teachers card exists
        _adminFactory.ApiClientMock.Setup(x => x.GetCoursesAsync(It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedResult<CourseSummaryDto>([], 0, 1, 50));
        _adminFactory.ApiClientMock.Setup(x => x.GetCategoriesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _adminFactory.ApiClientMock.Setup(x => x.GetLeaderboardAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _adminFactory.ApiClientMock.Setup(x => x.GetSystemStatisticsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SystemStatisticsDto(10, 4, 2, 3, 5, 4, 3, 8, 2, 3, 85m));

        var dashHtml = WebUtility.HtmlDecode(await (await mvcClient.GetAsync("/Dashboard")).Content.ReadAsStringAsync());
        dashHtml.Should().Contain("/Courses");
        dashHtml.Should().Contain("/Categories");
        dashHtml.Should().Contain("role=Student");
        dashHtml.Should().Contain("role=Teacher");
        dashHtml.Should().Contain("Müəllimlər");

        // Users index has no Delete button, no AssignRoles button, no native confirm(
        var userId = Guid.NewGuid();
        _adminFactory.ApiClientMock
            .Setup(x => x.GetUsersAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedResult<AdminUserListItemDto>(
                [new AdminUserListItemDto(userId, "teacher1@pragma.edu.az", "Teacher One", [UserRoles.Teacher], false, DateTime.UtcNow, true, false, null, 2, 1)],
                1, 1, 20));

        var usersRes = await mvcClient.GetAsync("/Users?role=Teacher");
        usersRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var usersHtml = WebUtility.HtmlDecode(await usersRes.Content.ReadAsStringAsync());
        usersHtml.Should().NotContain("return confirm(");
        usersHtml.Should().NotContain("/Users/Delete");
        usersHtml.Should().NotContain("AssignRoles");
        usersHtml.Should().Contain("Kohort sayı");
        usersHtml.Should().Contain("Kurs sayı");

        // CreateStaff shows one-time password
        var csrf = ExtractAntiForgeryToken(usersHtml);
        var generatedTempPw = $"Tmp!{Guid.NewGuid():N}9a";
        _adminFactory.ApiClientMock
            .Setup(x => x.CreateStaffUserAsync(It.IsAny<CreateStaffUserDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((new CreateStaffUserResultDto(Guid.NewGuid(), "newteacher@pragma.edu.az", "New Teacher", UserRoles.Teacher, generatedTempPw), (string?)null));

        var createStaffPost = await mvcClient.PostAsync("/Users/CreateStaff", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["NewStaff.FullName"] = "New Teacher",
            ["NewStaff.Email"] = "newteacher@pragma.edu.az",
            ["NewStaff.Role"] = "Teacher",
            ["__RequestVerificationToken"] = csrf
        }));
        createStaffPost.StatusCode.Should().Be(HttpStatusCode.Redirect);

        var afterCreateHtml = WebUtility.HtmlDecode(await (await mvcClient.GetAsync("/Users?role=Teacher")).Content.ReadAsStringAsync());
        afterCreateHtml.Should().Contain(generatedTempPw);

        // User Details view renders
        _adminFactory.ApiClientMock
            .Setup(x => x.GetUserByIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AdminUserDetailDto(
                userId, "teacher1@pragma.edu.az", "Teacher", "One", "Teacher One", "+994501234567",
                [UserRoles.Teacher], true, false, null, true, DateTime.UtcNow.AddMonths(2), DateTime.UtcNow,
                [new AdminUserCohortItemDto(Guid.NewGuid(), "BE-102", "Backend", CohortStatus.Active, "Teacher")],
                []));

        var detailsRes = await mvcClient.GetAsync($"/Users/Details/{userId}");
        detailsRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var detailsHtml = WebUtility.HtmlDecode(await detailsRes.Content.ReadAsStringAsync());
        detailsHtml.Should().Contain("teacher1@pragma.edu.az");
        detailsHtml.Should().Contain("BE-102");
        detailsHtml.Should().NotContain("return confirm(");
    }

    private static string ExtractAntiForgeryToken(string html)
    {
        var match = Regex.Match(html, @"name=""__RequestVerificationToken""\s+type=""hidden""\s+value=""([^""]+)""");
        if (!match.Success)
            match = Regex.Match(html, @"value=""([^""]+)""\s+name=""__RequestVerificationToken""");
        return match.Groups[1].Value;
    }
}
