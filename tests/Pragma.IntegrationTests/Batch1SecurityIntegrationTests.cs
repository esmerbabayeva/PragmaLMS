using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Modules;
using Pragma.Domain.Entities;
using Xunit;

namespace Pragma.IntegrationTests;

public class Batch1SecurityIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    public Batch1SecurityIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<string> LoginAsync(string email, string password)
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, password));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = await response.Content.ReadFromJsonAsync<AuthResponseDto>();
        return auth!.AccessToken;
    }

    [Fact]
    public async Task F02_PostCourseModule_DoesNotThrowAmbiguousMatchException()
    {
        var adminToken = await LoginAsync("admin@pragma.edu.az", CustomWebApplicationFactory.TestAdminPassword);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        var course = await db.Courses.FirstAsync(c => !c.IsDeleted);

        var req = new HttpRequestMessage(HttpMethod.Post, $"/api/courses/{course.Id}/modules")
        {
            Content = JsonContent.Create(new CreateModuleDto($"Batch1 Module {Guid.NewGuid():N}", "Desc", 99))
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var res = await _client.SendAsync(req);
        res.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task F07_FinalizeCohortGrades_StudentIsForbidden403()
    {
        var studentToken = await LoginAsync("student@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        var cohort = await db.Cohorts.FirstAsync(c => !c.IsDeleted);

        var req = new HttpRequestMessage(HttpMethod.Post, $"/api/cohorts/{cohort.Id}/finalize");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        var res = await _client.SendAsync(req);
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
