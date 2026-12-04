using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Pragma.Application.Common;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Certificates;
using Pragma.Application.DTOs.Courses;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.IntegrationTests;

public class Stage8IntegrationTests : IClassFixture<CustomWebApplicationFactory>, IClassFixture<AdminMvcWebApplicationFactory>
{
    private readonly HttpClient _apiClient;
    private readonly AdminMvcWebApplicationFactory _adminFactory;
    private readonly HttpClient _adminClient;

    public Stage8IntegrationTests(
        CustomWebApplicationFactory apiFactory,
        AdminMvcWebApplicationFactory adminFactory)
    {
        _apiClient = apiFactory.CreateClient();
        _adminFactory = adminFactory;
        _adminClient = adminFactory.CreateClient();
    }

    [Fact]
    public async Task ApiHealthCheck_ReturnsHealthy_WithDbConnection_Http200()
    {
        var response = await _apiClient.GetAsync("/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var content = await response.Content.ReadAsStringAsync();
        content.Should().Be("Healthy");
        content.Should().NotContain("Server=");
        content.Should().NotContain("Password=");
        content.Should().NotContain("Exception");
    }

    [Fact]
    public async Task AdminHealthCheck_AllowsAnonymous_WhileProtectedAdminPagesRedirectToLogin()
    {
        // 1. /health is anonymously accessible
        var healthResponse = await _adminClient.GetAsync("/health");
        healthResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var healthContent = await healthResponse.Content.ReadAsStringAsync();
        healthContent.Should().Be("Healthy");

        // 2. Protected admin pages redirect unauthenticated requests to /Account/Login
        var noRedirectClient = _adminFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var protectedResponse = await noRedirectClient.GetAsync("/Courses");
        protectedResponse.StatusCode.Should().Be(HttpStatusCode.Redirect);
        protectedResponse.Headers.Location.Should().NotBeNull();
        protectedResponse.Headers.Location!.ToString().Should().Contain("/Account/Login");
    }

    [Fact]
    public async Task SeedData_UsersAndRoles_CoversAllPlannedRolesAndConfigPasswords()
    {
        // 1. Admin login (Admin role)
        var adminLoginRes = await _apiClient.PostAsJsonAsync("/api/auth/login", new LoginRequestDto(
            "admin@pragma.edu.az",
            CustomWebApplicationFactory.TestAdminPassword
        ));
        adminLoginRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var adminData = await adminLoginRes.Content.ReadFromJsonAsync<AuthResponseDto>();
        adminData.Should().NotBeNull();
        adminData!.User.Roles.Should().Contain(UserRoles.Admin);

        // 2. Teacher login (Teacher role)
        var teacherLoginRes = await _apiClient.PostAsJsonAsync("/api/auth/login", new LoginRequestDto(
            "teacher@pragma.edu.az",
            CustomWebApplicationFactory.TestDefaultPassword
        ));
        teacherLoginRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var teacherData = await teacherLoginRes.Content.ReadFromJsonAsync<AuthResponseDto>();
        teacherData.Should().NotBeNull();
        teacherData!.User.Roles.Should().Contain(UserRoles.Teacher);

        // 3. Instructor login (Instructor role)
        var instructorLoginRes = await _apiClient.PostAsJsonAsync("/api/auth/login", new LoginRequestDto(
            "instructor@pragma.edu.az",
            CustomWebApplicationFactory.TestDefaultPassword
        ));
        instructorLoginRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var instructorData = await instructorLoginRes.Content.ReadFromJsonAsync<AuthResponseDto>();
        instructorData.Should().NotBeNull();
        instructorData!.User.Roles.Should().Contain(UserRoles.Instructor);

        // 4. Student login (Student role, Esmer Babayeva - seeded as Pro)
        var studentLoginRes = await _apiClient.PostAsJsonAsync("/api/auth/login", new LoginRequestDto(
            "student@pragma.edu.az",
            CustomWebApplicationFactory.TestDefaultPassword
        ));
        studentLoginRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var studentData = await studentLoginRes.Content.ReadFromJsonAsync<AuthResponseDto>();
        studentData.Should().NotBeNull();
        studentData!.User.Roles.Should().Contain(UserRoles.Student);
        studentData.User.IsPro.Should().BeTrue();

        // 5. Additional students (Leyla and Ali)
        var leylaRes = await _apiClient.PostAsJsonAsync("/api/auth/login", new LoginRequestDto(
            "leyla@pragma.edu.az",
            CustomWebApplicationFactory.TestDefaultPassword
        ));
        leylaRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var aliRes = await _apiClient.PostAsJsonAsync("/api/auth/login", new LoginRequestDto(
            "ali@pragma.edu.az",
            CustomWebApplicationFactory.TestDefaultPassword
        ));
        aliRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // 6. Bad password fails with 401
        var badPassRes = await _apiClient.PostAsJsonAsync("/api/auth/login", new LoginRequestDto(
            "admin@pragma.edu.az",
            "WrongPassword999!"
        ));
        badPassRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SeedData_Courses_HaveBothCohortAndSelfPacedModes()
    {
        var response = await _apiClient.GetAsync("/api/courses?pageSize=50");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var pagedCourses = await response.Content.ReadFromJsonAsync<PagedResult<CourseSummaryDto>>();
        pagedCourses.Should().NotBeNull();
        pagedCourses!.Items.Should().NotBeEmpty();

        pagedCourses.Items.Should().Contain(c => c.DeliveryMode == DeliveryMode.Cohort);
        pagedCourses.Items.Should().Contain(c => c.DeliveryMode == DeliveryMode.SelfPaced);
        pagedCourses.Items.Should().Contain(c => c.IsPro == true);
    }

    [Fact]
    public async Task SeedData_CertificateVerification_WorksSuccessfully()
    {
        const string certCode = "PRAGMA-2026-CSHR-7X9B1";
        var response = await _apiClient.GetAsync($"/api/certificates/verify/{certCode}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var cert = await response.Content.ReadFromJsonAsync<CertificateVerificationDto>();
        cert.Should().NotBeNull();
        cert!.CertificateCode.Should().Be(certCode);
        cert.StudentFullName.Should().Be("Əsmər Babayeva");
        cert.IsValid.Should().BeTrue();
    }
}
