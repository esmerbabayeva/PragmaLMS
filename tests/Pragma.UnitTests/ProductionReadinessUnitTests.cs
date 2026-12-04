using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using Pragma.API.Middlewares;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class ProductionReadinessUnitTests
{
    private sealed class FakeHostEnvironment(string envName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = envName;
        public string ApplicationName { get; set; } = "Pragma.API";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static ServiceProvider BuildIdentityServices(string dbName)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(opt => opt.UseInMemoryDatabase(dbName));
        services.AddIdentity<ApplicationUser, ApplicationRole>(opt =>
        {
            opt.Password.RequireDigit = true;
            opt.Password.RequireLowercase = true;
            opt.Password.RequireUppercase = true;
            opt.Password.RequireNonAlphanumeric = true;
            opt.Password.RequiredLength = 8;
        })
        .AddEntityFrameworkStores<AppDbContext>()
        .AddDefaultTokenProviders();
        return services.BuildServiceProvider();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("too-short-secret-key")]
    [InlineData("CHANGE_ME_SuperSecretJwtKeyWith32CharsMin!")]
    [InlineData("DevelopmentOnlyKeyThatMustFailOutsideTesting123!")]
    [InlineData("YourSecretKeyHereMustFailOutsideTesting123456!")]
    public void JwtKeyValidator_EnsureConfigured_RejectsInvalidKeysInProductionAndDevelopment(string? key)
    {
        Assert.Throws<InvalidOperationException>(() => JwtKeyValidator.EnsureConfigured(key, "Production"));
        Assert.Throws<InvalidOperationException>(() => JwtKeyValidator.EnsureConfigured(key, "Development"));
    }

    [Fact]
    public async Task PragmaDbSeeder_ProductionWithoutBootstrapEnv_CreatesNoUsers()
    {
        using var sp = BuildIdentityServices($"ProdNoBootstrap_{Guid.NewGuid():N}");
        using var scope = sp.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleMgr = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var logger = new Mock<ILogger>();

        await PragmaDbSeeder.SeedAsync(ctx, userMgr, roleMgr, logger.Object, cfg, new FakeHostEnvironment("Production"));

        Assert.Empty(await ctx.Users.ToListAsync());
        Assert.True(await roleMgr.RoleExistsAsync(UserRoles.Admin));
        Assert.True(await roleMgr.RoleExistsAsync(UserRoles.Student));
    }

    [Fact]
    public async Task PragmaDbSeeder_ProductionBootstrapAdmin_EnforcesMin12Chars_NeverLogsPassword_AndRunsOnce()
    {
        using var sp = BuildIdentityServices($"ProdBootstrap_{Guid.NewGuid():N}");
        using var scope = sp.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleMgr = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        var logger = new Mock<ILogger>();
        var shortPw = $"Ab!1{Guid.NewGuid():N}"[..10];
        var shortCfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Bootstrap:AdminEmail"] = "firstadmin@company.az",
            ["Bootstrap:AdminPassword"] = shortPw
        }).Build();

        await PragmaDbSeeder.SeedAsync(ctx, userMgr, roleMgr, logger.Object, shortCfg, new FakeHostEnvironment("Production"));
        Assert.Empty(await ctx.Users.ToListAsync());

        // Valid >= 12 char runtime password
        var strongPw = $"BootAdm!{Guid.NewGuid():N}9a";
        var validCfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Bootstrap:AdminEmail"] = "firstadmin@company.az",
            ["Bootstrap:AdminPassword"] = strongPw
        }).Build();

        await PragmaDbSeeder.SeedAsync(ctx, userMgr, roleMgr, logger.Object, validCfg, new FakeHostEnvironment("Production"));

        var admins = await userMgr.GetUsersInRoleAsync(UserRoles.Admin);
        var admin = Assert.Single(admins);
        Assert.Equal("firstadmin@company.az", admin.Email);
        Assert.Single(await ctx.Users.ToListAsync()); // No demo accounts created!

        // Password never appears in any log message
        logger.Verify(
            x => x.Log(
                It.IsAny<LogLevel>(),
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, _) => (v != null ? v.ToString() : string.Empty)!.Contains(strongPw)),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Never);

        // Running again with a different email does nothing because an Admin already exists
        var secondCfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Bootstrap:AdminEmail"] = "secondadmin@company.az",
            ["Bootstrap:AdminPassword"] = strongPw
        }).Build();
        await PragmaDbSeeder.SeedAsync(ctx, userMgr, roleMgr, logger.Object, secondCfg, new FakeHostEnvironment("Production"));

        Assert.Single(await userMgr.GetUsersInRoleAsync(UserRoles.Admin));
    }

    [Fact]
    public async Task ExceptionHandlingMiddleware_InProduction_HidesExceptionDetailsAndStackTrace()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new InvalidOperationException("SENSITIVE_DB_CONNECTION_STRING_LEAK"),
            new Mock<ILogger<ExceptionHandlingMiddleware>>().Object,
            new FakeHostEnvironment("Production"));

        await middleware.InvokeAsync(context);

        Assert.Equal(500, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        var body = await reader.ReadToEndAsync();

        Assert.DoesNotContain("SENSITIVE_DB_CONNECTION_STRING_LEAK", body);
        Assert.DoesNotContain("InvalidOperationException", body);
        Assert.Contains("traceId", body);
    }
}
