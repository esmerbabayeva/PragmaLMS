using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Quizzes;
using Pragma.Domain.Enums;

namespace Pragma.API.Controllers;

/// <summary>
/// Açıq (OpenText) quiz cavablarının müəllim tərəfindən yoxlanması: «Yoxlanmalı cavablar» siyahısı, detal və qiymətləndirmə.
/// </summary>
[Authorize(Policy = AuthorizationPolicies.CanGradeStudents)]
[Route("api/quiz-reviews")]
public class QuizReviewsController : BaseApiController
{
    private readonly IQuizReviewService _reviews;
    private readonly ICurrentUserService _currentUser;

    public QuizReviewsController(IQuizReviewService reviews, ICurrentUserService currentUser)
    {
        _reviews = reviews;
        _currentUser = currentUser;
    }

    private bool IsAdmin => _currentUser.IsInRole(UserRoles.Admin);

    /// <summary>
    /// Müəllimin yoxlamalı olduğu (PendingReview) cəhdlər. Ən köhnə təhvil birinci gəlir. pageSize ≤ 100.
    /// </summary>
    [HttpGet("pending")]
    [ProducesResponseType(typeof(PagedResult<PendingQuizReviewItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<PendingQuizReviewItemDto>>> GetPending(
        [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var userId = _currentUser.UserId;
        if (!userId.HasValue) return Unauthorized();
        return Ok(await _reviews.GetPendingAsync(userId.Value, IsAdmin, pageNumber, pageSize, ct));
    }

    /// <summary>
    /// Cəhdin detalları: sual, nümunə cavab, rubrika, tələbənin mətni və AI bal təklifi.
    /// </summary>
    [HttpGet("{attemptId:guid}")]
    [ProducesResponseType(typeof(QuizReviewDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<QuizReviewDetailDto>> GetDetail(Guid attemptId, CancellationToken ct)
    {
        var userId = _currentUser.UserId;
        if (!userId.HasValue) return Unauthorized();
        return HandleResult(await _reviews.GetDetailAsync(attemptId, userId.Value, IsAdmin, ct));
    }

    /// <summary>
    /// Açıq cavabları qiymətləndirir (bal + şərh). Bütün yoxlanmalı cavablara bal verildikdə cəhd Completed olur,
    /// keçid, XP və növbəti dərsin açılması bundan sonra hesablanır.
    /// </summary>
    [HttpPost("{attemptId:guid}/grade")]
    [ProducesResponseType(typeof(QuizResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<QuizResultDto>> Grade(Guid attemptId, [FromBody] GradeQuizAttemptDto dto, CancellationToken ct)
    {
        var userId = _currentUser.UserId;
        if (!userId.HasValue) return Unauthorized();
        return HandleResult(await _reviews.GradeAsync(attemptId, dto, userId.Value, IsAdmin, ct));
    }
}
