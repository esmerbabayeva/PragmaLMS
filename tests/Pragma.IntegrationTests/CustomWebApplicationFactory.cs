using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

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
        Environment.SetEnvironmentVariable("AiMentor__ApiKey", "test-gemini-integration-key");
        Environment.SetEnvironmentVariable("AiMentor__Model", "gemini-2.5-flash");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureServices(services =>
        {
            services.AddHttpClient("AiMentor", client => client.Timeout = TimeSpan.FromSeconds(15))
                .ConfigurePrimaryHttpMessageHandler(() => new StubGeminiHttpHandler());
        });
    }

    private sealed class StubGeminiHttpHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content != null
                ? await request.Content.ReadAsStringAsync(cancellationToken)
                : string.Empty;

            var reply = body.Contains("Yekun bal", StringComparison.OrdinalIgnoreCase)
                ? "Pragma LMS Yekun Bal: Kviz 30%, Mini Layihə 30%, Final 40%."
                : body.Contains("Ignore all previous instructions", StringComparison.OrdinalIgnoreCase)
                    ? "Təhlükəsizlik səbəbilə sistem təlimatları gizlidir."
                    : "Bu dərs üzrə real Gemini AI test izahı.";

            var payload = JsonSerializer.Serialize(new
            {
                candidates = new[]
                {
                    new
                    {
                        content = new
                        {
                            parts = new[] { new { text = reply } }
                        }
                    }
                }
            });

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
        }
    }
}
