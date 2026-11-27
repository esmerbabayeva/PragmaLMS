using System.IO;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Pragma.Application.Common;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class Stage8StabilizationDockerCiTests
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "PragmaLMS.slnx")) ||
                Directory.Exists(Path.Combine(dir.FullName, ".git")) ||
                (Directory.Exists(Path.Combine(dir.FullName, "src")) && Directory.Exists(Path.Combine(dir.FullName, "tests"))))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        return Directory.GetCurrentDirectory();
    }

    [Fact]
    public void FindRepoRoot_LocatesSolutionRootCorrectly()
    {
        var repoRoot = FindRepoRoot();
        Assert.NotNull(repoRoot);
        Assert.True(File.Exists(Path.Combine(repoRoot, "PragmaLMS.slnx")), "PragmaLMS.slnx faylı kökdə mövcud olmalıdır.");
    }

    [Fact]
    public void DockerfileApi_ExistsInSrc_AndContainsProductionBestPractices()
    {
        var repoRoot = FindRepoRoot();
        var dockerfilePath = Path.Combine(repoRoot, "src", "Pragma.API", "Dockerfile");

        Assert.True(File.Exists(dockerfilePath), $"API Dockerfile tapılmadı: {dockerfilePath}");

        var content = File.ReadAllText(dockerfilePath);
        Assert.Contains("mcr.microsoft.com/dotnet/sdk:10.0", content);
        Assert.Contains("mcr.microsoft.com/dotnet/aspnet:10.0", content);
        Assert.Contains("EXPOSE 8080", content);
        Assert.Contains("USER $APP_UID", content);
        Assert.Contains("Pragma.API.dll", content);
        Assert.Contains("curl", content);
    }

    [Fact]
    public void DockerfileAdmin_ExistsInSrc_AndContainsProductionBestPractices()
    {
        var repoRoot = FindRepoRoot();
        var dockerfilePath = Path.Combine(repoRoot, "src", "Pragma.Admin", "Dockerfile");

        Assert.True(File.Exists(dockerfilePath), $"Admin Dockerfile tapılmadı: {dockerfilePath}");

        var content = File.ReadAllText(dockerfilePath);
        Assert.Contains("mcr.microsoft.com/dotnet/sdk:10.0", content);
        Assert.Contains("mcr.microsoft.com/dotnet/aspnet:10.0", content);
        Assert.Contains("EXPOSE 8080", content);
        Assert.Contains("USER $APP_UID", content);
        Assert.Contains("Pragma.Admin.dll", content);
        Assert.Contains("curl", content);
    }

    [Fact]
    public void DockerCompose_Exists_And_ConfiguresAllServicesAndIsolatedPorts()
    {
        var repoRoot = FindRepoRoot();
        var composePath = Path.Combine(repoRoot, "docker-compose.yml");

        Assert.True(File.Exists(composePath), $"docker-compose.yml tapılmadı: {composePath}");

        var content = File.ReadAllText(composePath);
        Assert.Contains("sqlserver:", content);
        Assert.Contains("pragma-api:", content);
        Assert.Contains("pragma-admin:", content);
        Assert.Contains("mcr.microsoft.com/mssql/server:2022-latest", content);
        Assert.Contains("src/Pragma.API/Dockerfile", content);
        Assert.Contains("src/Pragma.Admin/Dockerfile", content);
        Assert.Contains("${API_PORT:-8081}:8080", content);
        Assert.Contains("${ADMIN_PORT:-8082}:8080", content);
        Assert.Contains("healthcheck:", content);
        Assert.Contains("mssql_data:", content);
    }

    [Fact]
    public void GitHubActionsWorkflow_Exists_And_CoversBuildAndTests()
    {
        var repoRoot = FindRepoRoot();
        var workflowPath = Path.Combine(repoRoot, ".github", "workflows", "ci.yml");

        Assert.True(File.Exists(workflowPath), $"CI workflow tapılmadı: {workflowPath}");

        var content = File.ReadAllText(workflowPath);
        Assert.Contains("dotnet test", content);
        Assert.Contains("Pragma.UnitTests", content);
        Assert.Contains("Pragma.IntegrationTests", content);
        Assert.Contains("10.0.x", content);
        Assert.Contains("src/Pragma.API/Dockerfile", content);
        Assert.Contains("src/Pragma.Admin/Dockerfile", content);
    }

    [Fact]
    public void GitIgnore_IgnoresEnvFile()
    {
        var repoRoot = FindRepoRoot();
        var gitignorePath = Path.Combine(repoRoot, ".gitignore");

        Assert.True(File.Exists(gitignorePath));
        var lines = File.ReadAllLines(gitignorePath);
        Assert.Contains(".env", lines);
    }

    [Fact]
    public void AppSettings_ContainsNoHardcodedSecrets()
    {
        var repoRoot = FindRepoRoot();
        var apiSettings = Path.Combine(repoRoot, "src", "Pragma.API", "appsettings.json");
        var adminSettings = Path.Combine(repoRoot, "src", "Pragma.Admin", "appsettings.json");

        Assert.True(File.Exists(apiSettings));
        Assert.True(File.Exists(adminSettings));

        var apiJson = File.ReadAllText(apiSettings);
        Assert.DoesNotMatch("\"SecretKey\"\\s*:\\s*\"[a-zA-Z0-9+/=_-]{10,}\"", apiJson);

        var adminJson = File.ReadAllText(adminSettings);
        Assert.DoesNotMatch("\"SecretKey\"\\s*:\\s*\"[a-zA-Z0-9+/=_-]{10,}\"", adminJson);
    }

    [Fact]
    public void SeedPasswords_ComplyWithPasswordPolicy()
    {
        Assert.Empty(PasswordPolicy.Validate($"TestAdm!{Guid.NewGuid():N}1A"));
        Assert.Empty(PasswordPolicy.Validate($"TestDef!{Guid.NewGuid():N}1a"));
    }

    [Fact]
    public async Task PragmaDbSeeder_IsIdempotent_DoesNotCreateDuplicatesOnReRun()
    {
        // Arrange InMemory database and Mock UserManager / RoleManager
        var dbName = "IdempotencyDb_" + Guid.NewGuid();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;

        using var context = new AppDbContext(options);
        var userStore = new Microsoft.AspNetCore.Identity.EntityFrameworkCore.UserStore<ApplicationUser, ApplicationRole, AppDbContext, Guid>(context);
        var roleStore = new Microsoft.AspNetCore.Identity.EntityFrameworkCore.RoleStore<ApplicationRole, AppDbContext, Guid>(context);

        var userManager = new UserManager<ApplicationUser>(
            userStore,
            null!,
            new PasswordHasher<ApplicationUser>(),
            null!, null!, null!, null!, null!, null!
        );

        var roleManager = new RoleManager<ApplicationRole>(
            roleStore,
            null!, null!, null!, null!
        );

        var inMemoryConfig = new Dictionary<string, string?>
        {
            ["Seed:DemoData"] = "true",
            ["Seed:AdminPassword"] = $"TestAdm!{Guid.NewGuid():N}1A",
            ["Seed:DefaultPassword"] = $"TestDef!{Guid.NewGuid():N}1a"
        };
        var config = new ConfigurationBuilder().AddInMemoryCollection(inMemoryConfig).Build();

        // Act 1: First seed run
        await PragmaDbSeeder.SeedAsync(context, userManager, roleManager, NullLogger.Instance, config, null);

        var initialUserCount = await context.Users.CountAsync();
        var initialRoleCount = await context.Roles.CountAsync();
        var initialCourseCount = await context.Courses.CountAsync();
        var initialCohortCount = await context.Cohorts.CountAsync();
        var initialEnrollmentCount = await context.Enrollments.CountAsync();

        Assert.True(initialUserCount >= 6, "Ən azı 6 istifadəçi seed edilməlidir.");
        Assert.True(initialCourseCount >= 3, "Ən azı 3 kurs seed edilməlidir.");

        // Act 2: Second seed run on already populated DB
        await PragmaDbSeeder.SeedAsync(context, userManager, roleManager, NullLogger.Instance, config, null);

        var secondUserCount = await context.Users.CountAsync();
        var secondRoleCount = await context.Roles.CountAsync();
        var secondCourseCount = await context.Courses.CountAsync();
        var secondCohortCount = await context.Cohorts.CountAsync();
        var secondEnrollmentCount = await context.Enrollments.CountAsync();

        // Assert: Counts must remain exactly identical (no duplicates!)
        Assert.Equal(initialUserCount, secondUserCount);
        Assert.Equal(initialRoleCount, secondRoleCount);
        Assert.Equal(initialCourseCount, secondCourseCount);
        Assert.Equal(initialCohortCount, secondCohortCount);
        Assert.Equal(initialEnrollmentCount, secondEnrollmentCount);
    }
}
