using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Reviews;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;

namespace Pragma.Application.Services;

public class ReviewService : IReviewService
{
    private const int MaxPageSize = 100;

    private readonly IAppDbContext _context;
    private readonly ICurrentUserService _currentUser;
    private readonly IUserLookupService _userLookup;
    private readonly IValidator<UpsertReviewRequestDto> _validator;

    public ReviewService(
        IAppDbContext context,
        ICurrentUserService currentUser,
        IUserLookupService userLookup,
        IValidator<UpsertReviewRequestDto> validator)
    {
        _context = context;
        _currentUser = currentUser;
        _userLookup = userLookup;
        _validator = validator;
    }

    public async Task<Result<PagedResult<ReviewDto>>> GetCourseReviewsAsync(Guid courseId, int page, int pageSize, CancellationToken ct = default)
    {
        if (!await CourseExistsAsync(courseId, ct))
            return Result<PagedResult<ReviewDto>>.Failure(CourseNotFound());

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = _context.Reviews.AsNoTracking().Where(r => r.CourseId == courseId);
        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(r => r.UpdatedAtUtc ?? r.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new ReviewRow(r.Id, r.CourseId, r.StudentId, r.Rating, r.Comment, r.CreatedAtUtc, r.UpdatedAtUtc))
            .ToListAsync(ct);

        var items = await MapAsync(rows, ct);
        return Result<PagedResult<ReviewDto>>.Success(new PagedResult<ReviewDto>(items, total, page, pageSize));
    }

    public async Task<Result<CourseReviewSummaryDto>> GetSummaryAsync(Guid courseId, CancellationToken ct = default)
    {
        if (!await CourseExistsAsync(courseId, ct))
            return Result<CourseReviewSummaryDto>.Failure(CourseNotFound());

        var counts = await _context.Reviews
            .AsNoTracking()
            .Where(r => r.CourseId == courseId)
            .GroupBy(r => r.Rating)
            .Select(g => new { Rating = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var distribution = Enumerable.Range(1, 5).ToDictionary(star => star, star => counts.FirstOrDefault(c => c.Rating == star)?.Count ?? 0);
        var reviewCount = distribution.Values.Sum();
        var average = reviewCount == 0
            ? 0.0
            : Math.Round(distribution.Sum(d => d.Key * d.Value) / (double)reviewCount, 1, MidpointRounding.AwayFromZero);

        ReviewDto? myReview = null;
        var canReview = false;
        var userId = _currentUser.UserId;
        if (userId.HasValue)
        {
            canReview = await IsEnrolledAsync(courseId, userId.Value, ct);
            var mine = await _context.Reviews
                .AsNoTracking()
                .Where(r => r.CourseId == courseId && r.StudentId == userId.Value)
                .Select(r => new ReviewRow(r.Id, r.CourseId, r.StudentId, r.Rating, r.Comment, r.CreatedAtUtc, r.UpdatedAtUtc))
                .FirstOrDefaultAsync(ct);
            if (mine != null)
                myReview = (await MapAsync(new[] { mine }, ct)).Single();
        }

        return Result<CourseReviewSummaryDto>.Success(new CourseReviewSummaryDto(courseId, average, reviewCount, distribution, canReview, myReview));
    }

    public async Task<Result<ReviewDto>> UpsertMyReviewAsync(Guid courseId, UpsertReviewRequestDto dto, CancellationToken ct = default)
    {
        var userId = _currentUser.UserId;
        if (!userId.HasValue)
            return Result<ReviewDto>.Failure(Error.Unauthorized("İstifadəçi autentifikasiyadan keçməyib."));

        var validation = await _validator.ValidateAsync(dto, ct);
        if (!validation.IsValid)
            return Result<ReviewDto>.Failure(Error.Validation("Review.Validation", string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));

        if (!await CourseExistsAsync(courseId, ct))
            return Result<ReviewDto>.Failure(CourseNotFound());

        if (!await IsEnrolledAsync(courseId, userId.Value, ct))
            return Result<ReviewDto>.Failure(Error.Forbidden("Review.NotEnrolled", "Rəy yalnız kursa yazılmış tələbələr tərəfindən yazıla bilər."));

        var review = await _context.Reviews
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.CourseId == courseId && r.StudentId == userId.Value, ct);

        var comment = (dto.Comment ?? string.Empty).Trim();
        if (review == null)
        {
            review = new Review { CourseId = courseId, StudentId = userId.Value, Rating = dto.Rating, Comment = comment };
            _context.Reviews.Add(review);
        }
        else
        {
            if (review.IsDeleted) review.Restore();
            review.Rating = dto.Rating;
            review.Comment = comment;
            review.MarkUpdated();
        }

        await _context.SaveChangesAsync(ct);

        var row = new ReviewRow(review.Id, review.CourseId, review.StudentId, review.Rating, review.Comment, review.CreatedAtUtc, review.UpdatedAtUtc);
        return Result<ReviewDto>.Success((await MapAsync(new[] { row }, ct)).Single());
    }

    public async Task<Result> DeleteMyReviewAsync(Guid courseId, CancellationToken ct = default)
    {
        var userId = _currentUser.UserId;
        if (!userId.HasValue)
            return Result.Failure(Error.Unauthorized("İstifadəçi autentifikasiyadan keçməyib."));

        var review = await _context.Reviews.FirstOrDefaultAsync(r => r.CourseId == courseId && r.StudentId == userId.Value, ct);
        if (review == null)
            return Result.Failure(ReviewNotFound());

        review.MarkDeleted();
        await _context.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result> DeleteReviewAsync(Guid courseId, Guid reviewId, CancellationToken ct = default)
    {
        if (!_currentUser.IsInRole(UserRoles.Admin))
            return Result.Failure(Error.Forbidden("Review.Forbidden", "Rəyi yalnız Admin silə bilər."));

        var review = await _context.Reviews.FirstOrDefaultAsync(r => r.Id == reviewId && r.CourseId == courseId, ct);
        if (review == null)
            return Result.Failure(ReviewNotFound());

        review.MarkDeleted();
        await _context.SaveChangesAsync(ct);
        return Result.Success();
    }

    private Task<bool> CourseExistsAsync(Guid courseId, CancellationToken ct)
        => _context.Courses.AsNoTracking().AnyAsync(c => c.Id == courseId, ct);

    private async Task<bool> IsEnrolledAsync(Guid courseId, Guid userId, CancellationToken ct)
    {
        if (await _context.Enrollments.AsNoTracking().AnyAsync(e => e.CourseId == courseId && e.StudentId == userId, ct))
            return true;

        return await _context.CohortEnrollments
            .AsNoTracking()
            .AnyAsync(e => e.StudentId == userId
                && !e.IsDeleted
                && e.Status != CohortEnrollmentStatus.Dropped
                && e.Cohort != null
                && e.Cohort.CourseId == courseId, ct);
    }

    private async Task<IReadOnlyList<ReviewDto>> MapAsync(IReadOnlyCollection<ReviewRow> rows, CancellationToken ct)
    {
        var users = await _userLookup.GetUsersByIdsAsync(rows.Select(r => r.StudentId), ct);
        var currentUserId = _currentUser.UserId;
        return rows.Select(r =>
        {
            users.TryGetValue(r.StudentId, out var user);
            return new ReviewDto(
                r.Id,
                r.CourseId,
                r.StudentId,
                user?.FullName ?? string.Empty,
                user?.AvatarUrl,
                r.Rating,
                r.Comment,
                r.CreatedAtUtc,
                r.UpdatedAtUtc,
                currentUserId.HasValue && currentUserId.Value == r.StudentId);
        }).ToList();
    }

    private static Error CourseNotFound() => Error.NotFound("Course.NotFound", "Kurs tapılmadı.");
    private static Error ReviewNotFound() => Error.NotFound("Review.NotFound", "Rəy tapılmadı.");

    private sealed record ReviewRow(Guid Id, Guid CourseId, Guid StudentId, int Rating, string Comment, DateTime CreatedAtUtc, DateTime? UpdatedAtUtc);
}
