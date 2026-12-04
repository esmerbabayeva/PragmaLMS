using Microsoft.EntityFrameworkCore;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Reviews;
using Pragma.Application.Services;
using Pragma.Application.Validators.Reviews;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class ReviewServiceTests
{
    private static AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static ReviewService CreateService(AppDbContext context, Guid? userId, bool isAdmin = false)
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.Setup(u => u.UserId).Returns(userId);
        currentUser.Setup(u => u.IsInRole(UserRoles.Admin)).Returns(isAdmin);

        var lookup = new Mock<IUserLookupService>();
        lookup.Setup(l => l.GetUsersByIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync((IEnumerable<Guid> ids, CancellationToken _) =>
                  ids.Distinct().ToDictionary(id => id, id => new UserBasicInfoDto(id, "Test Tələbə", "t@test.az")));

        return new ReviewService(context, currentUser.Object, lookup.Object, new UpsertReviewRequestValidator());
    }

    private static async Task<Course> SeedCourseAsync(AppDbContext context)
    {
        var course = new Course { Title = "Test kurs", Slug = "test-kurs-" + Guid.NewGuid().ToString("N")[..6], InstructorId = Guid.NewGuid() };
        context.Courses.Add(course);
        await context.SaveChangesAsync();
        return course;
    }

    private static async Task EnrollAsync(AppDbContext context, Guid courseId, Guid studentId)
    {
        context.Enrollments.Add(new Enrollment { CourseId = courseId, StudentId = studentId });
        await context.SaveChangesAsync();
    }

    [Fact]
    public async Task UpsertMyReview_WhenNotEnrolled_ReturnsForbidden()
    {
        await using var context = CreateContext();
        var course = await SeedCourseAsync(context);
        var service = CreateService(context, Guid.NewGuid());

        var result = await service.UpsertMyReviewAsync(course.Id, new UpsertReviewRequestDto(5, "Əla"));

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
        Assert.Equal("Review.NotEnrolled", result.Error.Code);
        Assert.Empty(context.Reviews);
    }

    [Fact]
    public async Task UpsertMyReview_WhenEnrolled_CreatesThenUpdatesSingleReview()
    {
        await using var context = CreateContext();
        var course = await SeedCourseAsync(context);
        var studentId = Guid.NewGuid();
        await EnrollAsync(context, course.Id, studentId);
        var service = CreateService(context, studentId);

        var created = await service.UpsertMyReviewAsync(course.Id, new UpsertReviewRequestDto(3, "  Orta  "));
        var updated = await service.UpsertMyReviewAsync(course.Id, new UpsertReviewRequestDto(5, "İndi əla"));

        Assert.True(created.IsSuccess);
        Assert.Equal("Orta", created.Value.Comment);
        Assert.True(updated.IsSuccess);
        Assert.Equal(created.Value.Id, updated.Value.Id);
        Assert.True(updated.Value.IsMine);
        var stored = Assert.Single(context.Reviews);
        Assert.Equal(5, stored.Rating);
    }

    [Fact]
    public async Task UpsertMyReview_ActiveCohortStudent_IsAllowed_DroppedStudent_IsForbidden()
    {
        await using var context = CreateContext();
        var course = await SeedCourseAsync(context);
        var cohort = new Cohort { Name = "C-1", CourseId = course.Id, TeacherId = Guid.NewGuid() };
        context.Cohorts.Add(cohort);
        var activeId = Guid.NewGuid();
        var droppedId = Guid.NewGuid();
        context.CohortEnrollments.AddRange(
            new CohortEnrollment { CohortId = cohort.Id, StudentId = activeId, Status = CohortEnrollmentStatus.Enrolled },
            new CohortEnrollment { CohortId = cohort.Id, StudentId = droppedId, Status = CohortEnrollmentStatus.Dropped });
        await context.SaveChangesAsync();

        var active = await CreateService(context, activeId).UpsertMyReviewAsync(course.Id, new UpsertReviewRequestDto(4, null));
        var dropped = await CreateService(context, droppedId).UpsertMyReviewAsync(course.Id, new UpsertReviewRequestDto(4, null));

        Assert.True(active.IsSuccess);
        Assert.False(dropped.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, dropped.Error.Type);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public async Task UpsertMyReview_RatingOutOfRange_ReturnsValidationError(int rating)
    {
        await using var context = CreateContext();
        var course = await SeedCourseAsync(context);
        var studentId = Guid.NewGuid();
        await EnrollAsync(context, course.Id, studentId);

        var result = await CreateService(context, studentId).UpsertMyReviewAsync(course.Id, new UpsertReviewRequestDto(rating, "x"));

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorType.Validation, result.Error.Type);
    }

    [Fact]
    public void Validator_CommentLongerThanLimit_IsInvalid()
    {
        var validator = new UpsertReviewRequestValidator();
        var result = validator.Validate(new UpsertReviewRequestDto(5, new string('a', UpsertReviewRequestValidator.MaxCommentLength + 1)));
        Assert.False(result.IsValid);
    }

    [Fact]
    public async Task GetSummary_ComputesRoundedAverageAndDistribution_AndZeroWhenEmpty()
    {
        await using var context = CreateContext();
        var course = await SeedCourseAsync(context);
        var empty = await CreateService(context, null).GetSummaryAsync(course.Id);

        context.Reviews.AddRange(
            new Review { CourseId = course.Id, StudentId = Guid.NewGuid(), Rating = 5 },
            new Review { CourseId = course.Id, StudentId = Guid.NewGuid(), Rating = 4 },
            new Review { CourseId = course.Id, StudentId = Guid.NewGuid(), Rating = 4 });
        await context.SaveChangesAsync();
        var summary = await CreateService(context, null).GetSummaryAsync(course.Id);

        Assert.Equal(0.0, empty.Value.AverageRating);
        Assert.Equal(0, empty.Value.ReviewCount);
        Assert.Equal(4.3, summary.Value.AverageRating);
        Assert.Equal(3, summary.Value.ReviewCount);
        Assert.Equal(2, summary.Value.Distribution[4]);
        Assert.False(summary.Value.CanReview);
    }

    [Fact]
    public async Task DeleteMyReview_ThenUpsert_RestoresSameRow()
    {
        await using var context = CreateContext();
        var course = await SeedCourseAsync(context);
        var studentId = Guid.NewGuid();
        await EnrollAsync(context, course.Id, studentId);
        var service = CreateService(context, studentId);
        var first = await service.UpsertMyReviewAsync(course.Id, new UpsertReviewRequestDto(2, "a"));

        var deleted = await service.DeleteMyReviewAsync(course.Id);
        var afterDelete = await service.GetSummaryAsync(course.Id);
        var again = await service.UpsertMyReviewAsync(course.Id, new UpsertReviewRequestDto(4, "b"));

        Assert.True(deleted.IsSuccess);
        Assert.Equal(0, afterDelete.Value.ReviewCount);
        Assert.Null(afterDelete.Value.MyReview);
        Assert.True(again.IsSuccess);
        Assert.Equal(first.Value.Id, again.Value.Id);
        Assert.Single(context.Reviews.IgnoreQueryFilters());
    }

    [Fact]
    public async Task DeleteReview_OnlyAdminCanModerate()
    {
        await using var context = CreateContext();
        var course = await SeedCourseAsync(context);
        var review = new Review { CourseId = course.Id, StudentId = Guid.NewGuid(), Rating = 1, Comment = "spam" };
        context.Reviews.Add(review);
        await context.SaveChangesAsync();

        var asStudent = await CreateService(context, Guid.NewGuid()).DeleteReviewAsync(course.Id, review.Id);
        var asAdmin = await CreateService(context, Guid.NewGuid(), isAdmin: true).DeleteReviewAsync(course.Id, review.Id);

        Assert.Equal(ErrorType.Forbidden, asStudent.Error.Type);
        Assert.True(asAdmin.IsSuccess);
        Assert.Empty(context.Reviews);
    }

    [Fact]
    public async Task GetCourseReviews_UnknownCourse_ReturnsNotFound_AndClampsPageSize()
    {
        await using var context = CreateContext();
        var course = await SeedCourseAsync(context);
        var service = CreateService(context, null);

        var missing = await service.GetCourseReviewsAsync(Guid.NewGuid(), 1, 10);
        var page = await service.GetCourseReviewsAsync(course.Id, 0, 1000);

        Assert.Equal(ErrorType.NotFound, missing.Error.Type);
        Assert.True(page.IsSuccess);
        Assert.Equal(100, page.Value.PageSize);
        Assert.Equal(1, page.Value.PageNumber);
    }
}
