using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Certificates;
using Pragma.Application.DTOs.Cohorts;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.IntegrationTests;

/// <summary>
/// Mərhələ 9: Scalar OpenAPI, Demo Hesablar və Müdafiə Ssenarilərinin İnteqrasiya Testləri.
/// </summary>
public class Stage9ScalarDocsAndDefenseIntegrationTests : IClassFixture<CustomWebApplicationFactory>, IClassFixture<ProductionWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly HttpClient _prodClient;

    public Stage9ScalarDocsAndDefenseIntegrationTests(
        CustomWebApplicationFactory factory,
        ProductionWebApplicationFactory prodFactory)
    {
        _client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        _prodClient = prodFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
    }

    [Fact]
    public async Task OpenApi_InTestingEnvironment_Returns200Ok_WithValidOpenApiSpec()
    {
        var response = await _client.GetAsync("/openapi/v1.json");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.Should().Contain("json");

        var content = await response.Content.ReadAsStringAsync();
        content.Should().NotBeNullOrWhiteSpace();

        using var jsonDoc = JsonDocument.Parse(content);
        var root = jsonDoc.RootElement;

        // OpenAPI spec elementlərinin mövcudluğu
        root.TryGetProperty("openapi", out var openapiVer).Should().BeTrue();
        root.TryGetProperty("info", out var infoProp).Should().BeTrue();
        infoProp.GetProperty("title").GetString().Should().Contain("Pragma LMS");

        // Yolların (Paths) siyahısının mövcudluğu
        root.TryGetProperty("paths", out var pathsProp).Should().BeTrue();
        pathsProp.EnumerateObject().Any().Should().BeTrue("Ən azı 1 API endpoint sənədləşdirilməlidir.");

        // Bearer təhlükəsizlik sxeminin mövcudluğu
        root.TryGetProperty("components", out var componentsProp).Should().BeTrue();
        componentsProp.TryGetProperty("securitySchemes", out var securityProp).Should().BeTrue();
        securityProp.TryGetProperty("Bearer", out var bearerProp).Should().BeTrue();
        bearerProp.GetProperty("scheme").GetString().Should().Be("bearer");

        // docs/openapi-v1.json faylının ixracı
        var solutionDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var docsDir = Path.Combine(solutionDir, "docs");
        if (!Directory.Exists(docsDir)) Directory.CreateDirectory(docsDir);
        var openApiFilePath = Path.Combine(docsDir, "openapi-v1.json");
        await File.WriteAllTextAsync(openApiFilePath, content);
    }

    [Fact]
    public async Task Scalar_InTestingEnvironment_RedirectsToScalarV1()
    {
        var response = await _client.GetAsync("/scalar");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location.Should().NotBeNull();
        response.Headers.Location!.ToString().Should().Be("/scalar/v1");
    }

    [Fact]
    public async Task Docs_InTestingEnvironment_RedirectsToScalarV1()
    {
        var response = await _client.GetAsync("/docs");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location.Should().NotBeNull();
        response.Headers.Location!.ToString().Should().Be("/scalar/v1");
    }

    [Theory]
    [InlineData("admin@pragma.edu.az", true, UserRoles.Admin)]
    [InlineData("teacher@pragma.edu.az", false, UserRoles.Teacher)]
    [InlineData("instructor@pragma.edu.az", false, UserRoles.Instructor)]
    [InlineData("student@pragma.edu.az", false, UserRoles.Student)]
    [InlineData("leyla@pragma.edu.az", false, UserRoles.Student)]
    [InlineData("ali@pragma.edu.az", false, UserRoles.Student)]
    public async Task DemoAccounts_AllSixAccounts_CanLogin_AndHaveExpectedRoles(string email, bool isAdmin, string expectedRole)
    {
        var password = isAdmin ? CustomWebApplicationFactory.TestAdminPassword : CustomWebApplicationFactory.TestDefaultPassword;
        var loginDto = new LoginRequestDto(email, password);

        var response = await _client.PostAsJsonAsync("/api/auth/login", loginDto);
        response.StatusCode.Should().Be(HttpStatusCode.OK, $"Demo hesab {email} uğurla daxil olmalıdır.");

        var authResult = await response.Content.ReadFromJsonAsync<AuthResponseDto>();
        authResult.Should().NotBeNull();
        authResult!.AccessToken.Should().NotBeNullOrWhiteSpace();
        authResult.User.Email.Should().Be(email);
        authResult.User.Roles.Should().Contain(expectedRole);

        if (email == "student@pragma.edu.az")
        {
            authResult.User.IsPro.Should().BeTrue("student@pragma.edu.az Pro statusuna malik olmalıdır.");
        }
    }

    [Fact]
    public async Task DemoData_Cohort_CS2026Final_Exists_AndHasFinishedStatus()
    {
        // 1. Admin girişi
        var adminToken = await GetAccessTokenAsync("admin@pragma.edu.az", CustomWebApplicationFactory.TestAdminPassword);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // 2. Kohortların siyahısı
        var response = await _client.GetAsync("/api/cohorts");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var pagedResult = await response.Content.ReadFromJsonAsync<PagedResult<CohortSummaryDto>>();
        pagedResult.Should().NotBeNull();

        var csFinal = pagedResult!.Items.FirstOrDefault(c => c.Name == "CS-2026-FINAL");
        csFinal.Should().NotBeNull("CS-2026-FINAL kohortu bazada mövcud olmalıdır.");
        csFinal!.Status.Should().Be(CohortStatus.Finished, "CS-2026-FINAL kohortu Finished statusunda olmalıdır.");
    }

    [Fact]
    public async Task DemoData_CS2026Final_GradesAndAttendance_MatchDefenseScenarios()
    {
        // 1. Teacher girişi
        var teacherToken = await GetAccessTokenAsync("teacher@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        // 2. Kohort tapılır
        var cohortsResponse = await _client.GetAsync("/api/cohorts");
        var pagedResult = await cohortsResponse.Content.ReadFromJsonAsync<PagedResult<CohortSummaryDto>>();
        var csFinal = pagedResult!.Items.First(c => c.Name == "CS-2026-FINAL");

        // 3. Qiymətlər çəkilir
        var gradesResponse = await _client.GetAsync($"/api/cohorts/{csFinal.Id}/grades");
        gradesResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var gradesResult = await gradesResponse.Content.ReadFromJsonAsync<List<StudentAcademicGradeSummary>>();
        gradesResult.Should().NotBeNull();
        var students = gradesResult!;

        // (a) Əsmər (student@pragma.edu.az): Bal >= 70.0 (93.5), Diplom statusu
        var esmer = students.FirstOrDefault(s => s.StudentEmail == "student@pragma.edu.az");
        esmer.Should().NotBeNull("Əsmər CS-2026-FINAL kohortunda olmalıdır.");
        esmer!.OfficialScore.Should().BeGreaterThanOrEqualTo(70.0m);
        esmer.OfficialScore.Should().Be(93.5m);

        // (b) Leyla (leyla@pragma.edu.az): Bal < 70.0 (61.5), İştirak statusu
        var leyla = students.FirstOrDefault(s => s.StudentEmail == "leyla@pragma.edu.az");
        leyla.Should().NotBeNull("Leyla CS-2026-FINAL kohortunda olmalıdır.");
        leyla!.OfficialScore.Should().BeLessThan(70.0m);
        leyla.OfficialScore.Should().Be(61.5m);

        // (c) Əli (ali@pragma.edu.az): Davamiyyət limitini aşıb Dropped statusu
        var ali = students.FirstOrDefault(s => s.StudentEmail == "ali@pragma.edu.az");
        ali.Should().NotBeNull("Əli CS-2026-FINAL kohortunda olmalıdır.");
        ali!.Status.Should().Be(CohortEnrollmentStatus.Dropped, "Əli davamiyyət limitini aşdığı üçün Dropped olmalıdır.");
    }

    [Fact]
    public async Task DemoData_Certificates_DiplomaAndAttendance_AreVerifiedCorrectly()
    {
        // 1. Diplom sertifikatı yoxlanışı
        var diplomaResponse = await _client.GetAsync("/api/certificates/verify/PRAGMA-DIPLOMA-2026");
        diplomaResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var diplomaResult = await diplomaResponse.Content.ReadFromJsonAsync<CertificateVerificationDto>();
        diplomaResult.Should().NotBeNull();
        diplomaResult!.Type.Should().Be(CertificateType.Diploma);
        diplomaResult.StudentFullName.Should().Be("Əsmər Babayeva");

        // 2. İştirak sertifikatı yoxlanışı
        var attendResponse = await _client.GetAsync("/api/certificates/verify/PRAGMA-ATTEND-2026");
        attendResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var attendResult = await attendResponse.Content.ReadFromJsonAsync<CertificateVerificationDto>();
        attendResult.Should().NotBeNull();
        attendResult!.Type.Should().Be(CertificateType.Attendance);
        attendResult.StudentFullName.Should().Be("Leyla Qasımova");
    }

    [Fact]
    public async Task PublicCertificateVerifyRoute_RedirectsToPortalVerifyPage()
    {
        var testCode = "PRAGMA-DIPLOMA-2026";
        var response = await _client.GetAsync($"/verify/{testCode}");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location.Should().NotBeNull();
        response.Headers.Location!.ToString().Should().Contain($"/portal/verify.html?code={testCode}");
    }

    [Fact]
    public async Task ProductionEnvironment_DoesNotSeedDemoAccounts_LoginFails()
    {
        // P0-3: Production mühitində demo hesabların mövcud OLMAMASI yoxlanılır
        var loginDto = new LoginRequestDto("student@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword);

        var response = await _prodClient.PostAsJsonAsync("/api/auth/login", loginDto);

        // Production-da demo hesab yaradılmadığı üçün daxilolma rədd edilməlidir (401 Unauthorized ProblemDetails)
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var content = await response.Content.ReadAsStringAsync();
        content.Should().Contain("Auth.InvalidCredentials");
    }

    private async Task<string> GetAccessTokenAsync(string email, string password)
    {
        var loginDto = new LoginRequestDto(email, password);
        var response = await _client.PostAsJsonAsync("/api/auth/login", loginDto);
        response.EnsureSuccessStatusCode();

        var authResult = await response.Content.ReadFromJsonAsync<AuthResponseDto>();
        return authResult!.AccessToken;
    }
}
