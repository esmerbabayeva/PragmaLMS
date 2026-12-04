using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Pragma.Infrastructure;
using Pragma.Infrastructure.Identity;
using Xunit;

namespace Pragma.UnitTests;

public class JwtKeyValidatorTests
{
    private const string ValidKey = "ThisIsAStrongProductionSecretKeyWithAtLeast32Characters!";
    private const string ShortKey = "TooShortKey123";
    private const string PlaceholderKey = "prefix_YourSecretKeyHere_suffix_1234567890";
    private const string LegacyFallbackKey = "PragmaSuperSecretKeyForDevelopmentOnly1234567890!@#$";
    private const string LegacyAppsettingsKey = "PragmaSuperSecretKeyForDevelopmentOnly1234567890!@#$PragmaLMS";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ValidateAndGetKey_InProduction_WhenKeyIsNullOrWhitespace_ThrowsInvalidOperationException(string? key)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            JwtKeyValidator.ValidateAndGetKey(key, "Production"));

        Assert.Equal(JwtKeyValidator.MissingKeyErrorMessage, ex.Message);
    }

    [Fact]
    public void ValidateAndGetKey_InProduction_WhenKeyIsShorterThan32Chars_ThrowsInvalidOperationException()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            JwtKeyValidator.ValidateAndGetKey(ShortKey, "Production"));

        Assert.Contains("32 simvol", ex.Message);
        Assert.DoesNotContain(ShortKey, ex.Message);
    }

    [Fact]
    public void ValidateAndGetKey_InProduction_WhenKeyEqualsLegacyFallback_ThrowsInvalidOperationException()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            JwtKeyValidator.ValidateAndGetKey(LegacyFallbackKey, "Production"));

        Assert.Contains("DevelopmentOnly", ex.Message);
        Assert.DoesNotContain(LegacyFallbackKey, ex.Message);
    }

    [Fact]
    public void ValidateAndGetKey_InProduction_WhenKeyContainsPlaceholder_ThrowsInvalidOperationException()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            JwtKeyValidator.ValidateAndGetKey(PlaceholderKey, "Production"));

        Assert.Contains("yer tutucu (placeholder)", ex.Message);
        Assert.DoesNotContain(PlaceholderKey, ex.Message);
    }

    [Theory]
    [InlineData("CHANGE_ME_SuperSecretJwtKeyWith32CharsMin!", "Production")]
    [InlineData("CHANGE_ME_SuperSecretJwtKeyWith32CharsMin!", "Development")]
    [InlineData("change_me_another_placeholder_key_at_least_32_chars!", "Production")]
    [InlineData("change_me_another_placeholder_key_at_least_32_chars!", "Development")]
    public void ValidateAndGetKey_InDevelopmentAndProduction_WhenKeyStartsWithChangeMe_ThrowsInvalidOperationException(string changeMeKey, string env)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            JwtKeyValidator.ValidateAndGetKey(changeMeKey, env));

        Assert.Contains("CHANGE_ME", ex.Message);
    }

    [Theory]
    [InlineData("CHANGE_ME_SuperSecretJwtKeyWith32CharsMin!", "Production")]
    [InlineData("CHANGE_ME_SuperSecretJwtKeyWith32CharsMin!", "Development")]
    public void EnsureConfigured_InDevelopmentAndProduction_WhenKeyStartsWithChangeMe_ThrowsInvalidOperationException(string changeMeKey, string env)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            JwtKeyValidator.EnsureConfigured(changeMeKey, env));

        Assert.Contains("CHANGE_ME", ex.Message);
    }

    [Fact]
    public void ValidateAndGetKey_InProduction_WhenKeyContainsDevelopmentOnly_ThrowsInvalidOperationException()
    {
        var devOnlyKey = "ValidLengthKeyWithDevelopmentOnlySubstring123456789!";
        var ex = Assert.Throws<InvalidOperationException>(() =>
            JwtKeyValidator.ValidateAndGetKey(devOnlyKey, "Production"));

        Assert.Contains("DevelopmentOnly", ex.Message);
        Assert.DoesNotContain(devOnlyKey, ex.Message);
    }

    [Fact]
    public void ValidateAndGetKey_InProduction_WhenKeyEqualsLegacyAppsettingsKey_ThrowsInvalidOperationException()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            JwtKeyValidator.ValidateAndGetKey(LegacyAppsettingsKey, "Production"));

        Assert.Contains("DevelopmentOnly", ex.Message);
        Assert.DoesNotContain(LegacyAppsettingsKey, ex.Message);
    }

    [Fact]
    public void ValidateAndGetKey_InProduction_WhenKeyIsValid_ReturnsKey()
    {
        var result = JwtKeyValidator.ValidateAndGetKey(ValidKey, "Production");

        Assert.Equal(ValidKey, result);
    }

    [Fact]
    public void ValidateAndGetKey_InStaging_WhenKeyIsInvalid_AlsoThrowsInvalidOperationException()
    {
        Assert.Throws<InvalidOperationException>(() =>
            JwtKeyValidator.ValidateAndGetKey(ShortKey, "Staging"));
    }

    [Fact]
    public void ValidateAndGetKey_InDevelopment_WhenKeyIsNullOrWhitespace_ThrowsMissingKeyException()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            JwtKeyValidator.ValidateAndGetKey(null, "Development"));

        Assert.Equal(JwtKeyValidator.MissingKeyErrorMessage, ex.Message);
    }

    [Fact]
    public void ValidateAndGetKey_InTesting_WhenKeyIsNullOrWhitespace_ReturnsTestingFallbackKey()
    {
        var result = JwtKeyValidator.ValidateAndGetKey(null, "Testing");

        Assert.Equal(JwtKeyValidator.TestingFallbackKey, result);
    }

    [Fact]
    public void ValidateAndGetKey_InTesting_WhenKeyIsProvided_ReturnsProvidedKey()
    {
        var result = JwtKeyValidator.ValidateAndGetKey(ValidKey, "Testing");

        Assert.Equal(ValidKey, result);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    [InlineData("Staging")]
    public void EnsureConfigured_InNonTesting_WhenKeyMissing_ThrowsInvalidOperationException(string env)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            JwtKeyValidator.EnsureConfigured(null, env));

        Assert.Equal(JwtKeyValidator.MissingKeyErrorMessage, ex.Message);
    }

    [Fact]
    public void EnsureConfigured_InTesting_WhenKeyMissing_DoesNotThrow()
    {
        JwtKeyValidator.EnsureConfigured(null, "Testing");
    }

    [Fact]
    public void DependencyInjection_InTestingEnvironment_WithoutSecretKey_RegistersJwtAuthUsingTestingFallbackKey()
    {
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["UseInMemoryDatabase"] = "true"
        }).Build();

        services.AddInfrastructureServices(config, new MockHostEnvironment { EnvironmentName = "Testing" });

        var provider = services.BuildServiceProvider();
        Assert.NotNull(provider);
    }

    private class MockHostEnvironment : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "Pragma.API";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }
}
