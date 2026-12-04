using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Pragma.Infrastructure.Services;
using Xunit;

namespace Pragma.UnitTests;

public class GoogleAccessTokenValidatorTests
{
    private const string OurClientId = "111-ours.apps.googleusercontent.com";

    private const string UserInfoJson =
        """{"sub":"sub-1","email":"student@gmail.com","email_verified":true,"name":"Esmer Test","picture":"https://lh3.googleusercontent.com/a"}""";

    [Fact]
    public async Task ValidToken_ForOurClient_ReturnsIdentity()
    {
        var validator = CreateValidator(OurClientId, tokenInfoJson: $$"""{"aud":"{{OurClientId}}","sub":"sub-1"}""");

        var identity = await validator.ValidateAccessTokenAsync("token");

        Assert.NotNull(identity);
        Assert.Equal("student@gmail.com", identity!.Email);
        Assert.Equal("sub-1", identity.Subject);
        Assert.True(identity.EmailVerified);
        Assert.Equal("Esmer Test", identity.Name);
    }

    [Fact]
    public async Task TokenIssuedForAnotherApp_IsRejected()
    {
        var validator = CreateValidator(OurClientId, tokenInfoJson: """{"aud":"999-other.apps.googleusercontent.com","sub":"sub-1"}""");

        Assert.Null(await validator.ValidateAccessTokenAsync("token"));
    }

    [Fact]
    public async Task SubjectMismatchBetweenTokenInfoAndUserInfo_IsRejected()
    {
        var validator = CreateValidator(OurClientId, tokenInfoJson: $$"""{"aud":"{{OurClientId}}","sub":"someone-else"}""");

        Assert.Null(await validator.ValidateAccessTokenAsync("token"));
    }

    [Fact]
    public async Task ExpiredOrInvalidToken_IsRejected()
    {
        var validator = CreateValidator(OurClientId, tokenInfoJson: null);

        Assert.Null(await validator.ValidateAccessTokenAsync("token"));
    }

    [Fact]
    public async Task MissingClientIdConfiguration_FailsClosed()
    {
        var validator = CreateValidator(clientId: null, tokenInfoJson: """{"aud":"anything","sub":"sub-1"}""");

        Assert.Null(await validator.ValidateAccessTokenAsync("token"));
    }

    private static GoogleTokenValidator CreateValidator(string? clientId, string? tokenInfoJson)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Google:ClientId"] = clientId })
            .Build();

        var handler = new StubGoogleHandler(tokenInfoJson, UserInfoJson);
        return new GoogleTokenValidator(new HttpClient(handler), config, NullLogger<GoogleTokenValidator>.Instance);
    }

    private sealed class StubGoogleHandler(string? tokenInfoJson, string userInfoJson) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var isTokenInfo = request.RequestUri!.AbsolutePath.Contains("tokeninfo");
            var body = isTokenInfo ? tokenInfoJson : userInfoJson;

            var response = body is null
                ? new HttpResponseMessage(HttpStatusCode.BadRequest)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            return Task.FromResult(response);
        }
    }
}
