using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Announcements;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Courses;
using Pragma.Application.DTOs.Groups;
using Pragma.Application.DTOs.LiveSession;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.IntegrationTests;

public class InstructorGroupAccessIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public InstructorGroupAccessIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient Client, Guid UserId)> RegisterInstructorAsync(bool approve)
    {
        var client = _factory.CreateClient();
        var reg = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto(
            "Instr", "Test", $"instr_{Guid.NewGuid():N}@pragma.edu.az", $"In!{Guid.NewGuid():N}1aA", Role: UserRoles.Instructor));
        reg.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = (await reg.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        if (approve)
        {
            var admin = _factory.CreateClient();
            var login = await admin.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto("admin@pragma.edu.az", CustomWebApplicationFactory.TestAdminPassword));
            admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await login.Content.ReadFromJsonAsync<AuthResponseDto>())!.AccessToken);
            (await admin.PostAsync($"/api/admin/users/{auth.User.Id}/approve-instructor", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        return (client, auth.User.Id);
    }

    private async Task<Guid> CreateCohortForCourseOwnedByAsync(Guid instructorId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        var categoryId = await db.Categories.AsNoTracking().Select(c => c.Id).FirstAsync();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var course = new Course
        {
            Title = $"Instructor course {suffix}",
            Slug = $"instructor-course-{suffix}",
            CategoryId = categoryId,
            InstructorId = instructorId,
            Status = CourseStatus.Published
        };
        var cohort = new Cohort
        {
            CourseId = course.Id,
            Name = $"Group {suffix}",
            TeacherId = Guid.NewGuid(),
            StartDate = DateTime.UtcNow.AddDays(-1)
        };
        db.Courses.Add(course);
        db.Cohorts.Add(cohort);
        await db.SaveChangesAsync();
        return cohort.Id;
    }

    [Fact]
    public async Task ApprovedCourseInstructor_CanOpenGroupAndStartNow()
    {
        var (owner, ownerId) = await RegisterInstructorAsync(approve: true);
        var cohortId = await CreateCohortForCourseOwnedByAsync(ownerId);

        var myGroups = await owner.GetFromJsonAsync<List<GroupCardDto>>("/api/groups/my");
        myGroups!.Select(g => g.CohortId).Should().Contain(cohortId);

        (await owner.GetAsync($"/api/groups/{cohortId}")).StatusCode.Should().Be(HttpStatusCode.OK);

        var start = await owner.PostAsync($"/api/live-sessions/groups/{cohortId}/start-now", null);
        start.StatusCode.Should().Be(HttpStatusCode.OK, await start.Content.ReadAsStringAsync());
        var join = (await start.Content.ReadFromJsonAsync<JoinLiveSessionResponseDto>())!;
        join.IsOwner.Should().BeTrue();

        (await owner.PostAsync($"/api/live-sessions/{join.SessionId}/heartbeat", null)).IsSuccessStatusCode.Should().BeTrue();
        (await owner.PostAsync($"/api/live-sessions/{join.SessionId}/end", null)).IsSuccessStatusCode.Should().BeTrue();
    }

    [Fact]
    public async Task InstructorOfAnotherCourse_IsForbidden()
    {
        var (_, ownerId) = await RegisterInstructorAsync(approve: true);
        var (other, _) = await RegisterInstructorAsync(approve: true);
        var cohortId = await CreateCohortForCourseOwnedByAsync(ownerId);

        var myGroups = await other.GetFromJsonAsync<List<GroupCardDto>>("/api/groups/my");
        myGroups!.Select(g => g.CohortId).Should().NotContain(cohortId);

        (await other.GetAsync($"/api/groups/{cohortId}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await other.PostAsync($"/api/live-sessions/groups/{cohortId}/start-now", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task PendingInstructor_IsForbiddenEvenForOwnCourse()
    {
        var (pending, pendingId) = await RegisterInstructorAsync(approve: false);
        var cohortId = await CreateCohortForCourseOwnedByAsync(pendingId);

        var myGroups = await pending.GetFromJsonAsync<List<GroupCardDto>>("/api/groups/my");
        myGroups!.Select(g => g.CohortId).Should().NotContain(cohortId);

        (await pending.GetAsync($"/api/groups/{cohortId}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await pending.PostAsync($"/api/live-sessions/groups/{cohortId}/start-now", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private static CreateLiveSessionDto Schedule(Guid cohortId) =>
        new(cohortId, "Planlı dərs", DateTime.UtcNow.AddHours(2), 60, null);

    private static UpdateLiveSessionDto Reschedule() =>
        new("Yenilənmiş dərs", DateTime.UtcNow.AddHours(3), 45, null);

    private async Task<HttpClient> AdminClientAsync()
    {
        var admin = _factory.CreateClient();
        var login = await admin.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto("admin@pragma.edu.az", CustomWebApplicationFactory.TestAdminPassword));
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await login.Content.ReadFromJsonAsync<AuthResponseDto>())!.AccessToken);
        return admin;
    }

    [Fact]
    public async Task ApprovedCourseInstructor_CanScheduleUpdateCancelAndDeleteSessions()
    {
        var (owner, ownerId) = await RegisterInstructorAsync(approve: true);
        var cohortId = await CreateCohortForCourseOwnedByAsync(ownerId);

        var create = await owner.PostAsJsonAsync("/api/live-sessions", Schedule(cohortId));
        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync());
        var sessionId = await create.Content.ReadFromJsonAsync<Guid>();

        (await owner.PutAsJsonAsync($"/api/live-sessions/{sessionId}", Reschedule())).StatusCode.Should().Be(HttpStatusCode.OK);
        (await owner.PostAsync($"/api/live-sessions/{sessionId}/cancel", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await owner.DeleteAsync($"/api/live-sessions/{sessionId}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ScheduleEndpoints_ForbidOtherInstructorPendingInstructorAndAdmin()
    {
        var (owner, ownerId) = await RegisterInstructorAsync(approve: true);
        var (other, _) = await RegisterInstructorAsync(approve: true);
        var (pending, pendingId) = await RegisterInstructorAsync(approve: false);
        var admin = await AdminClientAsync();
        var cohortId = await CreateCohortForCourseOwnedByAsync(ownerId);
        var pendingCohortId = await CreateCohortForCourseOwnedByAsync(pendingId);
        var sessionId = await (await owner.PostAsJsonAsync("/api/live-sessions", Schedule(cohortId))).Content.ReadFromJsonAsync<Guid>();

        foreach (var client in new[] { other, admin })
        {
            (await client.PostAsJsonAsync("/api/live-sessions", Schedule(cohortId))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await client.PutAsJsonAsync($"/api/live-sessions/{sessionId}", Reschedule())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await client.PostAsync($"/api/live-sessions/{sessionId}/cancel", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await client.DeleteAsync($"/api/live-sessions/{sessionId}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        var pendingCreate = await pending.PostAsJsonAsync("/api/live-sessions", Schedule(pendingCohortId));
        pendingCreate.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await pendingCreate.Content.ReadAsStringAsync()).Should().Contain("InstructorPendingApproval");
    }

    private async Task<(HttpClient Client, Guid UserId)> RegisterModeratorAsync()
    {
        var anonymous = _factory.CreateClient();
        var email = $"mod_{Guid.NewGuid():N}@pragma.edu.az";
        var password = $"Md!{Guid.NewGuid():N}1aA";
        var reg = await anonymous.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto("Mod", "Test", email, password));
        reg.StatusCode.Should().Be(HttpStatusCode.OK);
        var userId = (await reg.Content.ReadFromJsonAsync<AuthResponseDto>())!.User.Id;

        var admin = await AdminClientAsync();
        var roles = await admin.PutAsJsonAsync($"/api/admin/users/{userId}/roles", new { Roles = new[] { UserRoles.Moderator } });
        roles.StatusCode.Should().Be(HttpStatusCode.OK, await roles.Content.ReadAsStringAsync());

        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, password));
        var auth = (await login.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        auth.User.Roles.Should().Contain(UserRoles.Moderator);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (client, userId);
    }

    private async Task<Guid> CourseIdOfCohortAsync(Guid cohortId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        return await db.Cohorts.AsNoTracking().Where(c => c.Id == cohortId).Select(c => c.CourseId).SingleAsync();
    }

    private async Task<HttpResponseMessage> UpdateCourseAsync(HttpClient client, Guid courseId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        var course = await db.Courses.AsNoTracking().SingleAsync(c => c.Id == courseId);
        return await client.PutAsJsonAsync($"/api/courses/{courseId}", new UpdateCourseDto(
            course.Title + " (yeniləndi)", "Qısa", "Təsvir", null, 0m, true, CourseLevel.Beginner, course.CategoryId, course.Status));
    }

    [Fact]
    public async Task CourseManagementPolicy_AllowsApprovedOwnerAndModeratorOwner_ForbidsOthers()
    {
        var (owner, ownerId) = await RegisterInstructorAsync(approve: true);
        var (other, _) = await RegisterInstructorAsync(approve: true);
        var (pending, pendingId) = await RegisterInstructorAsync(approve: false);
        var (moderator, moderatorId) = await RegisterModeratorAsync();
        var ownerCourseId = await CourseIdOfCohortAsync(await CreateCohortForCourseOwnedByAsync(ownerId));
        var pendingCourseId = await CourseIdOfCohortAsync(await CreateCohortForCourseOwnedByAsync(pendingId));
        var moderatorCourseId = await CourseIdOfCohortAsync(await CreateCohortForCourseOwnedByAsync(moderatorId));

        (await UpdateCourseAsync(owner, ownerCourseId)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await UpdateCourseAsync(moderator, moderatorCourseId)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await UpdateCourseAsync(other, ownerCourseId)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await UpdateCourseAsync(moderator, ownerCourseId)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var pendingResponse = await UpdateCourseAsync(pending, pendingCourseId);
        pendingResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await pendingResponse.Content.ReadAsStringAsync()).Should().Contain("InstructorPendingApproval");
    }

    [Fact]
    public async Task Moderator_CannotOpenOrStartCohortOfOwnCourse()
    {
        var (moderator, moderatorId) = await RegisterModeratorAsync();
        var cohortId = await CreateCohortForCourseOwnedByAsync(moderatorId);

        (await moderator.GetAsync($"/api/groups/{cohortId}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await moderator.PostAsync($"/api/live-sessions/groups/{cohortId}/start-now", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task PendingInstructor_CannotPostAnnouncement()
    {
        var (pending, pendingId) = await RegisterInstructorAsync(approve: false);
        var cohortId = await CreateCohortForCourseOwnedByAsync(pendingId);

        var response = await pending.PostAsJsonAsync("/api/v1/announcements", new CreateAnnouncementDto("Elan", "Mətn", cohortId));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.Content.ReadAsStringAsync()).Should().Contain("InstructorPendingApproval");
    }
}
