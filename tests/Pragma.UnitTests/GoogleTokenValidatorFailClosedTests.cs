using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Pragma.Infrastructure.Services;
using Xunit;

namespace Pragma.UnitTests;

public class GoogleTokenValidatorFailClosedTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("your-google-client-id.apps.googleusercontent.com")]
    public async Task ValidateAsync_WithoutUsableClientId_RejectsToken(string? clientId)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [GoogleClientId.ConfigKey] = clientId })
            .Build();
        var validator = new GoogleTokenValidator(new HttpClient(), configuration, NullLogger<GoogleTokenValidator>.Instance);

        var idTokenResult = await validator.ValidateAsync("any.id.token");
        var accessTokenResult = await validator.ValidateAccessTokenAsync("any-access-token");

        Assert.Null(idTokenResult);
        Assert.Null(accessTokenResult);
    }

    [Theory]
    [InlineData("123-abc.apps.googleusercontent.com", true)]
    [InlineData("your-google-client-id.apps.googleusercontent.com", false)]
    [InlineData("not-a-client-id", false)]
    [InlineData(" ", false)]
    public void IsUsable_DetectsPlaceholdersAndInvalidValues(string clientId, bool expected)
    {
        Assert.Equal(expected, GoogleClientId.IsUsable(clientId));
    }
}
