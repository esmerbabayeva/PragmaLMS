using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Moq;
using Pragma.API.Authorization;
using Pragma.Application.Contracts;
using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class InstructorApprovedHandlerTests
{
    [Theory]
    [InlineData(new[] { UserRoles.Instructor }, true, false)]
    [InlineData(new[] { UserRoles.Instructor }, false, true)]
    [InlineData(new[] { UserRoles.Instructor, UserRoles.Teacher }, true, true)]
    [InlineData(new[] { UserRoles.Instructor, UserRoles.Admin }, true, true)]
    [InlineData(new[] { UserRoles.Teacher }, true, true)]
    [InlineData(new[] { UserRoles.Moderator }, true, true)]
    [InlineData(new[] { UserRoles.Moderator }, false, true)]
    [InlineData(new[] { UserRoles.Instructor, UserRoles.Moderator }, true, true)]
    [InlineData(new[] { UserRoles.Student }, true, true)]
    public async Task Handle_BlocksOnlyPendingInstructorsWithoutStaffRole(string[] roles, bool isPending, bool expectedSuccess)
    {
        var userId = Guid.NewGuid();
        var lookup = new Mock<IUserLookupService>();
        lookup.Setup(l => l.IsPendingInstructorAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(isPending);
        var claims = roles.Select(r => new Claim(ClaimTypes.Role, r)).Append(new Claim(ClaimTypes.NameIdentifier, userId.ToString()));
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
        var requirement = new InstructorApprovedRequirement();
        var context = new AuthorizationHandlerContext([requirement], user, resource: null);

        await new InstructorApprovedHandler(lookup.Object).HandleAsync(context);

        Assert.Equal(expectedSuccess, context.HasSucceeded);
        Assert.Equal(!expectedSuccess, context.FailureReasons.Any(r => r.Message == InstructorApprovedRequirement.FailureCode));
    }

    [Fact]
    public async Task Handle_ForModerator_DoesNotQueryPendingStatus()
    {
        var lookup = new Mock<IUserLookupService>(MockBehavior.Strict);
        var claims = new[] { new Claim(ClaimTypes.Role, UserRoles.Moderator), new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()) };
        var context = new AuthorizationHandlerContext([new InstructorApprovedRequirement()], new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")), resource: null);

        await new InstructorApprovedHandler(lookup.Object).HandleAsync(context);

        Assert.True(context.HasSucceeded);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task CourseAccess_ModeratorManagesOnlyOwnCourse(bool ownsCourse, bool expected)
    {
        var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var moderatorId = Guid.NewGuid();
        var course = new Course
        {
            Title = "Moderator kursu",
            Slug = $"mod-{Guid.NewGuid():N}",
            CategoryId = Guid.NewGuid(),
            InstructorId = ownsCourse ? moderatorId : Guid.NewGuid()
        };
        context.Courses.Add(course);
        await context.SaveChangesAsync();

        var canManage = await new CourseAccessService(context)
            .CanManageCourseAsync(course.Id, moderatorId, isAdmin: false);

        Assert.Equal(expected, canManage);
    }
}
