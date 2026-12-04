using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using Pragma.Admin.Controllers;
using Pragma.Admin.Models;
using Pragma.Admin.Services;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Admin;
using Pragma.Application.DTOs.Announcements;
using Pragma.Application.DTOs.Categories;
using Pragma.Application.DTOs.Certificates;
using Pragma.Application.DTOs.Cohorts;
using Pragma.Application.DTOs.Courses;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Pragma.Infrastructure.Services;
using Xunit;

namespace Pragma.UnitTests;

public class AdminMvcAndApiTests
{
    private static string FindRepoRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current != null && !File.Exists(Path.Combine(current.FullName, "PragmaLMS.slnx")))
            current = current.Parent;
        return current?.FullName ?? throw new InvalidOperationException("Repository root (PragmaLMS.slnx) not found.");
    }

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
            .ReturnsAsync((newCohortId, (string?)null));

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
            .ReturnsAsync((true, (string?)null));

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

    private static Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary CreateTempData() =>
        new(new Microsoft.AspNetCore.Http.DefaultHttpContext(), Mock.Of<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>());

    [Fact]
    public async Task AdminCourses_EditGet_LoadsTranslationsAndShowsWarningWhenPublished()
    {
        var courseId = Guid.NewGuid();
        var catId = Guid.NewGuid();
        var apiMock = new Mock<IPragmaApiClient>();

        apiMock.Setup(a => a.GetCourseByIdAsync(courseId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CourseDetailDto(
                Id: courseId,
                Title: "C# Pro",
                Slug: "csharp-pro",
                ShortDescription: "Qısa AZ",
                Description: "Tam AZ",
                ThumbnailUrl: "https://example.com/img.png",
                Price: 99m,
                IsFree: false,
                Level: CourseLevel.Intermediate,
                Status: CourseStatus.Published,
                CategoryId: catId,
                CategoryName: "Backend",
                InstructorId: Guid.NewGuid(),
                InstructorName: "Teacher",
                AverageRating: 5,
                ReviewCount: 1,
                TotalEnrollments: 10,
                Modules: [],
                CreatedAtUtc: DateTime.UtcNow,
                Translations:
                [
                    new CourseTranslationDto("az", "C# Pro AZ", "Qısa AZ", "Tam AZ"),
                    new CourseTranslationDto("en", "C# Pro EN", "Short EN", "Desc EN"),
                    new CourseTranslationDto("ru", "C# Pro RU", "Кратко RU", "Опис RU")
                ]
            ));
        apiMock.Setup(a => a.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new CategoryDto(catId, "Backend", "backend", null, null, 1, 1)]);
        apiMock.Setup(a => a.GetCohortsAsync(courseId, null, null, 1, 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedResult<CohortSummaryDto>([], 0, 1, 20));

        var controller = new CoursesController(apiMock.Object) { TempData = CreateTempData() };
        var result = await controller.Edit(courseId);

        var viewResult = Assert.IsType<ViewResult>(result);
        var vm = Assert.IsType<EditCourseViewModel>(viewResult.Model);
        Assert.Equal("C# Pro AZ", vm.Title);
        Assert.Equal("C# Pro EN", vm.TitleEn);
        Assert.Equal("C# Pro RU", vm.TitleRu);
        Assert.True(vm.IsPublishedOrHasActiveCohorts);
        Assert.False(string.IsNullOrWhiteSpace(vm.EditWarningMessage));
    }

    [Fact]
    public async Task AdminCourses_EditGet_ZeroLevelAndDeliveryMode_NormalizesToDefaults()
    {
        var courseId = Guid.NewGuid();
        var catId = Guid.NewGuid();
        var apiMock = new Mock<IPragmaApiClient>();
        apiMock.Setup(a => a.GetCourseByIdAsync(courseId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CourseDetailDto(
                courseId,
                "Legacy Course",
                "legacy-course",
                null,
                null,
                null,
                0m,
                true,
                (CourseLevel)0,
                (CourseStatus)0,
                catId,
                "Backend",
                Guid.NewGuid(),
                "Instructor",
                0,
                0,
                0,
                [],
                DateTime.UtcNow,
                null,
                (DeliveryMode)0
            ));
        apiMock.Setup(a => a.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new CategoryDto(catId, "Backend", "backend", null, null, 1, 1)]);
        apiMock.Setup(a => a.GetCohortsAsync(courseId, null, null, 1, 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedResult<CohortSummaryDto>([], 0, 1, 20));

        var controller = new CoursesController(apiMock.Object) { TempData = CreateTempData() };
        var result = await controller.Edit(courseId);

        var viewResult = Assert.IsType<ViewResult>(result);
        var vm = Assert.IsType<EditCourseViewModel>(viewResult.Model);
        Assert.Equal(CourseLevel.Beginner, vm.Level);
        Assert.Equal(DeliveryMode.SelfPaced, vm.DeliveryMode);
        Assert.Equal(CourseStatus.Draft, vm.Status);
    }

    [Fact]
    public async Task AdminCourses_EditGetThenPost_ZeroLevelAndDeliveryMode_SavesNormalizedValuesAndRedirectsToDetails()
    {
        var courseId = Guid.NewGuid();
        var catId = Guid.NewGuid();
        var apiMock = new Mock<IPragmaApiClient>();
        apiMock.Setup(a => a.GetCourseByIdAsync(courseId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CourseDetailDto(
                courseId,
                "Legacy Course",
                "legacy-course",
                null,
                null,
                null,
                0m,
                true,
                (CourseLevel)0,
                (CourseStatus)0,
                catId,
                "Backend",
                Guid.NewGuid(),
                "Instructor",
                0,
                0,
                0,
                [],
                DateTime.UtcNow,
                null,
                (DeliveryMode)0
            ));
        apiMock.Setup(a => a.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new CategoryDto(catId, "Backend", "backend", null, null, 1, 1)]);
        apiMock.Setup(a => a.GetCohortsAsync(courseId, null, null, 1, 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedResult<CohortSummaryDto>([], 0, 1, 20));
        apiMock.Setup(a => a.UpdateCourseAsync(courseId, It.IsAny<UpdateCourseDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((true, (string?)null));

        var controller = new CoursesController(apiMock.Object) { TempData = CreateTempData() };
        var getResult = Assert.IsType<ViewResult>(await controller.Edit(courseId));
        var vm = Assert.IsType<EditCourseViewModel>(getResult.Model);
        vm.Title = "Legacy Course Updated";

        var postResult = await controller.Edit(courseId, vm);

        var redirect = Assert.IsType<RedirectToActionResult>(postResult);
        Assert.Equal(nameof(CoursesController.Details), redirect.ActionName);
        Assert.Equal(courseId, redirect.RouteValues?["id"]);
        apiMock.Verify(a => a.UpdateCourseAsync(
            courseId,
            It.Is<UpdateCourseDto>(d =>
                d.Title == "Legacy Course Updated" &&
                d.Level == CourseLevel.Beginner &&
                d.DeliveryMode == DeliveryMode.SelfPaced &&
                d.Status == CourseStatus.Draft),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void AdminForms_ValidationSummary_ShowsAllErrorsIncludingHiddenFields()
    {
        var repoRoot = FindRepoRoot();
        var views = new[]
        {
            Path.Combine(repoRoot, "src", "Pragma.Admin", "Views", "Courses", "Edit.cshtml"),
            Path.Combine(repoRoot, "src", "Pragma.Admin", "Views", "Announcements", "Create.cshtml"),
            Path.Combine(repoRoot, "src", "Pragma.Admin", "Views", "Cohorts", "Create.cshtml"),
            Path.Combine(repoRoot, "src", "Pragma.Admin", "Views", "Cohorts", "Edit.cshtml"),
            Path.Combine(repoRoot, "src", "Pragma.Admin", "Views", "Profile", "Index.cshtml")
        };

        foreach (var view in views)
        {
            var content = File.ReadAllText(view);
            Assert.DoesNotContain("asp-validation-summary=\"ModelOnly\"", content);
            Assert.Contains("asp-validation-summary=\"All\"", content);
        }
    }

    [Fact]
    public async Task AdminCourses_EditPost_NegativePriceAndInvalidThumbnail_ReturnsViewWithErrors()
    {
        var apiMock = new Mock<IPragmaApiClient>();
        apiMock.Setup(a => a.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var controller = new CoursesController(apiMock.Object) { TempData = CreateTempData() };
        var id = Guid.NewGuid();
        var vm = new EditCourseViewModel
        {
            Id = id,
            Title = "Test Course",
            CategoryId = Guid.NewGuid(),
            Price = -10m,
            IsFree = false,
            ThumbnailUrl = "ftp://invalid-url"
        };

        var result = await controller.Edit(id, vm);

        Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
        Assert.True(controller.ModelState.ContainsKey(nameof(EditCourseViewModel.Price)));
        Assert.True(controller.ModelState.ContainsKey(nameof(EditCourseViewModel.ThumbnailUrl)));
        apiMock.Verify(a => a.UpdateCourseAsync(It.IsAny<Guid>(), It.IsAny<UpdateCourseDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AdminCourses_EditPost_IsFreeTrue_SetsPriceZeroAndRedirectsToDetails()
    {
        var apiMock = new Mock<IPragmaApiClient>();
        apiMock.Setup(a => a.UpdateCourseAsync(It.IsAny<Guid>(), It.IsAny<UpdateCourseDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((true, (string?)null));

        var controller = new CoursesController(apiMock.Object) { TempData = CreateTempData() };
        var id = Guid.NewGuid();
        var vm = new EditCourseViewModel
        {
            Id = id,
            Title = "Updated Course",
            CategoryId = Guid.NewGuid(),
            Price = 50m,
            IsFree = true,
            ThumbnailUrl = "https://cdn.example.com/thumb.jpg",
            TitleEn = "Updated Course EN"
        };

        var result = await controller.Edit(id, vm);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(CoursesController.Details), redirect.ActionName);
        Assert.Equal(id, redirect.RouteValues?["id"]);
        Assert.True(controller.TempData.ContainsKey("Success"));
        apiMock.Verify(a => a.UpdateCourseAsync(
            id,
            It.Is<UpdateCourseDto>(d => d.Price == 0m && d.IsFree && d.Title == "Updated Course" && d.Translations!.Any(t => t.Language == "en")),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AdminCourses_EditPost_ApiFailure_ShowsSpecificApiErrorMessage()
    {
        var apiMock = new Mock<IPragmaApiClient>();
        apiMock.Setup(a => a.UpdateCourseAsync(It.IsAny<Guid>(), It.IsAny<UpdateCourseDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((false, "Fəsilsiz və ya dərssiz boş kurs dərc edilə bilməz."));
        apiMock.Setup(a => a.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var controller = new CoursesController(apiMock.Object) { TempData = CreateTempData() };
        var id = Guid.NewGuid();
        var vm = new EditCourseViewModel
        {
            Id = id,
            Title = "Course",
            CategoryId = Guid.NewGuid(),
            Price = 10m
        };

        var result = await controller.Edit(id, vm);

        Assert.IsType<ViewResult>(result);
        Assert.Equal("Fəsilsiz və ya dərssiz boş kurs dərc edilə bilməz.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task AdminAnnouncements_CreateCohortWithoutCohortId_ReturnsModelError()
    {
        var apiMock = new Mock<IPragmaApiClient>();
        apiMock.Setup(a => a.GetCohortsAsync(null, null, null, 1, 100, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedResult<CohortSummaryDto>([], 0, 1, 100));

        var controller = new AnnouncementsController(apiMock.Object) { TempData = CreateTempData() };
        var vm = new CreateAnnouncementViewModel
        {
            Title = "Qrup Elanı",
            Content = "Mətn",
            Scope = "Cohort",
            CohortId = null
        };

        var result = await controller.Create(vm);

        Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
        Assert.True(controller.ModelState.ContainsKey(nameof(CreateAnnouncementViewModel.CohortId)));
        apiMock.Verify(a => a.CreateAnnouncementAsync(It.IsAny<CreateAnnouncementDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AdminAnnouncements_CreateGlobal_CallsApiAndRedirects()
    {
        var apiMock = new Mock<IPragmaApiClient>();
        apiMock.Setup(a => a.CreateAnnouncementAsync(It.IsAny<CreateAnnouncementDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((new AnnouncementDto(Guid.NewGuid(), "Qlobal Elan", "Mətn", Guid.NewGuid(), "Admin", null, null, true, DateTime.UtcNow), (string?)null));

        var controller = new AnnouncementsController(apiMock.Object) { TempData = CreateTempData() };
        var vm = new CreateAnnouncementViewModel
        {
            Title = "Qlobal Elan",
            Content = "Mətn",
            Scope = "Global",
            CohortId = Guid.NewGuid(),
            IsPinned = true
        };

        var result = await controller.Create(vm);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AnnouncementsController.Index), redirect.ActionName);
        Assert.True(controller.TempData.ContainsKey("Success"));
        apiMock.Verify(a => a.CreateAnnouncementAsync(
            It.Is<CreateAnnouncementDto>(d => d.CohortId == null && d.IsPinned && d.Title == "Qlobal Elan"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AdminAnnouncements_Delete_CallsApiAndSetsSuccess()
    {
        var id = Guid.NewGuid();
        var apiMock = new Mock<IPragmaApiClient>();
        apiMock.Setup(a => a.DeleteAnnouncementAsync(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((true, (string?)null));

        var controller = new AnnouncementsController(apiMock.Object) { TempData = CreateTempData() };
        var result = await controller.Delete(id);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AnnouncementsController.Index), redirect.ActionName);
        Assert.True(controller.TempData.ContainsKey("Success"));
    }

    [Fact]
    public async Task AdminAudit_InvalidDateRange_ReturnsErrorWithoutCallingApi()
    {
        var apiMock = new Mock<IPragmaApiClient>();
        var controller = new AuditController(apiMock.Object);

        var result = await controller.Index(
            actionFilter: null,
            fromDate: new DateTime(2026, 11, 20),
            toDate: new DateTime(2026, 11, 10),
            user: null);

        var viewResult = Assert.IsType<ViewResult>(result);
        var vm = Assert.IsType<AuditLogListViewModel>(viewResult.Model);
        Assert.False(string.IsNullOrWhiteSpace(vm.DateRangeError));
        apiMock.Verify(a => a.GetAuditLogsAsync(
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task AuditLogService_FiltersByActionDateRangeAndUser_WithPagination()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"AuditFilterDb_{Guid.NewGuid()}")
            .Options;
        await using var db = new AppDbContext(options);

        var targetUserId = Guid.NewGuid();
        db.AuditLogs.AddRange(
            new AuditLog { UserId = targetUserId, UserEmail = "admin@pragma.edu.az", Action = "CourseUpdated", EntityName = "Course", EntityId = "1", Details = "d1" },
            new AuditLog { UserId = targetUserId, UserEmail = "admin@pragma.edu.az", Action = "CourseUpdated", EntityName = "Course", EntityId = "2", Details = "d2" },
            new AuditLog { UserId = Guid.NewGuid(), UserEmail = "other@pragma.edu.az", Action = "CourseUpdated", EntityName = "Course", EntityId = "3", Details = "d3" },
            new AuditLog { UserId = targetUserId, UserEmail = "admin@pragma.edu.az", Action = "Login", EntityName = "User", EntityId = "4", Details = "d4" }
        );
        await db.SaveChangesAsync();

        var service = new AuditLogService(db);
        var now = DateTime.UtcNow;
        var filtered = await service.GetAuditLogsAsync(
            pageNumber: 1,
            pageSize: 1,
            actionFilter: "CourseUpdated",
            fromUtc: now.AddMinutes(-5),
            toUtc: now.AddMinutes(5),
            userFilter: "admin@pragma.edu.az");

        Assert.Equal(2, filtered.TotalCount);
        Assert.Single(filtered.Items);

        var futureFiltered = await service.GetAuditLogsAsync(
            pageNumber: 1,
            pageSize: 10,
            actionFilter: "CourseUpdated",
            fromUtc: now.AddDays(1),
            toUtc: now.AddDays(2),
            userFilter: "admin@pragma.edu.az");

        Assert.Equal(0, futureFiltered.TotalCount);
        Assert.Empty(futureFiltered.Items);
    }

    [Fact]
    public async Task AdminAudit_DefaultIndex_DoesNotPassIndexAsActionFilter()
    {
        var apiMock = new Mock<IPragmaApiClient>();
        apiMock.Setup(a => a.GetAuditLogsAsync(1, 25, null, null, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedResult<AuditLogDto>([], 0, 1, 25));

        var controller = new AuditController(apiMock.Object);
        var result = await controller.Index();

        var viewResult = Assert.IsType<ViewResult>(result);
        var vm = Assert.IsType<AuditLogListViewModel>(viewResult.Model);
        Assert.Null(vm.Action);
        apiMock.Verify(a => a.GetAuditLogsAsync(1, 25, null, null, null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void AdminAccount_LogoutPost_HasActionNameLogoutAndAntiforgery()
    {
        var method = typeof(AccountController).GetMethod(nameof(AccountController.LogoutPost));
        Assert.NotNull(method);
        var actionNameAttr = method!.GetCustomAttribute<ActionNameAttribute>();
        Assert.NotNull(actionNameAttr);
        Assert.Equal("Logout", actionNameAttr!.Name);
        Assert.NotNull(method.GetCustomAttribute<HttpPostAttribute>());
        Assert.NotNull(method.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
    }

    [Fact]
    public async Task AnnouncementService_StudentQueryingUnenrolledCohortId_ReturnsForbidden()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"AnnIdorDb_{Guid.NewGuid()}")
            .Options;
        await using var db = new AppDbContext(options);

        var otherCohortId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        db.Announcements.Add(new Announcement
        {
            Title = "Secret Cohort Only",
            Content = "Secret",
            AuthorId = Guid.NewGuid(),
            CohortId = otherCohortId
        });
        await db.SaveChangesAsync();

        var service = new Pragma.Application.Services.AnnouncementService(
            db,
            Mock.Of<INotificationService>(),
            Mock.Of<IUserLookupService>(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Pragma.Application.Services.AnnouncementService>.Instance);

        var result = await service.GetAnnouncementsAsync(
            cohortId: otherCohortId,
            currentUserId: studentId,
            isAdminOrTeacher: false);

        Assert.False(result.IsSuccess);
        Assert.Equal("Announcement.Forbidden", result.Error.Code);
    }
}
