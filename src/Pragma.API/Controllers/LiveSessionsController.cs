using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.LiveSession;
using Pragma.Domain.Enums;

namespace Pragma.API.Controllers;

/// <summary>
/// Kohort canlı video dərsləri (Daily.co prebuilt və fallback), otağa qoşulma və video qeydlərin idarə edilməsi.
/// </summary>
[Authorize]
[ApiController]
[Route("api/live-sessions")]
public class LiveSessionsController : BaseApiController
{
    private readonly ILiveSessionService _liveSessionService;
    private readonly ICurrentUserService _currentUserService;

    public LiveSessionsController(
        ILiveSessionService liveSessionService,
        ICurrentUserService currentUserService)
    {
        _liveSessionService = liveSessionService;
        _currentUserService = currentUserService;
    }

    /// <summary>
    /// Tələbənin aktiv (Dropped olmayan) kohortlarına aid planlaşdırılmış və canlı dərsləri gətirir.
    /// </summary>
    [HttpGet("my")]
    public async Task<ActionResult<IReadOnlyList<LiveSessionDetailDto>>> GetMyLiveSessions(
        [FromQuery] Guid? courseId,
        CancellationToken ct)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue) return Unauthorized();

        var result = await _liveSessionService.GetMyLiveSessionsAsync(currentUserId.Value, courseId, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Kohorta aid bütün planlaşdırılmış və keçirilmiş canlı dərsləri gətirir.
    /// </summary>
    [HttpGet("cohort/{cohortId:guid}")]
    public async Task<ActionResult<IReadOnlyList<LiveSessionDetailDto>>> GetCohortLiveSessions(Guid cohortId, CancellationToken ct)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue) return Unauthorized();

        var isAdmin = _currentUserService.IsInRole(UserRoles.Admin);
        var result = await _liveSessionService.GetCohortLiveSessionsAsync(cohortId, currentUserId.Value, isAdmin, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Canlı dərs detallarını əldə edir.
    /// </summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<LiveSessionDetailDto>> GetLiveSession(Guid id, CancellationToken ct)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue) return Unauthorized();

        var isAdmin = _currentUserService.IsInRole(UserRoles.Admin);
        var result = await _liveSessionService.GetLiveSessionByIdAsync(id, currentUserId.Value, isAdmin, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Yeni canlı dərs planlaşdırır (Yalnız Müəllim və Admin).
    /// </summary>
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Teacher},{UserRoles.Instructor}")]
    [HttpPost]
    public async Task<ActionResult<Guid>> CreateLiveSession([FromBody] CreateLiveSessionDto dto, CancellationToken ct)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue) return Unauthorized();

        var isAdmin = _currentUserService.IsInRole(UserRoles.Admin);
        var result = await _liveSessionService.CreateLiveSessionAsync(dto, currentUserId.Value, isAdmin, ct);
        if (result.IsSuccess)
        {
            return CreatedAtAction(nameof(GetLiveSession), new { id = result.Value }, result.Value);
        }
        return HandleResult(result);
    }

    /// <summary>
    /// Planlaşdırılmış dərsin məlumatlarını redaktə edir.
    /// </summary>
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Teacher},{UserRoles.Instructor}")]
    [HttpPut("{id:guid}")]
    public async Task<ActionResult> UpdateLiveSession(Guid id, [FromBody] UpdateLiveSessionDto dto, CancellationToken ct)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue) return Unauthorized();

        var isAdmin = _currentUserService.IsInRole(UserRoles.Admin);
        var result = await _liveSessionService.UpdateLiveSessionAsync(id, dto, currentUserId.Value, isAdmin, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Canlı dərsi ləğv edir.
    /// </summary>
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Teacher},{UserRoles.Instructor}")]
    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult> CancelLiveSession(Guid id, CancellationToken ct)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue) return Unauthorized();

        var isAdmin = _currentUserService.IsInRole(UserRoles.Admin);
        var result = await _liveSessionService.CancelLiveSessionAsync(id, currentUserId.Value, isAdmin, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Canlı dərsi silir (Soft delete; hazırda canlı gedən dərs silinə bilməz).
    /// </summary>
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Teacher},{UserRoles.Instructor}")]
    [HttpDelete("{id:guid}")]
    public async Task<ActionResult> DeleteLiveSession(Guid id, CancellationToken ct)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue) return Unauthorized();

        var isAdmin = _currentUserService.IsInRole(UserRoles.Admin);
        var result = await _liveSessionService.DeleteLiveSessionAsync(id, currentUserId.Value, isAdmin, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Canlı dərs otağına qoşulmaq üçün təhlükəsiz qısaömürlü giriş məlumatlarını (meeting token / url) əldə edir.
    /// </summary>
    [HttpPost("{id:guid}/join")]
    public async Task<ActionResult<JoinLiveSessionResponseDto>> JoinLiveSession(Guid id, CancellationToken ct)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue) return Unauthorized();

        var isAdmin = _currentUserService.IsInRole(UserRoles.Admin);
        var result = await _liveSessionService.JoinLiveSessionAsync(id, currentUserId.Value, isAdmin, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Tamamlanmış dərsin video qeydini Daily.co-dan yoxlayaraq sistemə sinxronlaşdırır (Müəllim/Admin).
    /// </summary>
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Teacher},{UserRoles.Instructor}")]
    [HttpPost("{id:guid}/sync-recording")]
    public async Task<ActionResult> SyncRecording(Guid id, CancellationToken ct)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue) return Unauthorized();

        var isAdmin = _currentUserService.IsInRole(UserRoles.Admin);
        var result = await _liveSessionService.SyncRecordingAsync(id, currentUserId.Value, isAdmin, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Tamamlanmış dərsin video qeydini izləmək üçün qısaömürlü giriş linkini əldə edir.
    /// </summary>
    [HttpGet("{id:guid}/recording")]
    public async Task<ActionResult<LiveSessionPlaybackDto>> GetRecording(Guid id, CancellationToken ct)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue) return Unauthorized();

        var isAdmin = _currentUserService.IsInRole(UserRoles.Admin);
        var result = await _liveSessionService.GetPlaybackUrlAsync(id, currentUserId.Value, isAdmin, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Qrup üçün dərhal (planlanmamış) canlı dərs otağı başladır və qoşulma tokenini qaytarır (Müəllim/Admin).
    /// </summary>
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Teacher},{UserRoles.Instructor}")]
    [HttpPost("groups/{cohortId:guid}/start-now")]
    public async Task<ActionResult<JoinLiveSessionResponseDto>> StartNow(Guid cohortId, CancellationToken ct)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue) return Unauthorized();

        var isAdmin = _currentUserService.IsInRole(UserRoles.Admin);
        var result = await _liveSessionService.StartNowAsync(cohortId, currentUserId.Value, isAdmin, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Planlaşdırılmış canlı dərsi istənilən vaxt başladır (Müəllim/Admin).
    /// </summary>
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Teacher},{UserRoles.Instructor}")]
    [HttpPost("{id:guid}/start")]
    public async Task<ActionResult> StartLiveSession(Guid id, CancellationToken ct)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue) return Unauthorized();

        var isAdmin = _currentUserService.IsInRole(UserRoles.Admin);
        var result = await _liveSessionService.StartLiveSessionAsync(id, currentUserId.Value, isAdmin, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Aktiv canlı dərs üçün müəllim heartbeat siqnalını yeniləyir.
    /// </summary>
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Teacher},{UserRoles.Instructor}")]
    [HttpPost("{id:guid}/heartbeat")]
    public async Task<ActionResult> Heartbeat(Guid id, CancellationToken ct)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue) return Unauthorized();

        var isAdmin = _currentUserService.IsInRole(UserRoles.Admin);
        var result = await _liveSessionService.HeartbeatAsync(id, currentUserId.Value, isAdmin, ct);
        return result.IsSuccess ? NoContent() : HandleResult(result);
    }

    /// <summary>
    /// Aktiv canlı dərsi bitirir (Müəllim/Admin).
    /// </summary>
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Teacher},{UserRoles.Instructor}")]
    [HttpPost("{id:guid}/end")]
    public async Task<ActionResult> EndLiveSession(Guid id, CancellationToken ct)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue) return Unauthorized();

        var isAdmin = _currentUserService.IsInRole(UserRoles.Admin);
        var result = await _liveSessionService.EndLiveSessionAsync(id, currentUserId.Value, isAdmin, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Qrupun hazırkı canlı dərs vəziyyətini qaytarır (Kohort üzvləri).
    /// </summary>
    [HttpGet("groups/{cohortId:guid}/live-status")]
    public async Task<ActionResult<CohortLiveStatusDto>> GetCohortLiveStatus(Guid cohortId, CancellationToken ct)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue) return Unauthorized();

        var isAdmin = _currentUserService.IsInRole(UserRoles.Admin);
        var result = await _liveSessionService.GetCohortLiveStatusAsync(cohortId, currentUserId.Value, isAdmin, ct);
        return HandleResult(result);
    }
}
