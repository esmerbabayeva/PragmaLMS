using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Pragma.Application.DTOs.Auth;
using Xunit;

namespace Pragma.IntegrationTests;

public class AuthorizationProblemDetailsTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public AuthorizationProblemDetailsTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private static async Task<JsonElement> ReadProblemAsync(HttpResponseMessage response)
    {
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task MissingToken_Returns401ProblemDetailsWithChallengeHeader()
    {
        var response = await _factory.CreateClient().GetAsync("/api/teacher/groups");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.Should().NotBeEmpty();
        var problem = await ReadProblemAsync(response);
        problem.GetProperty("code").GetString().Should().Be("Auth.Unauthenticated");
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task WrongRole_Returns403ProblemDetails()
    {
        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto("aytac@pragma.edu.az", CustomWebApplicationFactory.TestDefaultPassword));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await login.Content.ReadFromJsonAsync<AuthResponseDto>())!.AccessToken);

        var response = await client.GetAsync("/api/teacher/groups");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var problem = await ReadProblemAsync(response);
        problem.GetProperty("code").GetString().Should().Be("Auth.PolicyForbidden");
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrEmpty();
    }
}
