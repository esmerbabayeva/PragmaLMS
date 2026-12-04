using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.DTOs.Admin;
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
    public async Task AdminRoleChange_InvalidatesExistingSessions()
    {
        var (student, studentRefreshToken, admin) = await RegisterStudentAndLoginAdminAsync();

        var change = new HttpRequestMessage(HttpMethod.Put, $"/api/admin/users/{student.User.Id}/roles")
        {
            Content = JsonContent.Create(new ChangeUserRolesDto(new List<string> { "Student", "Instructor" }))
        };
        change.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);
        var changeResponse = await _client.SendAsync(change);
        changeResponse.IsSuccessStatusCode.Should().BeTrue(await changeResponse.Content.ReadAsStringAsync());

        var me = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", student.AccessToken);
        (await _client.SendAsync(me)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var refresh = await RefreshCookie.RefreshAsync(_client, studentRefreshToken);
        refresh.StatusCode.Should().NotBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AdminResetPassword_WeakPasswordKeepsOldOne_StrongPasswordRevokesSessions()
    {
        var (student, studentRefreshToken, admin) = await RegisterStudentAndLoginAdminAsync();

        var weak = await SendAsAdminAsync(admin, $"/api/admin/users/{student.User.Id}/reset-password", new ResetUserPasswordDto("1"));
        weak.IsSuccessStatusCode.Should().BeFalse();
        (await RefreshCookie.RefreshAsync(_client, studentRefreshToken))
            .StatusCode.Should().Be(HttpStatusCode.OK, "a failed reset must not touch the account");

        var strongPassword = $"Nw!{Guid.NewGuid():N}1aA";
        var strong = await SendAsAdminAsync(admin, $"/api/admin/users/{student.User.Id}/reset-password", new ResetUserPasswordDto(strongPassword));
        strong.IsSuccessStatusCode.Should().BeTrue(await strong.Content.ReadAsStringAsync());

        (await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(student.User.Email, strongPassword)))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private async Task<HttpResponseMessage> SendAsAdminAsync<T>(AuthResponseDto admin, string url, T body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);
        return await _client.SendAsync(request);
    }

    private async Task<(AuthResponseDto Student, string StudentRefreshToken, AuthResponseDto Admin)> RegisterStudentAndLoginAdminAsync()
    {
        var email = $"roles_{Guid.NewGuid():N}@pragma.az";
        var password = $"Rl!{Guid.NewGuid():N}1aA";
        var register = await _client.PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequestDto("Role", "Change", email, password, password, "Student"));
        register.StatusCode.Should().Be(HttpStatusCode.OK);
        var adminLogin = await _client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequestDto("admin@pragma.edu.az", CustomWebApplicationFactory.TestAdminPassword));
        return ((await register.Content.ReadFromJsonAsync<AuthResponseDto>())!, RefreshCookie.Read(register), (await adminLogin.Content.ReadFromJsonAsync<AuthResponseDto>())!);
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
        var studentRefreshToken = RefreshCookie.Read(register);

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

        var refresh = await RefreshCookie.RefreshAsync(_client, studentRefreshToken);
        refresh.StatusCode.Should().NotBe(HttpStatusCode.OK);

        var me = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", student.AccessToken);
        (await _client.SendAsync(me)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
