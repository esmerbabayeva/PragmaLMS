extern alias AdminApp;

using System.Net;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using AdminApp::Pragma.Admin;
using AdminApp::Pragma.Admin.Services;
using AdminApp::Pragma.Admin.Models;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Categories;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.IntegrationTests;

public class AdminMvcWebApplicationFactory : WebApplicationFactory<AdminAppMarker>
{
    public Mock<IPragmaApiClient> ApiClientMock { get; } = new();

    public AdminMvcWebApplicationFactory()
    {
        ApiClientMock
            .Setup(x => x.LoginDetailedAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async (string email, string password, CancellationToken ct) =>
            {
                var auth = await ApiClientMock.Object.LoginAsync(email, password, ct);
                return new ApiLoginOutcome(auth, auth == null ? 401 : 200);
            });
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureTestServices(services =>
        {
            var descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(IPragmaApiClient));
            if (descriptor != null)
            {
                services.Remove(descriptor);
            }
            services.AddSingleton(ApiClientMock.Object);
        });
    }
}

public class AdminMvcIntegrationTests : IClassFixture<AdminMvcWebApplicationFactory>
{
    private readonly AdminMvcWebApplicationFactory _factory;

    public AdminMvcIntegrationTests(AdminMvcWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private static string ExtractAntiForgeryToken(string html)
    {
        var match = Regex.Match(html, @"name=""__RequestVerificationToken""\s+type=""hidden""\s+value=""([^""]+)""");
        if (!match.Success)
        {
            match = Regex.Match(html, @"value=""([^""]+)""\s+name=""__RequestVerificationToken""");
        }
        if (!match.Success)
        {
            throw new InvalidOperationException("Anti-forgery token not found in HTML response.");
        }
        return match.Groups[1].Value;
    }

    [Fact]
    public async Task Scenario1_UnauthenticatedGet_RedirectsToLogin()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync("/Courses");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location?.ToString().Should().Contain("/Account/Login");
    }

    [Fact]
    public async Task Scenario2_NonAdminRole_CannotAccessAdminOrLogin()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        // 1. GET Login page for Antiforgery token
        var getLogin = await client.GetAsync("/Account/Login");
        getLogin.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await getLogin.Content.ReadAsStringAsync();
        var token = ExtractAntiForgeryToken(html);

        // 2. Mock API client to return Teacher role (not Admin)
        var testPassword = $"TestPw!{Guid.NewGuid():N}1a";
        _factory.ApiClientMock.Setup(x => x.LoginAsync("teacher@pragma.edu.az", testPassword, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthResponseDto(
                "fake-teacher-jwt",
                120,
                new UserDto(
                    Guid.NewGuid(),
                    "teacher@pragma.edu.az",
                    "Teacher",
                    "User",
                    "Teacher User",
                    null,
                    [UserRoles.Teacher]
                )
            ));

        // 3. POST login
        var postContent = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = "teacher@pragma.edu.az",
            ["Password"] = testPassword,
            ["__RequestVerificationToken"] = token
        });

        var postLogin = await client.PostAsync("/Account/Login", postContent);
        postLogin.StatusCode.Should().Be(HttpStatusCode.OK); // Re-renders Login view with error
        var postHtml = await postLogin.Content.ReadAsStringAsync();
        WebUtility.HtmlDecode(postHtml).Should().Contain("Bu panelə daxil olmaq üçün yalnız Admin hüququnuz olmalıdır.");

        // 4. Verification that protected page still redirects to login
        var getProtected = await client.GetAsync("/Courses");
        getProtected.StatusCode.Should().Be(HttpStatusCode.Redirect);
        getProtected.Headers.Location?.ToString().Should().Contain("/Account/Login");
    }

    [Fact]
    public async Task Scenario3_PostWithoutAntiforgeryToken_Returns400BadRequest()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        // 1. Authenticate as Admin first
        var getLogin = await client.GetAsync("/Account/Login");
        var html = await getLogin.Content.ReadAsStringAsync();
        var token = ExtractAntiForgeryToken(html);

        _factory.ApiClientMock.Setup(x => x.LoginAsync("admin@pragma.edu.az", "AdminPass123!", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthResponseDto(
                "fake-admin-jwt",
                120,
                new UserDto(
                    Guid.NewGuid(),
                    "admin@pragma.edu.az",
                    "Admin",
                    "Super",
                    "Admin Super",
                    null,
                    [UserRoles.Admin]
                )
            ));

        var loginContent = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = "admin@pragma.edu.az",
            ["Password"] = "AdminPass123!",
            ["__RequestVerificationToken"] = token
        });
        var loginResponse = await client.PostAsync("/Account/Login", loginContent);
        loginResponse.StatusCode.Should().Be(HttpStatusCode.Redirect); // Successfully authenticated!

        // 2. Now attempt POST without antiforgery token
        var postWithoutToken = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Name"] = "Category Without Token"
        });

        var response = await client.PostAsync("/Categories/Create", postWithoutToken);

        // AutoValidateAntiforgeryTokenAttribute MUST return 400 Bad Request
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Scenario4_ValidTokenAndAdminCookie_PostSucceeds()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        // 1. Authenticate as Admin
        var getLogin = await client.GetAsync("/Account/Login");
        var loginHtml = await getLogin.Content.ReadAsStringAsync();
        var loginToken = ExtractAntiForgeryToken(loginHtml);

        _factory.ApiClientMock.Setup(x => x.LoginAsync("admin@pragma.edu.az", "AdminPass123!", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthResponseDto(
                "fake-admin-jwt",
                120,
                new UserDto(
                    Guid.NewGuid(),
                    "admin@pragma.edu.az",
                    "Admin",
                    "Super",
                    "Admin Super",
                    null,
                    [UserRoles.Admin]
                )
            ));

        var loginContent = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = "admin@pragma.edu.az",
            ["Password"] = "AdminPass123!",
            ["__RequestVerificationToken"] = loginToken
        });
        var loginResponse = await client.PostAsync("/Account/Login", loginContent);
        loginResponse.StatusCode.Should().Be(HttpStatusCode.Redirect);

        // 2. GET Categories page to get antiforgery token for Create
        _factory.ApiClientMock.Setup(x => x.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var getCategories = await client.GetAsync("/Categories");
        var categoriesHtml = await getCategories.Content.ReadAsStringAsync();
        getCategories.StatusCode.Should().Be(HttpStatusCode.OK, because: categoriesHtml);
        var createToken = ExtractAntiForgeryToken(categoriesHtml);

        // 3. Setup mock for CreateCategoryAsync
        _factory.ApiClientMock.Setup(x => x.CreateCategoryAsync(It.IsAny<CreateCategoryDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((true, (string?)null));

        var validPost = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Name"] = "Proqramlaşdırma",
            ["NameEn"] = "Programming",
            ["NameRu"] = "Программирование",
            ["SortOrder"] = "1",
            ["__RequestVerificationToken"] = createToken
        });

        var createResponse = await client.PostAsync("/Categories/Create", validPost);

        // Successfully created -> redirects back to Categories Index
        createResponse.StatusCode.Should().Be(HttpStatusCode.Redirect);
        createResponse.Headers.Location?.ToString().Should().Be("/Categories");
        _factory.ApiClientMock.Verify(x => x.CreateCategoryAsync(It.IsAny<CreateCategoryDto>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}

public class AdminMvcRegressionIntegrationTests : IClassFixture<AdminMvcWebApplicationFactory>
{
    private readonly AdminMvcWebApplicationFactory _factory;

    public AdminMvcRegressionIntegrationTests(AdminMvcWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private static string ExtractAntiForgeryToken(string html)
    {
        var match = Regex.Match(html, @"name=""__RequestVerificationToken""\s+type=""hidden""\s+value=""([^""]+)""");
        if (!match.Success)
        {
            match = Regex.Match(html, @"value=""([^""]+)""\s+name=""__RequestVerificationToken""");
        }
        return match.Groups[1].Value;
    }

    [Fact]
    public async Task Scenario5_RegressionTests_PrefixBinding_CohortsViewRender_And_PostLogout()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        // Authenticate as Admin
        var getLogin = await client.GetAsync("/Account/Login");
        var loginHtml = await getLogin.Content.ReadAsStringAsync();
        var loginToken = ExtractAntiForgeryToken(loginHtml);

        _factory.ApiClientMock.Setup(x => x.LoginAsync("admin@pragma.edu.az", "AdminPass123!", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthResponseDto(
                "fake-admin-jwt",
                120,
                new UserDto(Guid.NewGuid(), "admin@pragma.edu.az", "Admin", "Super", "Admin Super", null, [UserRoles.Admin])
            ));

        var loginRes = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = "admin@pragma.edu.az",
            ["Password"] = "AdminPass123!",
            ["__RequestVerificationToken"] = loginToken
        }));
        loginRes.StatusCode.Should().Be(HttpStatusCode.Redirect);

        // 1. Cohorts/Create GET must render 200 OK (no ViewBag RuntimeBinderException 500)
        _factory.ApiClientMock.Setup(x => x.GetCoursesAsync(null, 1, 100, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Pragma.Application.Common.PagedResult<Pragma.Application.DTOs.Courses.CourseSummaryDto>([], 0, 1, 100));
        _factory.ApiClientMock.Setup(x => x.GetUsersAsync(null, UserRoles.Teacher, 1, 100, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Pragma.Application.Common.PagedResult<Pragma.Application.DTOs.Admin.AdminUserListItemDto>([], 0, 1, 100));

        var cohortsCreateRes = await client.GetAsync("/Cohorts/Create");
        cohortsCreateRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // 2. Categories/Create with browser NewCategory.* prefix
        _factory.ApiClientMock.Setup(x => x.GetCategoriesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _factory.ApiClientMock.Setup(x => x.CreateCategoryAsync(It.IsAny<CreateCategoryDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((true, (string?)null));
        var catHtml = await (await client.GetAsync("/Categories")).Content.ReadAsStringAsync();
        var catToken = ExtractAntiForgeryToken(catHtml);

        var catPrefixRes = await client.PostAsync("/Categories/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["NewCategory.Name"] = "UI Prefix Cat",
            ["NewCategory.SortOrder"] = "5",
            ["__RequestVerificationToken"] = catToken
        }));
        catPrefixRes.StatusCode.Should().Be(HttpStatusCode.Redirect);
        _factory.ApiClientMock.Verify(x => x.CreateCategoryAsync(It.Is<CreateCategoryDto>(c => c.Name == "UI Prefix Cat"), It.IsAny<CancellationToken>()), Times.Once);

        // 3. Courses/Create with browser NewCourse.* prefix
        _factory.ApiClientMock.Setup(x => x.GetCoursesAsync(null, 1, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Pragma.Application.Common.PagedResult<Pragma.Application.DTOs.Courses.CourseSummaryDto>([], 0, 1, 50));
        _factory.ApiClientMock.Setup(x => x.CreateCourseAsync(It.IsAny<Pragma.Application.DTOs.Courses.CreateCourseDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Guid.NewGuid());
        var courseHtml = await (await client.GetAsync("/Courses")).Content.ReadAsStringAsync();
        var courseToken = ExtractAntiForgeryToken(courseHtml);

        var coursePrefixRes = await client.PostAsync("/Courses/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["NewCourse.Title"] = "Prefix Course",
            ["NewCourse.CategoryId"] = Guid.NewGuid().ToString(),
            ["NewCourse.Level"] = "Beginner",
            ["NewCourse.Price"] = "0",
            ["NewCourse.IsFree"] = "true",
            ["__RequestVerificationToken"] = courseToken
        }));
        coursePrefixRes.StatusCode.Should().Be(HttpStatusCode.Redirect);
        _factory.ApiClientMock.Verify(x => x.CreateCourseAsync(It.Is<Pragma.Application.DTOs.Courses.CreateCourseDto>(c => c.Title == "Prefix Course"), It.IsAny<CancellationToken>()), Times.Once);

        // 4. POST /Account/Logout must succeed (not 405 MethodNotAllowed)
        var logoutRes = await client.PostAsync("/Account/Logout", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = courseToken
        }));
        logoutRes.StatusCode.Should().Be(HttpStatusCode.Redirect);
        logoutRes.Headers.Location?.ToString().Should().Contain("/Account/Login");
    }
}
