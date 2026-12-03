using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.Contracts;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Xunit;

namespace Pragma.IntegrationTests;

public class UserLookupRoleCheckIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly string[] TeacherRoles = [UserRoles.Teacher, UserRoles.Instructor];
    private readonly CustomWebApplicationFactory _factory;

    public UserLookupRoleCheckIntegrationTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Theory]
    [InlineData("teacher@pragma.edu.az", true)]
    [InlineData("instructor@pragma.edu.az", true)]
    [InlineData("leyla@pragma.edu.az", false)]
    public async Task IsActiveUserInAnyRole_MatchesSeededRoles(string email, bool expected)
    {
        _ = _factory.CreateClient();
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var lookup = scope.ServiceProvider.GetRequiredService<IUserLookupService>();
        var user = await userManager.FindByEmailAsync(email);
        user.Should().NotBeNull();

        (await lookup.IsActiveUserInAnyRoleAsync(user!.Id, TeacherRoles)).Should().Be(expected);
    }
}
