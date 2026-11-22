using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Pragma.Admin.Controllers;
using Pragma.Admin.Models;
using Pragma.Admin.Services;
using Pragma.Application.Common;
using Pragma.Application.DTOs.Admin;
using Pragma.Application.DTOs.Certificates;
using Pragma.Application.DTOs.Cohorts;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.UnitTests;

public class AdminMvcAndApiTests
{
    [Fact]
    public async Task AdminCohorts_CreateWithInvalidWeightSum_ReturnsModelError()
    {
        var apiClientMock = new Mock<IPragmaApiClient>();
        var controller = new CohortsController(apiClientMock.Object);
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
            new Microsoft.AspNetCore.Http.DefaultHttpContext(),
            Mock.Of<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>()
        );

        var vm = new CreateCohortViewModel
        {
            Name = "FS-2026-InvalidWeights",
            CourseId = Guid.NewGuid(),
            TeacherId = Guid.NewGuid(),
            StartDate = DateTime.UtcNow.Date,
            QuizWeight = 30m,
            MiniProjectWeight = 30m,
            FinalWeight = 30m // Cəmi 90% (100% deyil)
        };

        var result = await controller.Create(vm);

        var viewResult = Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
        Assert.True(controller.ModelState.ContainsKey(string.Empty));
        apiClientMock.Verify(a => a.CreateCohortAsync(It.IsAny<CreateCohortDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AdminCohorts_CreateWithValidWeights_CallsApiAndRedirects()
    {
        var apiClientMock = new Mock<IPragmaApiClient>();
        var newCohortId = Guid.NewGuid();
        apiClientMock.Setup(a => a.CreateCohortAsync(It.IsAny<CreateCohortDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(newCohortId);

        var controller = new CohortsController(apiClientMock.Object);
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
            new Microsoft.AspNetCore.Http.DefaultHttpContext(),
            Mock.Of<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>()
        );

        var vm = new CreateCohortViewModel
        {
            Name = "FS-2026-ValidWeights",
            CourseId = Guid.NewGuid(),
            TeacherId = Guid.NewGuid(),
            StartDate = DateTime.UtcNow.Date,
            QuizWeight = 30m,
            MiniProjectWeight = 30m,
            FinalWeight = 40m // Cəmi 100%
        };

        var result = await controller.Create(vm);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(CohortsController.Details), redirect.ActionName);
        Assert.Equal(newCohortId, redirect.RouteValues?["id"]);
        apiClientMock.Verify(a => a.CreateCohortAsync(It.Is<CreateCohortDto>(d => d.QuizWeight == 30m && d.MiniProjectWeight == 30m && d.FinalWeight == 40m), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AdminCertificates_RevokeWithValidReason_CallsApiAndSetsSuccess()
    {
        var apiClientMock = new Mock<IPragmaApiClient>();
        apiClientMock.Setup(a => a.RevokeCertificateAsync("PRAGMA-2026-TEST", "Akademik pozuntu", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var controller = new CertificatesController(apiClientMock.Object);
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
            new Microsoft.AspNetCore.Http.DefaultHttpContext(),
            Mock.Of<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>()
        );

        var vm = new RevokeCertificateViewModel
        {
            CertificateCode = "PRAGMA-2026-TEST",
            Reason = "Akademik pozuntu"
        };

        var result = await controller.Revoke(vm);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(CertificatesController.Index), redirect.ActionName);
        Assert.True(controller.TempData.ContainsKey("Success"));
        apiClientMock.Verify(a => a.RevokeCertificateAsync("PRAGMA-2026-TEST", "Akademik pozuntu", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AdminUsers_AssignRoles_EmptyRoles_ReturnsError()
    {
        var apiClientMock = new Mock<IPragmaApiClient>();
        var controller = new UsersController(apiClientMock.Object);
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
            new Microsoft.AspNetCore.Http.DefaultHttpContext(),
            Mock.Of<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>()
        );

        var result = await controller.AssignRoles(Guid.NewGuid(), new List<string>());

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(UsersController.Index), redirect.ActionName);
        Assert.True(controller.TempData.ContainsKey("Error"));
        apiClientMock.Verify(a => a.AssignUserRolesAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void AdminControllers_AllPostActions_MustHaveAntiForgeryTokenAttribute()
    {
        var adminAssembly = typeof(CoursesController).Assembly;
        var controllerTypes = adminAssembly.GetTypes()
            .Where(t => typeof(Controller).IsAssignableFrom(t) && !t.IsAbstract)
            .ToList();

        foreach (var controller in controllerTypes)
        {
            var postActions = controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(m => m.GetCustomAttributes(typeof(HttpPostAttribute), true).Any())
                .ToList();

            foreach (var action in postActions)
            {
                var hasAntiforgery = action.GetCustomAttributes(typeof(ValidateAntiForgeryTokenAttribute), true).Any() ||
                                     action.GetCustomAttributes(typeof(AutoValidateAntiforgeryTokenAttribute), true).Any() ||
                                     controller.GetCustomAttributes(typeof(AutoValidateAntiforgeryTokenAttribute), true).Any();

                Assert.True(hasAntiforgery, $"{controller.Name}.{action.Name} POST metodu [ValidateAntiForgeryToken] və ya [AutoValidateAntiforgeryToken] ilə qorunmalıdır.");
            }
        }
    }

    [Fact]
    public void AdminControllers_MustRequireAdminRole_ExceptAccount()
    {
        var adminAssembly = typeof(CoursesController).Assembly;
        var controllerTypes = adminAssembly.GetTypes()
            .Where(t => typeof(Controller).IsAssignableFrom(t) && !t.IsAbstract)
            .ToList();

        foreach (var controller in controllerTypes)
        {
            if (controller == typeof(AccountController)) continue;

            var authAttr = controller.GetCustomAttribute<AuthorizeAttribute>(true);
            Assert.NotNull(authAttr);
            Assert.Equal(UserRoles.Admin, authAttr.Roles);
        }
    }
}
