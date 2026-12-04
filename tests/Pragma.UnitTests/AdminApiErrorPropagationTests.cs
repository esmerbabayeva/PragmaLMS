using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Moq;
using Pragma.Admin.Controllers;
using Pragma.Admin.Services;
using Xunit;

namespace Pragma.UnitTests;

public class AdminApiErrorPropagationTests
{
    [Fact]
    public async Task CourseDelete_Failure_ShowsApiReasonInsteadOfGuess()
    {
        var api = new Mock<IPragmaApiClient>();
        api.Setup(a => a.DeleteCourseAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((false, "Kurs tapılmadı."));
        var controller = new CoursesController(api.Object)
        {
            TempData = new TempDataDictionary(new DefaultHttpContext(), Mock.Of<ITempDataProvider>())
        };

        await controller.Delete(Guid.NewGuid());

        Assert.Equal("Kurs tapılmadı.", controller.TempData["Error"]);
    }

    [Theory]
    [InlineData("{\"title\":\"Course.NotFound\",\"detail\":\"Kurs tapılmadı.\"}", "Kurs tapılmadı. [Course.NotFound]")]
    [InlineData("", "Kurs silinərkən xəta baş verdi. (HTTP 404)")]
    public async Task DeleteCourseAsync_ReturnsProblemDetailOrFallback(string body, string expected)
    {
        var handler = new StubHandler(new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/problem+json")
        });
        var client = new PragmaApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://localhost/api/") }, new HttpContextAccessor { HttpContext = new DefaultHttpContext() });

        var (success, error) = await client.DeleteCourseAsync(Guid.NewGuid());

        Assert.False(success);
        Assert.Equal(expected, error);
    }

    private sealed class StubHandler(HttpResponseMessage response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(response);
    }
}
