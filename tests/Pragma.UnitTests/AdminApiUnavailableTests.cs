using System.Net.Sockets;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Pragma.Admin.Controllers;
using Pragma.Admin.Services;
using Xunit;

namespace Pragma.UnitTests;

public class AdminApiUnavailableTests
{
    private sealed class RefusingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("refused", new SocketException((int)SocketError.ConnectionRefused));
    }

    [Fact]
    public async Task Login_WhenApiRefusesConnection_ReturnsUnreachableOutcome()
    {
        var http = new HttpClient(new RefusingHandler()) { BaseAddress = new Uri("http://localhost:1/api/") };
        var client = new PragmaApiClient(http, new HttpContextAccessor());

        var outcome = await client.LoginDetailedAsync("admin@pragma.az", "x", CancellationToken.None);

        Assert.True(outcome.IsApiUnreachable);
        Assert.Equal(ApiUnavailability.Message, AccountController.DescribeLoginFailure(outcome));
    }

    [Fact]
    public void Filter_ConnectionFailure_RendersApiUnavailableViewWith503()
    {
        var context = CreateContext(new HttpRequestException("refused"));

        new ApiUnavailableExceptionFilter(NullLogger<ApiUnavailableExceptionFilter>.Instance).OnException(context);

        var view = Assert.IsType<ViewResult>(context.Result);
        Assert.Equal("ApiUnavailable", view.ViewName);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, view.StatusCode);
        Assert.True(context.ExceptionHandled);
    }

    [Fact]
    public void Filter_HttpErrorStatus_IsNotTreatedAsUnavailable()
    {
        var context = CreateContext(new HttpRequestException("bad", null, System.Net.HttpStatusCode.InternalServerError));

        new ApiUnavailableExceptionFilter(NullLogger<ApiUnavailableExceptionFilter>.Instance).OnException(context);

        Assert.Null(context.Result);
        Assert.False(context.ExceptionHandled);
    }

    private static ExceptionContext CreateContext(Exception exception)
    {
        var actionContext = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        return new ExceptionContext(actionContext, new List<IFilterMetadata>()) { Exception = exception };
    }
}
