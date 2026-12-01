using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Reviews;
using Pragma.Domain.Enums;

namespace Pragma.API.Controllers;

/// <summary>
/// Kurs reytinqi və yazılı rəylər (F7).
/// </summary>
[Authorize]
[ApiController]
[Route("api/courses/{courseId:guid}/reviews")]
public class ReviewsController : BaseApiController
{
    private readonly IReviewService _reviewService;

    public ReviewsController(IReviewService reviewService)
    {
        _reviewService = reviewService;
    }

    /// <summary>
    /// Kursun rəylərini ən yenidən başlayaraq səhifələnmiş qaytarır (pageSize ≤ 100). Qonaq üçün açıqdır.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(PagedResult<ReviewDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResult<ReviewDto>>> GetReviews(
        Guid courseId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
        => HandleResult(await _reviewService.GetCourseReviewsAsync(courseId, page, pageSize, ct));

    /// <summary>
    /// Orta reytinq, rəy sayı, ulduz paylanması; daxil olmuş istifadəçi üçün rəy yaza bilməsi və öz rəyi.
    /// </summary>
    [HttpGet("summary")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(CourseReviewSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CourseReviewSummaryDto>> GetSummary(Guid courseId, CancellationToken ct = default)
        => HandleResult(await _reviewService.GetSummaryAsync(courseId, ct));

    /// <summary>
    /// Kursa yazılmış tələbə 1–5 ulduz və mətnli rəy yazır və ya mövcud rəyini yeniləyir (bir kurs, bir rəy).
    /// </summary>
    /// <remarks>Nümunə: <c>{ "rating": 5, "comment": "Çox faydalı kurs idi." }</c></remarks>
    [HttpPut("my")]
    [ProducesResponseType(typeof(ReviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReviewDto>> UpsertMyReview(Guid courseId, [FromBody] UpsertReviewRequestDto dto, CancellationToken ct = default)
        => HandleResult(await _reviewService.UpsertMyReviewAsync(courseId, dto, ct));

    /// <summary>
    /// Cari istifadəçinin bu kurs üzrə rəyini silir.
    /// </summary>
    [HttpDelete("my")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> DeleteMyReview(Guid courseId, CancellationToken ct = default)
        => HandleResult(await _reviewService.DeleteMyReviewAsync(courseId, ct));

    /// <summary>
    /// Moderasiya: Admin istənilən rəyi silir.
    /// </summary>
    [HttpDelete("{reviewId:guid}")]
    [Authorize(Roles = UserRoles.Admin)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> DeleteReview(Guid courseId, Guid reviewId, CancellationToken ct = default)
        => HandleResult(await _reviewService.DeleteReviewAsync(courseId, reviewId, ct));
}
