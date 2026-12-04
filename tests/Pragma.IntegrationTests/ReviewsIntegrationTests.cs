using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Reviews;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.IntegrationTests;

public class ReviewsIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string CourseSlug = "csharp-14-net-10-onion-architecture";
    private readonly CustomWebApplicationFactory _factory;

    public ReviewsIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient Client, Guid UserId)> CreateStudentClientAsync()
    {
        var client = _factory.CreateClient();
        var res = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto(
            FirstName: "Rəy",
            LastName: "Tələbə",
            Email: $"review_{Guid.NewGuid():N}@pragma.edu.az",
            Password: $"Rv!{Guid.NewGuid():N}1aA",
            Role: UserRoles.Student));
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = (await res.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (client, auth.User.Id);
    }

    private async Task<Guid> GetCourseIdAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        return await db.Courses.AsNoTracking().Where(c => c.Slug == CourseSlug).Select(c => c.Id).FirstAsync();
    }

    private async Task EnrollAsync(Guid courseId, Guid studentId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        db.Enrollments.Add(new Enrollment { CourseId = courseId, StudentId = studentId });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task ReviewFlow_GuestReads_NonEnrolledForbidden_EnrolledCreatesAndUpdates()
    {
        var courseId = await GetCourseIdAsync();
        var guest = _factory.CreateClient();

        var guestSummary = await guest.GetAsync($"/api/courses/{courseId}/reviews/summary");
        guestSummary.StatusCode.Should().Be(HttpStatusCode.OK);
        (await guestSummary.Content.ReadFromJsonAsync<CourseReviewSummaryDto>())!.CanReview.Should().BeFalse();

        var guestPut = await guest.PutAsJsonAsync($"/api/courses/{courseId}/reviews/my", new UpsertReviewRequestDto(5, "x"));
        guestPut.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var (student, studentId) = await CreateStudentClientAsync();
        var forbidden = await student.PutAsJsonAsync($"/api/courses/{courseId}/reviews/my", new UpsertReviewRequestDto(5, "Yazılmadan rəy"));
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        forbidden.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

        await EnrollAsync(courseId, studentId);

        var invalid = await student.PutAsJsonAsync($"/api/courses/{courseId}/reviews/my", new UpsertReviewRequestDto(7, null));
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var created = await student.PutAsJsonAsync($"/api/courses/{courseId}/reviews/my", new UpsertReviewRequestDto(4, "Faydalı kurs"));
        created.StatusCode.Should().Be(HttpStatusCode.OK);
        var createdDto = (await created.Content.ReadFromJsonAsync<ReviewDto>())!;

        var updated = await student.PutAsJsonAsync($"/api/courses/{courseId}/reviews/my", new UpsertReviewRequestDto(5, "Çox faydalı kurs"));
        var updatedDto = (await updated.Content.ReadFromJsonAsync<ReviewDto>())!;
        updatedDto.Id.Should().Be(createdDto.Id);
        updatedDto.Rating.Should().Be(5);

        var summary = (await student.GetFromJsonAsync<CourseReviewSummaryDto>($"/api/courses/{courseId}/reviews/summary"))!;
        summary.CanReview.Should().BeTrue();
        summary.MyReview!.Rating.Should().Be(5);
        summary.ReviewCount.Should().BeGreaterThan(0);

        var page = (await guest.GetFromJsonAsync<PagedResult<ReviewDto>>($"/api/courses/{courseId}/reviews?page=1&pageSize=100"))!;
        page.Items.Should().Contain(r => r.Id == createdDto.Id && r.Comment == "Çox faydalı kurs" && !r.IsMine);
    }

    [Fact]
    public async Task ModerationDelete_ByStudent_ReturnsForbidden_AndOwnDeleteWorks()
    {
        var courseId = await GetCourseIdAsync();
        var (student, studentId) = await CreateStudentClientAsync();
        await EnrollAsync(courseId, studentId);
        var created = await student.PutAsJsonAsync($"/api/courses/{courseId}/reviews/my", new UpsertReviewRequestDto(3, null));
        var review = (await created.Content.ReadFromJsonAsync<ReviewDto>())!;

        var moderate = await student.DeleteAsync($"/api/courses/{courseId}/reviews/{review.Id}");
        moderate.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var own = await student.DeleteAsync($"/api/courses/{courseId}/reviews/my");
        own.StatusCode.Should().Be(HttpStatusCode.OK);

        var again = await student.DeleteAsync($"/api/courses/{courseId}/reviews/my");
        again.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
