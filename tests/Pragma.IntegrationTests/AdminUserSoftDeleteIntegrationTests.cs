using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.DTOs.Auth;
using Pragma.Infrastructure.Identity;
using Xunit;

namespace Pragma.IntegrationTests;

public class AdminUserSoftDeleteIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public AdminUserSoftDeleteIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient(new() { HandleCookies = false });
    }

    [Fact]
    public async Task AdminDelete_SoftDeletesUser_BlocksLoginAndRevokesSessions()
    {
        var email = $"softdel_{Guid.NewGuid():N}@pragma.az";
        var password = $"Sd!{Guid.NewGuid():N}1aA";
        var register = await _client.PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequestDto("Soft", "Delete", email, password, password, "Student"));
        register.StatusCode.Should().Be(HttpStatusCode.OK, await register.Content.ReadAsStringAsync());
        var student = (await register.Content.ReadFromJsonAsync<AuthResponseDto>())!;

        var adminLogin = await _client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequestDto("admin@pragma.edu.az", CustomWebApplicationFactory.TestAdminPassword));
        var admin = (await adminLogin.Content.ReadFromJsonAsync<AuthResponseDto>())!;

        var delete = new HttpRequestMessage(HttpMethod.Delete, $"/api/admin/users/{student.User.Id}");
        delete.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);
        var deleteResponse = await _client.SendAsync(delete);
        deleteResponse.IsSuccessStatusCode.Should().BeTrue(await deleteResponse.Content.ReadAsStringAsync());

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var stored = await userManager.FindByIdAsync(student.User.Id.ToString());
            stored.Should().NotBeNull();
            stored!.IsDeleted.Should().BeTrue();
        }

        var login = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, password));
        login.StatusCode.Should().NotBe(HttpStatusCode.OK);

        var refresh = await _client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshTokenRequestDto(student.RefreshToken));
        refresh.StatusCode.Should().NotBe(HttpStatusCode.OK);

        var me = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", student.AccessToken);
        (await _client.SendAsync(me)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
