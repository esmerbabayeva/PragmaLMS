extern alias AdminApp;

using System.Net;
using System.Runtime.CompilerServices;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Template;
using Microsoft.Extensions.DependencyInjection;
using AdminApp::Pragma.Admin.Services;
using Pragma.Application.DTOs.Admin;
using Pragma.Application.DTOs.Announcements;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Categories;
using Pragma.Application.DTOs.Cohorts;
using Pragma.Application.DTOs.Courses;
using Pragma.Application.DTOs.Lessons;
using Pragma.Application.DTOs.Modules;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.IntegrationTests;

public class AdminApiClientRouteParityTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public AdminApiClientRouteParityTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private static T Dummy<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

    [Fact]
    public async Task AllPragmaApiClientMethods_MatchRegisteredApiEndpoints_InEndpointDataSource()
    {
        var recordedRequests = new List<(HttpMethod Method, string AbsolutePath)>();
        var handler = new RecordingHandler(req =>
        {
            recordedRequests.Add((req.Method, req.RequestUri!.AbsolutePath));
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://localhost:5298/api/")
        };
        var client = new PragmaApiClient(httpClient, new HttpContextAccessor());

        var id = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        var id3 = Guid.NewGuid();

        await client.LoginAsync("a@b.c", "pw");
        await client.GetSystemStatisticsAsync();
        await client.DownloadSystemReportExcelAsync();
        await client.GetCoursesAsync("test", 1, 20);
        await client.GetCourseByIdAsync(id);
        await client.CreateCourseAsync(Dummy<CreateCourseDto>());
        await client.UpdateCourseAsync(id, Dummy<UpdateCourseDto>());
        await client.DeleteCourseAsync(id);
        await client.PublishCourseAsync(id);
        await client.UnpublishCourseAsync(id);
        await client.CreateModuleAsync(id, Dummy<CreateModuleDto>());
        await client.UpdateModuleAsync(id, id2, Dummy<UpdateModuleDto>());
        await client.DeleteModuleAsync(id, id2);
        await client.CreateLessonAsync(id, id2, Dummy<CreateLessonDto>());
        await client.UpdateLessonAsync(id, id2, id3, Dummy<UpdateLessonDto>());
        await client.DeleteLessonAsync(id, id2, id3);
        await client.GetCategoriesAsync();
        await client.CreateCategoryAsync(Dummy<CreateCategoryDto>());
        await client.UpdateCategoryAsync(id, Dummy<CreateCategoryDto>());
        await client.DeleteCategoryAsync(id);
        await client.GetCohortsAsync(id, id2, CohortStatus.Active, 1, 20);
        await client.GetCohortByIdAsync(id);
        await client.CreateCohortAsync(Dummy<CreateCohortDto>());
        await client.UpdateCohortAsync(id, Dummy<UpdateCohortDto>());
        await client.DeleteCohortAsync(id);
        await client.EnrollStudentInCohortAsync(id, id2);
        await client.ReinstateStudentInCohortAsync(id, id2, "reason");
        await client.AdjustAttendanceAsync(id, id2, DateOnly.FromDateTime(DateTime.UtcNow), AttendanceStatus.Present);
        await client.GetCohortEligibilityAsync(id);
        await client.IssueCohortCertificatesAsync(id);
        await client.FinalizeCohortAsync(id);
        await client.GetCohortStudentsAsync(id);
        await client.AdjustGradeAsync(Dummy<AdjustGradeDto>());
        await client.GetCertificatesAsync("q", false, 1, 20);
        await client.RevokeCertificateAsync("CODE-1", "reason");
        await client.GetUsersAsync("q", "Student", 1, 20);
        await client.GetUserByIdAsync(id);
        await client.CreateStaffUserAsync(Dummy<CreateStaffUserDto>());
        await client.GrantUserProAsync(id, 3);
        await client.RevokeUserProAsync(id);
        await client.CreateUserAsync(Dummy<CreateAdminUserDto>());
        await client.UpdateUserAsync(id, Dummy<UpdateAdminUserDto>());
        await client.DeleteUserAsync(id);
        await client.ToggleUserLockAsync(id);
        await client.ResetUserPasswordAsync(id, "pw");
        await client.AssignUserRolesAsync(id, ["Student"]);
        await client.GetAuditLogsAsync(1, 20, "Login", DateTime.UtcNow.AddDays(-1), DateTime.UtcNow, "admin@pragma.edu.az");
        await client.GetAnnouncementsAsync(id, 1, 20);
        await client.CreateAnnouncementAsync(Dummy<CreateAnnouncementDto>());
        await client.DeleteAnnouncementAsync(id);
        await client.GetGradebookAsync(id);
        await client.DownloadGradebookExcelAsync(id);
        await client.GetLeaderboardAsync(10);
        await client.GetMyProfileAsync();
        await client.UpdateMyProfileAsync(new AdminUpdateProfileRequest("Test", "Admin", null, null));
        await client.ChangeMyPasswordAsync(new AdminChangePasswordRequest("OldPass1!", "NewPass2!", "NewPass2!"));
        using (var avatarStream = new MemoryStream([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            await client.UploadMyAvatarAsync(avatarStream, "avatar.png", "image/png");
        }
        await client.DeleteMyAvatarAsync();

        recordedRequests.Count.Should().Be(58);

        using var scope = _factory.Services.CreateScope();
        var endpointSource = scope.ServiceProvider.GetRequiredService<EndpointDataSource>();
        var routeEndpoints = endpointSource.Endpoints.OfType<RouteEndpoint>().ToList();

        foreach (var (method, path) in recordedRequests)
        {
            var matched = routeEndpoints.Any(ep =>
            {
                var methodsMeta = ep.Metadata.GetMetadata<HttpMethodMetadata>();
                if (methodsMeta != null && !methodsMeta.HttpMethods.Contains(method.Method, StringComparer.OrdinalIgnoreCase))
                    return false;

                var rawPattern = ep.RoutePattern.RawText;
                if (string.IsNullOrWhiteSpace(rawPattern)) return false;

                var template = TemplateParser.Parse(rawPattern.TrimStart('/'));
                var matcher = new TemplateMatcher(template, new RouteValueDictionary());
                return matcher.TryMatch(new PathString(path), new RouteValueDictionary());
            });

            matched.Should().BeTrue($"PragmaApiClient sorğusu ({method.Method} {path}) API-də qeydiyyatlı endpoint-ə uyğun gəlməlidir.");
        }
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _fn;
        public RecordingHandler(Func<HttpRequestMessage, HttpResponseMessage> fn) => _fn = fn;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(_fn(request));
    }
}
