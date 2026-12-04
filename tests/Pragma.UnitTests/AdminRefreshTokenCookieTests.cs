using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Pragma.Admin.Services;
using Xunit;

namespace Pragma.UnitTests;

public class AdminRefreshTokenCookieTests
{
    private sealed class StubHandler(HttpResponseMessage response) : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return response;
        }
    }

    private static HttpResponseMessage JsonResponse(string json, params string[] setCookies)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        foreach (var cookie in setCookies)
            response.Headers.TryAddWithoutValidation("Set-Cookie", cookie);
        return response;
    }

    private static PragmaApiClient CreateClient(HttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("http://localhost/api/") }, new HttpContextAccessor());

    [Fact]
    public void Read_ReturnsUnescapedRefreshCookieValue()
    {
        var response = JsonResponse("{}",
            "other=1; path=/",
            "pragma_rt=abc%2Bdef%3D%3D; expires=Fri, 18 Dec 2026 10:00:00 GMT; path=/; httponly; samesite=strict");

        Assert.Equal("abc+def==", RefreshTokenCookie.Read(response));
    }

    [Theory]
    [InlineData("pragma_rt=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/")]
    [InlineData("pragma_rt_other=xyz; path=/")]
    public void Read_IgnoresDeletedOrUnrelatedCookies(string setCookie)
    {
        Assert.Null(RefreshTokenCookie.Read(JsonResponse("{}", setCookie)));
    }

    [Fact]
    public async Task LoginDetailed_TakesRefreshTokenFromSetCookie()
    {
        const string json = """
            {"accessToken":"jwt","expiresInMinutes":120,
             "user":{"id":"8c7b5a39-0000-0000-0000-000000000001","email":"a@b.c","firstName":"A","lastName":"B","fullName":"A B","roles":["Admin"]}}
            """;
        var client = CreateClient(new StubHandler(JsonResponse(json, "pragma_rt=rt-from-cookie; path=/; httponly")));

        var outcome = await client.LoginDetailedAsync("a@b.c", "pw", CancellationToken.None);

        Assert.True(outcome.IsSuccess);
        Assert.Equal("rt-from-cookie", outcome.RefreshToken);
    }

    [Fact]
    public async Task ChangeMyPassword_SendsCurrentTokenInBody_AndReadsRotatedTokenFromSetCookie()
    {
        var handler = new StubHandler(JsonResponse(
            """{"success":true,"accessToken":"new-jwt","expiresInMinutes":120}""",
            "pragma_rt=rotated-rt; path=/; httponly"));
        var client = CreateClient(handler);

        var result = await client.ChangeMyPasswordAsync(
            new AdminChangePasswordRequest("old", "new", "new", "current-rt"), CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal("new-jwt", result.AccessToken);
        Assert.Equal("rotated-rt", result.RefreshToken);
        Assert.Contains("\"currentRefreshToken\":\"current-rt\"", handler.LastBody);
    }
}
