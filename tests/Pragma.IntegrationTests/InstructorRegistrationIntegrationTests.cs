using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Account;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Courses;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.IntegrationTests;

public class InstructorRegistrationIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public InstructorRegistrationIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private static RegisterRequestDto NewRegistration(string role) => new(
        "Yeni", "Müəllim", $"instr_{Guid.NewGuid():N}@pragma.edu.az", $"In!{Guid.NewGuid():N}1aA", Role: role);

    private async Task<HttpClient> LoginAsync(string email, string password)
    {
        var client = _factory.CreateClient();
        var res = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, password));
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await res.Content.ReadFromJsonAsync<AuthResponseDto>())!.AccessToken);
        return client;
    }

    private async Task<CreateCourseDto> NewCourseAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        var categoryId = await db.Categories.AsNoTracking().Select(c => c.Id).FirstAsync();
        return new CreateCourseDto("Müəllim kursu " + Guid.NewGuid().ToString("N")[..6], "Qısa", "Təsvir", null, 0m, true, CourseLevel.Beginner, categoryId);
    }

    [Fact]
    public async Task InstructorSelfRegistration_IsPendingUntilAdminApproves_ThenCanCreateCourse()
    {
        var instructor = _factory.CreateClient();
        var reg = await instructor.PostAsJsonAsync("/api/v1/auth/register", NewRegistration(UserRoles.Instructor));
        reg.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = (await reg.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        auth.User.Roles.Should().ContainSingle().Which.Should().Be(UserRoles.Instructor);
        auth.User.IsPendingInstructorApproval.Should().BeTrue();
        instructor.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        var me = (await instructor.GetFromJsonAsync<AccountProfileDto>("/api/v1/account/me"))!;
        me.IsPendingInstructorApproval.Should().BeTrue();

        var blocked = await instructor.PostAsJsonAsync("/api/courses", await NewCourseAsync());
        blocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        blocked.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = (await blocked.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>());
        problem.GetProperty("status").GetInt32().Should().Be(403);
        problem.GetProperty("detail").GetString().Should().Be("Hesabınız hələ admin tərəfindən təsdiqlənməyib.");
        problem.GetProperty("code").GetString().Should().Be("InstructorPendingApproval");
        problem.TryGetProperty("traceId", out _).Should().BeTrue();

        var gradingBlocked = await instructor.GetAsync($"/api/cohorts/{Guid.NewGuid()}/final-submissions");
        gradingBlocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await gradingBlocked.Content.ReadAsStringAsync()).Should().Contain("InstructorPendingApproval");

        var student = _factory.CreateClient();
        var studentReg = await student.PostAsJsonAsync("/api/v1/auth/register", NewRegistration(UserRoles.Student));
        student.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await studentReg.Content.ReadFromJsonAsync<AuthResponseDto>())!.AccessToken);
        (await student.PostAsync($"/api/admin/users/{auth.User.Id}/approve-instructor", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var admin = await LoginAsync("admin@pragma.edu.az", CustomWebApplicationFactory.TestAdminPassword);
        (await admin.PostAsync($"/api/admin/users/{auth.User.Id}/approve-instructor", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PostAsync($"/api/admin/users/{auth.User.Id}/approve-instructor", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var meAfter = (await instructor.GetFromJsonAsync<AccountProfileDto>("/api/v1/account/me"))!;
        meAfter.IsPendingInstructorApproval.Should().BeFalse();

        var created = await instructor.PostAsJsonAsync("/api/courses", await NewCourseAsync());
        created.IsSuccessStatusCode.Should().BeTrue(await created.Content.ReadAsStringAsync());

        var gradingAfter = await instructor.GetAsync($"/api/cohorts/{Guid.NewGuid()}/final-submissions");
        (await gradingAfter.Content.ReadAsStringAsync()).Should().NotContain("InstructorPendingApproval");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        (await db.AuditLogs.AsNoTracking().AnyAsync(a => a.Action == "InstructorApproved" && a.EntityId == auth.User.Id.ToString())).Should().BeTrue();
    }

    [Theory]
    [InlineData(UserRoles.Teacher)]
    [InlineData(UserRoles.Admin)]
    [InlineData(UserRoles.Moderator)]
    public async Task PublicRegistration_WithPrivilegedRole_IsRejected(string role)
    {
        var res = await _factory.CreateClient().PostAsJsonAsync("/api/v1/auth/register", NewRegistration(role));
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task StudentRegistration_IsNotPending()
    {
        var res = await _factory.CreateClient().PostAsJsonAsync("/api/v1/auth/register", NewRegistration(UserRoles.Student));
        var auth = (await res.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        auth.User.Roles.Should().ContainSingle().Which.Should().Be(UserRoles.Student);
        auth.User.IsPendingInstructorApproval.Should().BeFalse();
    }
}
