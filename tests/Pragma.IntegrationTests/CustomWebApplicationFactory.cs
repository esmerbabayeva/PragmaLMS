using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Pragma.IntegrationTests;

public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private static readonly string GlobalDbName = Guid.NewGuid().ToString();
    public static string TestDefaultPassword { get; } = $"TestDef!{Guid.NewGuid():N}1a";
    public static string TestAdminPassword { get; } = $"TestAdm!{Guid.NewGuid():N}1A";

    static CustomWebApplicationFactory()
    {
        Environment.SetEnvironmentVariable("UseInMemoryDatabase", "true");
        Environment.SetEnvironmentVariable("InMemoryDbName", GlobalDbName);
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Testing");
        Environment.SetEnvironmentVariable("Jwt__SecretKey", "TestProductionValidKeyWith32CharsMinimumRequirement!");
        Environment.SetEnvironmentVariable("SEED_DEFAULT_PASSWORD", TestDefaultPassword);
        Environment.SetEnvironmentVariable("SEED_ADMIN_PASSWORD", TestAdminPassword);
        Environment.SetEnvironmentVariable("Subscription__AllowDemoUpgrade", "true");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
    }
}
