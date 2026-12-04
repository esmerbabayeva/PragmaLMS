using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Google.Apis.Auth;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Pragma.Application.Contracts;

namespace Pragma.Infrastructure.Services;

public class GoogleTokenValidator : IGoogleTokenValidator
{
    private const string TokenInfoUrl = "https://oauth2.googleapis.com/tokeninfo";
    private const string UserInfoUrl = "https://openidconnect.googleapis.com/v1/userinfo";

    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly ILogger<GoogleTokenValidator> _logger;

    public GoogleTokenValidator(HttpClient httpClient, IConfiguration configuration, ILogger<GoogleTokenValidator> logger)
    {
        _httpClient = httpClient;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<GoogleIdentityDto?> ValidateAsync(string idToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(idToken))
        {
            return null;
        }

        var clientId = GoogleClientId.Get(_configuration);
        if (clientId is null)
        {
            _logger.LogWarning("Google ID token rejected: Google:ClientId is not configured.");
            return null;
        }

        try
        {
            var settings = new GoogleJsonWebSignature.ValidationSettings { Audience = new[] { clientId } };
            var payload = await GoogleJsonWebSignature.ValidateAsync(idToken, settings);
            if (payload == null)
            {
                return null;
            }

            return new GoogleIdentityDto(
                Subject: payload.Subject,
                Email: payload.Email,
                EmailVerified: payload.EmailVerified,
                Name: payload.Name ?? $"{payload.GivenName} {payload.FamilyName}".Trim(),
                PictureUrl: payload.Picture);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Google ID token validation failed.");
            return null;
        }
    }

    public async Task<GoogleIdentityDto?> ValidateAccessTokenAsync(string accessToken, CancellationToken cancellationToken = default)
    {
        var clientId = GoogleClientId.Get(_configuration);
        if (string.IsNullOrWhiteSpace(accessToken) || clientId is null)
        {
            return null;
        }

        try
        {
            var tokenInfo = await GetTokenInfoAsync(accessToken, cancellationToken);
            if (tokenInfo is null || !string.Equals(tokenInfo.Audience, clientId, StringComparison.Ordinal))
            {
                _logger.LogWarning("Google access token rejected: audience mismatch or invalid token.");
                return null;
            }

            var userInfo = await GetUserInfoAsync(accessToken, cancellationToken);
            if (userInfo is null || userInfo.Subject != tokenInfo.Subject || string.IsNullOrWhiteSpace(userInfo.Email))
            {
                return null;
            }

            return new GoogleIdentityDto(
                Subject: userInfo.Subject,
                Email: userInfo.Email,
                EmailVerified: userInfo.EmailVerified,
                Name: userInfo.Name ?? $"{userInfo.GivenName} {userInfo.FamilyName}".Trim(),
                PictureUrl: userInfo.Picture);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            _logger.LogWarning(ex, "Google access token validation failed.");
            return null;
        }
    }

    private async Task<TokenInfo?> GetTokenInfoAsync(string accessToken, CancellationToken cancellationToken)
    {
        using var content = new FormUrlEncodedContent(new Dictionary<string, string> { ["access_token"] = accessToken });
        using var response = await _httpClient.PostAsync(TokenInfoUrl, content, cancellationToken);
        return response.IsSuccessStatusCode
            ? await response.Content.ReadFromJsonAsync<TokenInfo>(cancellationToken)
            : null;
    }

    private async Task<UserInfo?> GetUserInfoAsync(string accessToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, UserInfoUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        return response.IsSuccessStatusCode
            ? await response.Content.ReadFromJsonAsync<UserInfo>(cancellationToken)
            : null;
    }

    private sealed record TokenInfo(
        [property: JsonPropertyName("aud")] string? Audience,
        [property: JsonPropertyName("sub")] string? Subject);

    private sealed record UserInfo(
        [property: JsonPropertyName("sub")] string Subject,
        [property: JsonPropertyName("email")] string? Email,
        [property: JsonPropertyName("email_verified")] bool EmailVerified,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("given_name")] string? GivenName,
        [property: JsonPropertyName("family_name")] string? FamilyName,
        [property: JsonPropertyName("picture")] string? Picture);
}
