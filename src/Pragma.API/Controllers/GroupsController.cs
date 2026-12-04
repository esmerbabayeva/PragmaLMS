using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Groups;
using Pragma.Domain.Enums;

namespace Pragma.API.Controllers;

/// <summary>
/// İstifadəçinin qrupları (kohortları), qrup kartları və qrup detalı API nəzarətçisi.
/// </summary>
[Authorize]
[ApiController]
[Route("api/groups")]
public class GroupsController : BaseApiController
{
    private readonly IGroupService _groupService;
    private readonly ICurrentUserService _currentUserService;

    public GroupsController(IGroupService groupService, ICurrentUserService currentUserService)
    {
        _groupService = groupService;
        _currentUserService = currentUserService;
    }

    /// <summary>
    /// İstifadəçinin roluna uyğun qrup kartlarını qaytarır.
    /// </summary>
    [HttpGet("my")]
    public async Task<ActionResult<IReadOnlyList<GroupCardDto>>> GetMyGroups(CancellationToken ct)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue) return Unauthorized();

        var isAdmin = _currentUserService.IsInRole(UserRoles.Admin);
        var isTeacher = _currentUserService.IsInRole(UserRoles.Teacher);
        var isInstructor = _currentUserService.IsInRole(UserRoles.Instructor);

        var result = await _groupService.GetMyGroupsAsync(currentUserId.Value, isAdmin, isTeacher, isInstructor, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Qrupun tam detalını (iştirakçılar, canlı vəziyyət, gələcək və son 10 keçmiş dərs) qaytarır.
    /// </summary>
    [HttpGet("{cohortId:guid}")]
    public async Task<ActionResult<GroupDetailDto>> GetGroupDetail(Guid cohortId, CancellationToken ct)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue) return Unauthorized();

        var isAdmin = _currentUserService.IsInRole(UserRoles.Admin);
        var isInstructor = _currentUserService.IsInRole(UserRoles.Instructor);
        var result = await _groupService.GetGroupDetailAsync(cohortId, currentUserId.Value, isAdmin, isInstructor, ct);
        return HandleResult(result);
    }
}
