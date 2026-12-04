using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Pragma.Application.Contracts;
using Pragma.Domain.Enums;

namespace Pragma.API.Authorization;

/// <summary>
/// Gözləmə statusu hər sorğuda bazadan oxunur, ona görə admin təsdiqi yenidən daxil olmadan qüvvəyə minir.
/// </summary>
public sealed class InstructorApprovedHandler : AuthorizationHandler<InstructorApprovedRequirement>
{
    private static readonly string[] ApprovedStaffRoles = [UserRoles.Admin, UserRoles.Teacher, UserRoles.Moderator];

    private readonly IUserLookupService _userLookup;

    public InstructorApprovedHandler(IUserLookupService userLookup) => _userLookup = userLookup;

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, InstructorApprovedRequirement requirement)
    {
        if (!RequiresApprovalCheck(context.User))
        {
            context.Succeed(requirement);
            return;
        }

        if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return;
        }

        var ct = (context.Resource as HttpContext)?.RequestAborted ?? CancellationToken.None;
        if (await _userLookup.IsPendingInstructorAsync(userId, ct))
        {
            context.Fail(new AuthorizationFailureReason(this, InstructorApprovedRequirement.FailureCode));
            return;
        }

        context.Succeed(requirement);
    }

    private static bool RequiresApprovalCheck(ClaimsPrincipal user) =>
        user.IsInRole(UserRoles.Instructor) && !ApprovedStaffRoles.Any(user.IsInRole);
}
