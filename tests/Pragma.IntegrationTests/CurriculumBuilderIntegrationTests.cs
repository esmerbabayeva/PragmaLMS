using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Courses;
using Pragma.Application.DTOs.Lessons;
using Pragma.Application.DTOs.Modules;
using Pragma.Application.DTOs.Quizzes;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Xunit;

namespace Pragma.IntegrationTests;

public class CurriculumBuilderIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string InstructorEmail = "instructor@pragma.edu.az";
    private readonly CustomWebApplicationFactory _factory;

    public CurriculumBuilderIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<HttpClient> InstructorClientAsync()
    {
        var client = _factory.CreateClient();
        var res = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(InstructorEmail, CustomWebApplicationFactory.TestDefaultPassword));
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var token = (await res.Content.ReadFromJsonAsync<AuthResponseDto>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task<(Guid CourseId, Guid[] ModuleIds, Guid[] LessonIds)> SeedCourseAsync(bool ownedByInstructor)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        var instructor = await users.FindByEmailAsync(InstructorEmail);
        var categoryId = await db.Categories.AsNoTracking().Select(c => c.Id).FirstAsync();

        var course = new Course
        {
            Title = "Kurrikulum testi",
            Slug = "curr-test-" + Guid.NewGuid().ToString("N")[..8],
            CategoryId = categoryId,
            InstructorId = ownedByInstructor ? instructor!.Id : Guid.NewGuid()
        };
        var m1 = new Module { Title = "A", OrderIndex = 1, Course = course };
        var m2 = new Module { Title = "B", OrderIndex = 2, Course = course };
        var l1 = new Lesson { Title = "L1", OrderIndex = 1, Module = m1, Type = LessonType.Markdown, Content = "x" };
        var l2 = new Lesson { Title = "L2", OrderIndex = 2, Module = m1, Type = LessonType.Markdown, Content = "y" };
        db.Courses.Add(course);
        db.Modules.AddRange(m1, m2);
        db.Lessons.AddRange(l1, l2);
        await db.SaveChangesAsync();
        return (course.Id, new[] { m1.Id, m2.Id }, new[] { l1.Id, l2.Id });
    }

    private async Task<(int M1, int M2, int L1, int L2)> ReadOrderAsync(Guid[] modules, Guid[] lessons)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        var m = await db.Modules.AsNoTracking().Where(x => modules.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.OrderIndex);
        var l = await db.Lessons.AsNoTracking().Where(x => lessons.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.OrderIndex);
        return (m[modules[0]], m[modules[1]], l[lessons[0]], l[lessons[1]]);
    }

    [Fact]
    public async Task Owner_ReordersModulesAndLessons_OrderIsPersisted()
    {
        var (courseId, modules, lessons) = await SeedCourseAsync(ownedByInstructor: true);
        var client = await InstructorClientAsync();

        var moduleRes = await client.PutAsJsonAsync($"/api/courses/{courseId}/modules/reorder",
            new ReorderItemsRequestDto(new[] { new ReorderItemDto(modules[1], 1), new ReorderItemDto(modules[0], 2) }));
        var lessonRes = await client.PutAsJsonAsync($"/api/modules/{modules[0]}/lessons/reorder",
            new ReorderItemsRequestDto(new[] { new ReorderItemDto(lessons[1], 1), new ReorderItemDto(lessons[0], 2) }));

        moduleRes.StatusCode.Should().Be(HttpStatusCode.OK);
        lessonRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var order = await ReadOrderAsync(modules, lessons);
        order.Should().Be((2, 1, 2, 1));

        var detailRes = await client.GetAsync($"/api/courses/{courseId}");
        detailRes.StatusCode.Should().Be(HttpStatusCode.OK, await detailRes.Content.ReadAsStringAsync());
        var detail = (await detailRes.Content.ReadFromJsonAsync<CourseDetailDto>())!;
        detail.Modules.Select(x => x.Id).Should().ContainInOrder(modules[1], modules[0]);
    }

    [Fact]
    public async Task NonOwnerInstructor_CannotReorder_AndStudentIsForbiddenByPolicy()
    {
        var (courseId, modules, lessons) = await SeedCourseAsync(ownedByInstructor: false);
        var instructor = await InstructorClientAsync();

        var moduleRes = await instructor.PutAsJsonAsync($"/api/courses/{courseId}/modules/reorder",
            new ReorderItemsRequestDto(new[] { new ReorderItemDto(modules[1], 1), new ReorderItemDto(modules[0], 2) }));
        var lessonRes = await instructor.PutAsJsonAsync($"/api/modules/{modules[0]}/lessons/reorder",
            new ReorderItemsRequestDto(new[] { new ReorderItemDto(lessons[1], 1) }));

        var student = _factory.CreateClient();
        var reg = await student.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto("Kur", "Tələbə", $"curr_{Guid.NewGuid():N}@pragma.edu.az", $"Cu!{Guid.NewGuid():N}1aA", Role: UserRoles.Student));
        student.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await reg.Content.ReadFromJsonAsync<AuthResponseDto>())!.AccessToken);
        var studentRes = await student.PutAsJsonAsync($"/api/courses/{courseId}/modules/reorder",
            new ReorderItemsRequestDto(new[] { new ReorderItemDto(modules[1], 1) }));

        moduleRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        lessonRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        studentRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ReadOrderAsync(modules, lessons)).Should().Be((1, 2, 1, 2));
    }

    [Fact]
    public async Task Owner_CreatesUpdatesAndDeletesModuleAndLesson_ThroughPortalEndpoints()
    {
        var (courseId, _, _) = await SeedCourseAsync(ownedByInstructor: true);
        var client = await InstructorClientAsync();

        var moduleRes = await client.PostAsJsonAsync($"/api/courses/{courseId}/modules", new CreateModuleDto("Yeni modul", null, 3));
        moduleRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var moduleId = await moduleRes.Content.ReadFromJsonAsync<Guid>();

        var lessonRes = await client.PostAsJsonAsync($"/api/courses/{courseId}/modules/{moduleId}/lessons",
            new CreateLessonDto("Mətn dərsi", 1, LessonType.Markdown, "İzah", null, 600, false));
        lessonRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var lessonId = await lessonRes.Content.ReadFromJsonAsync<Guid>();

        var update = await client.PutAsJsonAsync($"/api/courses/{courseId}/modules/{moduleId}/lessons/{lessonId}",
            new UpdateLessonDto("Video dərsi", 1, LessonType.Video, "Əlavə izah", "https://www.youtube.com/watch?v=2yJgwwDcgV8", 900, true));
        update.StatusCode.Should().Be(HttpStatusCode.OK);

        var lesson = (await client.GetFromJsonAsync<LessonDetailDto>($"/api/lessons/{lessonId}"))!;
        lesson.Title.Should().Be("Video dərsi");
        lesson.VideoUrl.Should().Contain("2yJgwwDcgV8");

        (await client.DeleteAsync($"/api/courses/{courseId}/modules/{moduleId}/lessons/{lessonId}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.DeleteAsync($"/api/courses/{courseId}/modules/{moduleId}")).StatusCode.Should().Be(HttpStatusCode.OK);

        var detail = (await client.GetFromJsonAsync<CourseDetailDto>($"/api/courses/{courseId}"))!;
        detail.Modules.Should().NotContain(m => m.Id == moduleId);
    }
[Fact]
    public async Task Owner_AttachesQuizToLesson_AndDeletesIt_NonOwnerIsForbidden()
    {
        var (_, _, lessons) = await SeedCourseAsync(ownedByInstructor: true);
        var (_, _, foreignLessons) = await SeedCourseAsync(ownedByInstructor: false);
        var client = await InstructorClientAsync();
        var quiz = new CreateQuizDto("Bölmə testi", null, 60, 15, 3, new[]
        {
            new CreateQuestionDto("2 + 2 = ?", 10, 1, null, new[] { new CreateAnswerOptionDto("4", true), new CreateAnswerOptionDto("5", false) })
        });

        var created = await client.PostAsJsonAsync($"/api/lessons/{lessons[1]}/quiz", quiz);
        var foreign = await client.PostAsJsonAsync($"/api/lessons/{foreignLessons[1]}/quiz", quiz);

        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
        foreign.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var quizId = await created.Content.ReadFromJsonAsync<Guid>();
        (await client.DeleteAsync($"/api/quizzes/{quizId}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
