using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Student;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.IntegrationTests;

public class StudentCourseGradesIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public StudentCourseGradesIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task MyCourseGrades_EnrolledStudent_GetsCourseWithQuizzesAndProgress_TeacherIsForbidden()
    {
        var student = _factory.CreateClient();
        var reg = await student.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto(
            "Jurnal", "Tələbə", $"grades_{Guid.NewGuid():N}@pragma.edu.az", $"Gr!{Guid.NewGuid():N}1aA", Role: UserRoles.Student));
        var auth = (await reg.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        student.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        var empty = await student.GetFromJsonAsync<List<StudentCourseGradeDto>>("/api/student/my-grades/courses");
        empty.Should().BeEmpty();

        Guid courseId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            courseId = await db.Courses.AsNoTracking().Where(c => c.Slug == "csharp-14-net-10-onion-architecture").Select(c => c.Id).FirstAsync();
            db.Enrollments.Add(new Enrollment { CourseId = courseId, StudentId = auth.User.Id });
            await db.SaveChangesAsync();
        }

        var res = await student.GetAsync("/api/student/my-grades/courses");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var grades = (await res.Content.ReadFromJsonAsync<List<StudentCourseGradeDto>>())!;
        var course = grades.Should().ContainSingle(g => g.CourseId == courseId).Subject;
        course.ProgressPercentage.Should().Be(0);
        course.TotalLessons.Should().BeGreaterThan(0);
        course.TotalQuizzes.Should().BeGreaterThan(0);
        course.Quizzes.Should().OnlyContain(q => q.AttemptCount == 0 && q.BestScorePercentage == null);

        var teacher = _factory.CreateClient();
        var login = await teacher.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto("teacher@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword));
        teacher.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await login.Content.ReadFromJsonAsync<AuthResponseDto>())!.AccessToken);
        (await teacher.GetAsync("/api/student/my-grades/courses")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
