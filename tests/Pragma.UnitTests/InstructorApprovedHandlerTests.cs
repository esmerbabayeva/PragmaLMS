using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Moq;
using Pragma.API.Authorization;
using Pragma.Application.Contracts;
using Pragma.Domain.Enums;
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
}
