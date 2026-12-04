namespace Pragma.API.Configuration;

/// <summary>
/// Subscription:AllowDemoUpgrade bayrağı sandbox ödəniş şlüzünü açır (Development default true, digər mühitlərdə false).
/// </summary>
public static class SandboxPayments
{
    public const string ConfigKey = "Subscription:AllowDemoUpgrade";

    public static bool IsEnabled(IConfiguration configuration, IHostEnvironment environment)
    {
        var raw = configuration[ConfigKey];
        return string.IsNullOrWhiteSpace(raw)
            ? environment.IsDevelopment()
            : bool.TryParse(raw, out var enabled) && enabled;
    }
}
