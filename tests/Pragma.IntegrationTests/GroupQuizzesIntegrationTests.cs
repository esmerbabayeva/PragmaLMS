using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Groups;
using Pragma.Application.DTOs.Quizzes;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.IntegrationTests;

public class GroupQuizzesIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public GroupQuizzesIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient Client, Guid UserId)> RegisterUserAsync(string role)
    {
        var client = _factory.CreateClient();
        var reg = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto(
            "Test", role, $"{role.ToLowerInvariant()}_{Guid.NewGuid():N}@pragma.edu.az", $"Pr!{Guid.NewGuid():N}1aA", Role: role));
        reg.StatusCode.Should().Be(HttpStatusCode.OK, await reg.Content.ReadAsStringAsync());
        var auth = (await reg.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        if (role == UserRoles.Instructor)
        {
            var admin = _factory.CreateClient();
            var login = await admin.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto("admin@pragma.edu.az", CustomWebApplicationFactory.TestAdminPassword));
            admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await login.Content.ReadFromJsonAsync<AuthResponseDto>())!.AccessToken);
            (await admin.PostAsync($"/api/admin/users/{auth.User.Id}/approve-instructor", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        return (client, auth.User.Id);
    }

    [Fact]
    public async Task TeacherAssignsQuizToCohort_EnrolledStudentSeesAndSubmits_OtherCohortStudentDoesNot()
    {
        var (teacher, teacherId) = await RegisterUserAsync(UserRoles.Instructor);
        var (studentA, studentAId) = await RegisterUserAsync(UserRoles.Student);
        var (studentB, studentBId) = await RegisterUserAsync(UserRoles.Student);

        Guid cohortAId;
        Guid cohortBId;
        Guid courseId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            var categoryId = await db.Categories.AsNoTracking().Select(c => c.Id).FirstAsync();
            var suffix = Guid.NewGuid().ToString("N")[..8];

            var course = new Course
            {
                Title = $"Quiz Course {suffix}",
                Slug = $"quiz-course-{suffix}",
                CategoryId = categoryId,
                InstructorId = teacherId,
                Status = CourseStatus.Published
            };
            var cohortA = new Cohort { CourseId = course.Id, Name = $"Cohort A {suffix}", TeacherId = teacherId, StartDate = DateTime.UtcNow.AddDays(-2) };
            var cohortB = new Cohort { CourseId = course.Id, Name = $"Cohort B {suffix}", TeacherId = teacherId, StartDate = DateTime.UtcNow.AddDays(-2) };

            db.Courses.Add(course);
            db.Cohorts.AddRange(cohortA, cohortB);
            db.CohortEnrollments.AddRange(
                new CohortEnrollment { CohortId = cohortA.Id, StudentId = studentAId, Status = CohortEnrollmentStatus.Enrolled },
                new CohortEnrollment { CohortId = cohortB.Id, StudentId = studentBId, Status = CohortEnrollmentStatus.Enrolled }
            );
            await db.SaveChangesAsync();

            courseId = course.Id;
            cohortAId = cohortA.Id;
            cohortBId = cohortB.Id;
        }

        // 1. Teacher creates a quiz template
        var tplRes = await teacher.PostAsJsonAsync("/api/quiz-templates", new CreateQuizTemplateDto(
            Title: "Integration Quiz Template",
            Description: "Test",
            DefaultTimeLimitMinutes: 15,
            DefaultPassingScorePercentage: 70,
            DefaultPointsPerQuestion: 10,
            DefaultMaxAttempts: 2,
            CourseId: courseId,
            Questions: new List<TemplateQuestionDto>
            {
                new("Capital of Azerbaijan?", 10, 1, null, new List<TemplateOptionDto>
                {
                    new("Baku", true),
                    new("Ganja", false)
                })
            }));
        tplRes.StatusCode.Should().Be(HttpStatusCode.OK, await tplRes.Content.ReadAsStringAsync());
        var templateId = await tplRes.Content.ReadFromJsonAsync<Guid>();

        // 2. Teacher assigns quiz to Cohort A
        var assignRes = await teacher.PostAsJsonAsync("/api/quiz-assignments", new CreateQuizAssignmentDto(
            TemplateId: templateId,
            CohortId: cohortAId,
            CourseId: null,
            StudentIds: null,
            LessonId: null,
            CustomTitle: "Cohort A Quiz 1",
            CustomDescription: null,
            CustomTimeLimitMinutes: 15,
            PassingScorePercentage: 70,
            PointsPerQuestion: 10,
            MaxAttempts: 2,
            StartDateUtc: DateTime.UtcNow.AddMinutes(-5),
            EndDateUtc: DateTime.UtcNow.AddDays(3)));
        assignRes.StatusCode.Should().Be(HttpStatusCode.OK, await assignRes.Content.ReadAsStringAsync());
        var assignmentId = await assignRes.Content.ReadFromJsonAsync<Guid>();

        // 3. Student A sees it in /api/groups/my and /api/groups/{cohortAId}
        var myGroupsA = await studentA.GetFromJsonAsync<List<GroupCardDto>>("/api/groups/my");
        myGroupsA!.Should().ContainSingle(g => g.CohortId == cohortAId);
        myGroupsA.First(g => g.CohortId == cohortAId).Quizzes!.Should().ContainSingle(q => q.Id == assignmentId && q.Status == "active" && q.CanStart);

        var detailA = await studentA.GetFromJsonAsync<GroupDetailDto>($"/api/groups/{cohortAId}");
        detailA!.Quizzes!.Should().ContainSingle(q => q.Id == assignmentId && q.Title == "Cohort A Quiz 1" && q.Status == "active" && q.CanStart);

        // 4. Student B in Cohort B does NOT see Cohort A's quiz
        var myGroupsB = await studentB.GetFromJsonAsync<List<GroupCardDto>>("/api/groups/my");
        myGroupsB!.Should().ContainSingle(g => g.CohortId == cohortBId);
        myGroupsB.First(g => g.CohortId == cohortBId).Quizzes!.Should().BeEmpty();

        var detailB = await studentB.GetFromJsonAsync<GroupDetailDto>($"/api/groups/{cohortBId}");
        detailB!.Quizzes!.Should().BeEmpty();

        // 5. Student A takes and submits the quiz -> status becomes "submitted"
        var taking = await studentA.GetFromJsonAsync<QuizTakingDto>($"/api/quiz-assignments/{assignmentId}/take");
        var q = taking!.Questions.First();
        var bakuOptionId = q.Options.First(o => o.Text == "Baku").Id;

        var submitRes = await studentA.PostAsJsonAsync($"/api/quiz-assignments/{assignmentId}/submit",
            new SubmitQuizRequestDto(new List<SubmitQuizAnswerDto> { new(q.Id, bakuOptionId, new List<Guid> { bakuOptionId }) }));
        submitRes.StatusCode.Should().Be(HttpStatusCode.OK, await submitRes.Content.ReadAsStringAsync());

        var detailAAfter = await studentA.GetFromJsonAsync<GroupDetailDto>($"/api/groups/{cohortAId}");
        detailAAfter!.Quizzes!.Should().ContainSingle(x => x.Id == assignmentId && x.Status == "submitted" && x.IsPassed);
    }
}
