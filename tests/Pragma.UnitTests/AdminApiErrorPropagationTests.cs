using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Moq;
using Pragma.Admin.Controllers;
using Pragma.Admin.Models;
using Pragma.Admin.Services;
using Pragma.Application.DTOs.Certificates;
using Pragma.Application.DTOs.Cohorts;
using Pragma.Domain.Enums;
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

    private static CohortsController Cohorts(Mock<IPragmaApiClient> api) => new(api.Object)
    {
        TempData = new TempDataDictionary(new DefaultHttpContext(), Mock.Of<ITempDataProvider>())
    };

    private static PragmaApiClient ClientReturning(HttpStatusCode status, string body) =>
        new(new HttpClient(new StubHandler(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") }))
        { BaseAddress = new Uri("http://localhost/api/") }, new HttpContextAccessor { HttpContext = new DefaultHttpContext() });

    [Fact]
    public async Task IssueCertificates_Failure_ShowsApiReason()
    {
        var api = new Mock<IPragmaApiClient>();
        api.Setup(a => a.IssueCohortCertificatesAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(((int?)null, "PublicBaseUrl konfiqurasiya olunmayıb. [Certificates.ConfigurationMissing]"));
        var controller = Cohorts(api);

        var result = await controller.IssueCertificates(Guid.NewGuid());

        Assert.Equal("PublicBaseUrl konfiqurasiya olunmayıb. [Certificates.ConfigurationMissing]", controller.TempData["Error"]);
        Assert.Equal(nameof(CohortsController.Certificates), Assert.IsType<RedirectToActionResult>(result).ActionName);
    }

    [Fact]
    public async Task IssueCertificates_Success_ReportsIssuedCount()
    {
        var api = new Mock<IPragmaApiClient>();
        api.Setup(a => a.IssueCohortCertificatesAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(((int?)3, null));
        var controller = Cohorts(api);

        await controller.IssueCertificates(Guid.NewGuid());

        Assert.Equal("Yeni verilən sertifikat sayı: 3.", controller.TempData["Success"]);
    }

    [Fact]
    public async Task FinalizeCohort_Failure_ShowsApiReason()
    {
        var api = new Mock<IPragmaApiClient>();
        api.Setup(a => a.FinalizeCohortAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((false, "Kohort tapılmadı. [Cohort.NotFound]"));
        var controller = Cohorts(api);

        await controller.FinalizeCohort(Guid.NewGuid());

        Assert.Equal("Kohort tapılmadı. [Cohort.NotFound]", controller.TempData["Error"]);
    }

    [Fact]
    public async Task Certificates_WithCheck_ShowsEligibilityError()
    {
        var api = new Mock<IPragmaApiClient>();
        api.Setup(a => a.GetCohortByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CohortDetailDto)RuntimeHelpers.GetUninitializedObject(typeof(CohortDetailDto)));
        api.Setup(a => a.GetCohortEligibilityAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(((IReadOnlyCollection<CohortStudentEligibilityDto>?)null, "Bu kohortu idarə etmək icazəniz yoxdur. [Cohort.Forbidden]"));

        var view = Assert.IsType<ViewResult>(await Cohorts(api).Certificates(Guid.NewGuid(), check: true));

        var model = Assert.IsType<CohortCertificatesViewModel>(view.Model);
        Assert.Null(model.Eligibility);
        Assert.Equal("Bu kohortu idarə etmək icazəniz yoxdur. [Cohort.Forbidden]", model.EligibilityError);
    }

    [Fact]
    public async Task IssueCohortCertificatesAsync_ParsesCountOrProblemDetail()
    {
        var (issued, error) = await ClientReturning(HttpStatusCode.OK, "4").IssueCohortCertificatesAsync(Guid.NewGuid());
        Assert.Equal(4, issued);
        Assert.Null(error);

        var (failed, reason) = await ClientReturning(HttpStatusCode.Conflict, "{\"title\":\"Certificates.ConfigurationMissing\",\"detail\":\"PublicBaseUrl konfiqurasiya olunmayıb.\"}")
            .IssueCohortCertificatesAsync(Guid.NewGuid());
        Assert.Null(failed);
        Assert.Equal("PublicBaseUrl konfiqurasiya olunmayıb. [Certificates.ConfigurationMissing]", reason);
    }

    [Fact]
    public async Task GetCohortEligibilityAsync_ParsesStudents()
    {
        var body = "[{\"studentId\":\"" + Guid.NewGuid() + "\",\"fullName\":\"Aytac\",\"email\":\"a@p.az\",\"status\":\"Enrolled\",\"officialScore\":93.5,\"isProvisional\":false,\"effectiveAbsences\":1,\"finalNotSubmitted\":false,\"recommendedType\":1,\"reason\":\"ok\"}]";

        var (students, error) = await ClientReturning(HttpStatusCode.OK, body).GetCohortEligibilityAsync(Guid.NewGuid());

        Assert.Null(error);
        var st = Assert.Single(students!);
        Assert.Equal(93.5m, st.OfficialScore);
        Assert.Equal(CertificateType.Diploma, st.RecommendedType);
    }

    private sealed class StubHandler(HttpResponseMessage response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(response);
    }
}
