using Pragma.Application.Common;
using Pragma.Application.DTOs.Groups;

namespace Pragma.Application.Contracts;

public interface IGroupService
{
    Task<Result<IReadOnlyList<GroupCardDto>>> GetMyGroupsAsync(
        Guid currentUserId,
        bool isAdmin,
        bool isTeacher,
        bool isInstructor,
        CancellationToken ct = default);

    Task<Result<GroupDetailDto>> GetGroupDetailAsync(
        Guid cohortId,
        Guid currentUserId,
        bool isAdmin,
        bool isInstructor = false,
        CancellationToken ct = default);
}
