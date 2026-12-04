using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Auth;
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
}
