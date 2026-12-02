using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.IntegrationTests;

public class DemoStudentSeedIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string LegacyStudentEmail = "student@pragma.edu.az";
    private const string LegacyLiveStudentEmail = "live.student@pragma.edu.az";

    private readonly CustomWebApplicationFactory _factory;

    public DemoStudentSeedIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task ReseedAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        await PragmaDbSeeder.SeedAsync(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<UserManager<ApplicationUser>>(),
            sp.GetRequiredService<RoleManager<ApplicationRole>>(),
            NullLogger.Instance,
            sp.GetRequiredService<IConfiguration>(),
            sp.GetRequiredService<IHostEnvironment>());
    }

    [Fact]
    public async Task Seed_CreatesRealNamedStudents_AndNoLegacyStudentAccounts()
    {
        _factory.CreateClient();
        await ReseedAsync();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var expected = new Dictionary<string, string>
        {
            [PragmaDbSeeder.DemoStudentEmail] = "Aytac Fətəliyeva",
            [PragmaDbSeeder.LiveDemoStudentEmail] = "Xanımana Babayeva",
            ["rustem@pragma.edu.az"] = "Rüstəm Babayev",
            ["sabina@pragma.edu.az"] = "Sabina Salmanova",
            ["xumar@pragma.edu.az"] = "Xumar Osmanova",
            ["fuad@pragma.edu.az"] = "Fuad Ələkbərli"
        };

        var emails = expected.Keys.Concat([LegacyStudentEmail, LegacyLiveStudentEmail]).ToList();
        var users = await db.Users.AsNoTracking()
            .Where(u => emails.Contains(u.Email!))
            .Select(u => new { u.Id, u.Email, FullName = u.FirstName + " " + u.LastName })
            .ToListAsync();

        users.Should().NotContain(u => u.Email == LegacyStudentEmail || u.Email == LegacyLiveStudentEmail);
        foreach (var (email, fullName) in expected)
            users.Should().ContainSingle(u => u.Email == email).Which.FullName.Should().Be(fullName);

        var rosterIds = users.Where(u => u.Email!.EndsWith("@pragma.edu.az") && u.Email != PragmaDbSeeder.DemoStudentEmail && u.Email != PragmaDbSeeder.LiveDemoStudentEmail).Select(u => u.Id).ToList();
        var enrolled = await db.Enrollments.AsNoTracking().Where(e => rosterIds.Contains(e.StudentId)).Select(e => e.StudentId).Distinct().CountAsync();
        enrolled.Should().Be(4);
    }

    [Fact]
    public async Task Reseed_MovesLegacyStudentAccountToNewEmail_KeepingItsData()
    {
        _factory.CreateClient();
        await ReseedAsync();

        Guid aytacId;
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var aytac = await userManager.FindByEmailAsync(PragmaDbSeeder.DemoStudentEmail);
            aytacId = aytac!.Id;
            aytac.Email = LegacyStudentEmail;
            aytac.UserName = LegacyStudentEmail;
            aytac.FirstName = "Əsmər";
            await userManager.UpdateAsync(aytac);
        }

        await ReseedAsync();

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            (await userManager.FindByEmailAsync(LegacyStudentEmail)).Should().BeNull();
            var moved = await userManager.FindByEmailAsync(PragmaDbSeeder.DemoStudentEmail);
            moved!.Id.Should().Be(aytacId);
            moved.FirstName.Should().Be("Aytac");

            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var names = await db.Certificates.AsNoTracking().Where(c => c.StudentId == aytacId).Select(c => c.StudentFullName).ToListAsync();
            names.Should().NotBeEmpty().And.OnlyContain(n => n == PragmaDbSeeder.DemoStudentFullName);
        }
    }
}
