using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Cohorts;
using Xunit;

namespace Pragma.IntegrationTests;

public class Stage4InfrastructureIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public Stage4InfrastructureIntegrationTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    private async Task<string> LoginAsync(string email, string password)
    {
        var loginResponse = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, password));
        loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokenResult = await loginResponse.Content.ReadFromJsonAsync<TokenResultDto>();
        tokenResult.Should().NotBeNull();
        return tokenResult!.AccessToken;
    }

    [Fact]
    public async Task Student_AttemptingToUpdateFinalDeadline_Returns403Forbidden()
    {
        // 1. Tələbə kimi daxil ol
        var studentToken = await LoginAsync("student@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword);

        // 2. Final layihə müddətini dəyişməyə cəhd et
        var cohortId = Guid.NewGuid();
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/cohorts/{cohortId}/final-deadline")
        {
            Content = JsonContent.Create(new SetCohortFinalDeadlineDto("2026-12-01", "18:00"))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        var response = await _client.SendAsync(request);

        // 3. 403 Forbidden olmalıdır (Yalnız Admin, Teacher, Instructor)
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Teacher_AttemptingToSubmitFinalProject_Returns403Forbidden()
    {
        // 1. Müəllim kimi daxil ol
        var teacherToken = await LoginAsync("teacher@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword);

        // 2. Tələbə kimi final layihə təhvil verməyə cəhd et
        var cohortId = Guid.NewGuid();
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/cohorts/{cohortId}/final-submission")
        {
            Content = JsonContent.Create(new SubmitFinalProjectDto("https://github.com/teacher/repo"))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        var response = await _client.SendAsync(request);

        // 3. 403 Forbidden olmalıdır (Yalnız Student rolu təhvil verə bilər)
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task VerifyRateLimit_InTestingEnvironment_Allows25ConsecutiveRequestsWithout429()
    {
        // Testing mühitində permitLimit = 10,000 təyin edilib.
        // 25 ardıcıl sorğu 429 Too Many Requests verməməlidir.
        for (int i = 0; i < 25; i++)
        {
            var response = await _client.GetAsync($"/api/certificates/verify/TEST-CODE-{i}");
            response.StatusCode.Should().NotBe(HttpStatusCode.TooManyRequests);
        }
    }

    [Fact]
    public async Task ForwardedHeaders_WhenDisabledByDefault_IgnoresSpoofedHeaders()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/categories");
        request.Headers.Add("X-Forwarded-For", "203.0.113.195");
        request.Headers.Add("X-Forwarded-Proto", "https");

        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
