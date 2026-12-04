using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Net.Http.Headers;

namespace Pragma.IntegrationTests;

internal static class RefreshCookie
{
    public const string Name = "pragma_rt";

    public static string Read(HttpResponseMessage response)
    {
        var value = TryRead(response);
        return value ?? throw new InvalidOperationException($"Response has no non-empty '{Name}' cookie.");
    }

    public static string? TryRead(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues(HeaderNames.SetCookie, out var headers))
            return null;

        var cookie = SetCookieHeaderValue.ParseList(headers.ToList())
            .FirstOrDefault(c => c.Name == Name);
        var value = cookie?.Value.ToString();
        return string.IsNullOrEmpty(value) ? null : Uri.UnescapeDataString(value);
    }

    public static Task<HttpResponseMessage> PostAsync(
        HttpClient client,
        string url,
        string? refreshToken,
        object? body = null,
        string? bearerToken = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(body ?? new { })
        };
        if (!string.IsNullOrEmpty(refreshToken))
            request.Headers.Add(HeaderNames.Cookie, $"{Name}={Uri.EscapeDataString(refreshToken)}");
        if (!string.IsNullOrEmpty(bearerToken))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        return client.SendAsync(request);
    }

    public static Task<HttpResponseMessage> RefreshAsync(HttpClient client, string? refreshToken) =>
        PostAsync(client, "/api/v1/auth/refresh", refreshToken);
}
