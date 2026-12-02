using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Application.DTOs.Auth;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Xunit;

namespace Pragma.IntegrationTests;

public class ProductionNoDemoWebFactory : CustomWebApplicationFactory
{
    private readonly string _dbName = "ProdStrict_" + Guid.NewGuid().ToString("N");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseEnvironment("Production");
        builder.UseSetting("InMemoryDbName", _dbName);
        builder.ConfigureAppConfiguration((_, cfg) =>
        {
            cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Subscription:AllowDemoUpgrade"] = "",
                ["Seed:DemoData"] = "false",
                ["Bootstrap:AdminEmail"] = "",
                ["Bootstrap:AdminPassword"] = ""
            });
        });
    }
}

public class StagingNoDemoWebFactory : CustomWebApplicationFactory
{
    private readonly string _dbName = "StagingStrict_" + Guid.NewGuid().ToString("N");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseEnvironment("Staging");
        builder.UseSetting("InMemoryDbName", _dbName);
        builder.ConfigureAppConfiguration((_, cfg) =>
        {
            cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Subscription:AllowDemoUpgrade"] = "",
                ["Seed:DemoData"] = "false"
            });
        });
    }
}

public class ProductionBootstrapAdminWebFactory : CustomWebApplicationFactory
{
    private readonly string _dbName = "ProdBoot_" + Guid.NewGuid().ToString("N");
    public string BootstrapEmail { get; } = $"bootadmin_{Guid.NewGuid():N}@company.az";
    public string BootstrapPassword { get; } = $"BootAdm!{Guid.NewGuid():N}9a";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseEnvironment("Production");
        builder.UseSetting("InMemoryDbName", _dbName);
        builder.ConfigureAppConfiguration((_, cfg) =>
        {
            cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Subscription:AllowDemoUpgrade"] = "",
                ["Bootstrap:AdminEmail"] = BootstrapEmail,
                ["Bootstrap:AdminPassword"] = BootstrapPassword
            });
        });
    }
}

public class ProductionReadinessTests
    : IClassFixture<ProductionNoDemoWebFactory>,
      IClassFixture<StagingNoDemoWebFactory>,
      IClassFixture<ProductionBootstrapAdminWebFactory>
{
    private readonly ProductionNoDemoWebFactory _prodFactory;
    private readonly StagingNoDemoWebFactory _stagingFactory;
    private readonly ProductionBootstrapAdminWebFactory _bootFactory;

    public ProductionReadinessTests(
        ProductionNoDemoWebFactory prodFactory,
        StagingNoDemoWebFactory stagingFactory,
        ProductionBootstrapAdminWebFactory bootFactory)
    {
        _prodFactory = prodFactory;
        _stagingFactory = stagingFactory;
        _bootFactory = bootFactory;
    }

    [Fact]
    public async Task ProductionAndStaging_HealthOk_Scalar404_ConfigAndDemoUpgradeDisabled()
    {
        foreach (var client in new[]
        {
            _prodFactory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false }),
            _stagingFactory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false })
        })
        {
            var health = await client.GetAsync("/health");
            health.StatusCode.Should().Be(HttpStatusCode.OK);
            (await health.Content.ReadAsStringAsync()).Should().Be("Healthy");

            (await client.GetAsync("/scalar")).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await client.GetAsync("/openapi/v1.json")).StatusCode.Should().Be(HttpStatusCode.NotFound);

            var cfgRes = await client.GetAsync("/api/config");
            cfgRes.StatusCode.Should().Be(HttpStatusCode.OK);
            using var cfgJson = JsonDocument.Parse(await cfgRes.Content.ReadAsStringAsync());
            cfgJson.RootElement.GetProperty("isDevelopment").GetBoolean().Should().BeFalse();
            cfgJson.RootElement.GetProperty("allowDemoUpgrade").GetBoolean().Should().BeFalse();
        }

        // Registered user in Production/Staging cannot open a sandbox checkout -> 403
        var prodClient = _prodFactory.CreateClient();
        var regPw = $"ProdSt!{Guid.NewGuid():N}1a";
        var regRes = await prodClient.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto(
            "Prod", "Student", $"prod_{Guid.NewGuid():N}@company.az", regPw, regPw, UserRoles.Student));
        regRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = (await regRes.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        prodClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        var checkoutRes = await prodClient.PostAsJsonAsync("/api/subscription/checkout", new { plan = "monthly" });
        checkoutRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await checkoutRes.Content.ReadAsStringAsync()).Should().Contain("Subscription.PaymentsDisabled");

        (await prodClient.PostAsync("/api/subscription/upgrade", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ProductionBootstrapAdmin_CreatesFirstAdminAndNoDemoAccounts()
    {
        var client = _bootFactory.CreateClient();

        // 1. Bootstrap Admin can log in cleanly with Admin role
        var loginRes = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequestDto(_bootFactory.BootstrapEmail, _bootFactory.BootstrapPassword));
        loginRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = (await loginRes.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        auth.User.Roles.Should().Contain(UserRoles.Admin);

        // 2. Demo accounts were NOT created in Production
        using var scope = _bootFactory.Services.CreateScope();
        var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        (await userMgr.FindByEmailAsync("aytac@pragma.edu.az")).Should().BeNull();
        (await userMgr.FindByEmailAsync("teacher@pragma.edu.az")).Should().BeNull();
        (await userMgr.FindByEmailAsync("admin@pragma.edu.az")).Should().BeNull();
    }
}
