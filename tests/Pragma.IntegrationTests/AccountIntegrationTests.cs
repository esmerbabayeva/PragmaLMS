extern alias AdminApp;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using AdminApp::Pragma.Admin.Services;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Account;
using Pragma.Application.DTOs.Auth;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.IntegrationTests;

public class AccountIntegrationTestsFactory : CustomWebApplicationFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureServices(services =>
        {
            services.AddSingleton<IEmailSender, TestEmailSender>();
        });
    }
}

public class AccountIntegrationTests : IClassFixture<AccountIntegrationTestsFactory>
{
    private readonly AccountIntegrationTestsFactory _factory;
    private readonly HttpClient _client;

    public AccountIntegrationTests(AccountIntegrationTestsFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private static string NewRuntimePassword(string suffix = "1a!") => $"TestPw!{Guid.NewGuid():N}{suffix}";

    private async Task<(AuthResponseDto Auth, string Password)> RegisterFreshStudentAsync()
    {
        var email = $"acc_{Guid.NewGuid():N}@pragma.az";
        var pw = NewRuntimePassword();
        var regRes = await _client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequestDto(
            FirstName: "Elmir",
            LastName: "Məmmədov",
            Email: email,
            Password: pw,
            ConfirmPassword: pw,
            Role: UserRoles.Student));

        regRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = await regRes.Content.ReadFromJsonAsync<AuthResponseDto>();
        auth.Should().NotBeNull();
        return (auth!, pw);
    }

    private HttpClient CreateAuthedClient(string accessToken)
    {
        var c = _factory.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return c;
    }

    [Fact]
    public async Task AnonymousRequests_ToAccountEndpoints_Return401()
    {
        var anonClient = _factory.CreateClient();

        (await anonClient.GetAsync("/api/v1/account/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anonClient.PutAsJsonAsync("/api/v1/account/profile", new UpdateProfileRequest("A", "B", null, null))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anonClient.PutAsJsonAsync("/api/v1/account/email", new ChangeEmailRequest("x", "a@b.c"))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anonClient.PutAsJsonAsync("/api/v1/account/password", new ChangePasswordRequest("x", "y", "y"))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anonClient.PutAsJsonAsync("/api/v1/account/preferences", new UpdatePreferencesRequest("az", "dark"))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anonClient.PostAsync("/api/v1/account/logout-all", null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task UpdateProfile_UpdatesFields_AndIgnoresIdorAndMassAssignment()
    {
        var (userA, _) = await RegisterFreshStudentAsync();
        var (userB, _) = await RegisterFreshStudentAsync();

        using var clientA = CreateAuthedClient(userA.AccessToken);

        // Body-də başqasının userId-si, rol və e-poçt göndərilsə belə ignore olunmalıdır
        var maliciousPayload = new
        {
            userId = userB.User.Id,
            firstName = "Yenilənmiş",
            lastName = "Ad",
            phoneNumber = "+994501112233",
            bio = "Mən backend öyrənirəm.",
            email = "hacked@pragma.edu.az",
            roles = new[] { UserRoles.Admin },
            isPro = true
        };

        var updateRes = await clientA.PutAsJsonAsync("/api/v1/account/profile", maliciousPayload);
        updateRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var rawJson = await updateRes.Content.ReadAsStringAsync();
        rawJson.Should().NotContainEquivalentOf("passwordHash");
        rawJson.Should().NotContainEquivalentOf("securityStamp");

        var updatedA = await updateRes.Content.ReadFromJsonAsync<AccountProfileDto>();
        updatedA.Should().NotBeNull();
        updatedA!.Id.Should().Be(userA.User.Id);
        updatedA.FirstName.Should().Be("Yenilənmiş");
        updatedA.LastName.Should().Be("Ad");
        updatedA.PhoneNumber.Should().Be("+994501112233");
        updatedA.Bio.Should().Be("Mən backend öyrənirəm.");
        updatedA.Email.Should().Be(userA.User.Email); // e-poçt dəyişməyib
        updatedA.Roles.Should().BeEquivalentTo([UserRoles.Student]); // rol dəyişməyib
        updatedA.IsPro.Should().BeFalse();

        // User B-nin profili toxunulmaz qalmalıdır
        using var clientB = CreateAuthedClient(userB.AccessToken);
        var profileB = await clientB.GetFromJsonAsync<AccountProfileDto>("/api/v1/account/me");
        profileB!.FirstName.Should().Be("Elmir");
    }

    [Fact]
    public async Task ChangePassword_ValidationAndRefreshTokenRevocation_WorksEndToEnd()
    {
        var (auth, currentPw) = await RegisterFreshStudentAsync();
        using var client = CreateAuthedClient(auth.AccessToken);

        // 1. Səhv cari parol -> 400
        var newPw = NewRuntimePassword("2b@");
        var wrongCurRes = await client.PutAsJsonAsync("/api/v1/account/password",
            new ChangePasswordRequest(NewRuntimePassword("Wrong!"), newPw, newPw));
        wrongCurRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 2. Zəif parol -> 400
        var weakRes = await client.PutAsJsonAsync("/api/v1/account/password",
            new ChangePasswordRequest(currentPw, "weak123", "weak123"));
        weakRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 3. Köhnə ilə eyni -> 400
        var sameRes = await client.PutAsJsonAsync("/api/v1/account/password",
            new ChangePasswordRequest(currentPw, currentPw, currentPw));
        sameRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 4. Uğurlu parol dəyişmə -> 200
        var okRes = await client.PutAsJsonAsync("/api/v1/account/password",
            new ChangePasswordRequest(currentPw, newPw, newPw));
        okRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // 5. Köhnə refresh token ləğv edilmiş olmalıdır -> 401
        var refreshRes = await _client.PostAsJsonAsync("/api/v1/auth/refresh",
            new RefreshTokenRequestDto(auth.RefreshToken));
        refreshRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 6. Köhnə parol ilə giriş uğursuz, yeni parol ilə uğurlu olmalıdır
        var oldLogin = await _client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequestDto(auth.User.Email, currentPw));
        oldLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var newLogin = await _client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequestDto(auth.User.Email, newPw));
        newLogin.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task LogoutAllDevices_RevokesRefreshToken()
    {
        var (auth, _) = await RegisterFreshStudentAsync();
        using var client = CreateAuthedClient(auth.AccessToken);

        var res = await client.PostAsync("/api/v1/account/logout-all", null);
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        var refreshRes = await _client.PostAsJsonAsync("/api/v1/auth/refresh",
            new RefreshTokenRequestDto(auth.RefreshToken));
        refreshRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ChangeEmail_WithConfirmationLink_UpdatesEmailAndUsernameAndRevokesTokens()
    {
        var (userA, pwA) = await RegisterFreshStudentAsync();
        var (userB, _) = await RegisterFreshStudentAsync();
        using var clientA = CreateAuthedClient(userA.AccessToken);

        // 1. Mövcud e-poçtla dəyişmə cəhdi -> 409 Conflict
        var dupRes = await clientA.PutAsJsonAsync("/api/v1/account/email",
            new ChangeEmailRequest(pwA, userB.User.Email));
        dupRes.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // 2. Yeni unikal e-poçt -> təsdiq linki göndərilir
        var newEmail = $"confirmed_{Guid.NewGuid():N}@pragma.az";
        var reqRes = await clientA.PutAsJsonAsync("/api/v1/account/email",
            new ChangeEmailRequest(pwA, newEmail));
        reqRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var initiated = await reqRes.Content.ReadFromJsonAsync<EmailChangeInitiatedDto>();
        initiated.Should().NotBeNull();
        initiated!.ConfirmationSent.Should().BeTrue();

        // Təsdiq linkindən əvvəl e-poçt hələ dəyişməyib
        var beforeMe = await clientA.GetFromJsonAsync<AccountProfileDto>("/api/v1/account/me");
        beforeMe!.Email.Should().Be(userA.User.Email);

        string? confirmUrl = null;
        lock (TestEmailSender.SentEmails)
        {
            var sent = TestEmailSender.SentEmails.LastOrDefault(e => e.To == newEmail);
            sent.Should().NotBeNull();
            var match = Regex.Match(sent.Body, @"href=""([^""]+confirm-email[^""]+)""");
            match.Success.Should().BeTrue();
            confirmUrl = WebUtility.HtmlDecode(match.Groups[1].Value);
        }

        // Link üzrə path + query çıxarırıq və JSON accept ilə təsdiqləyirik
        var uri = new Uri(confirmUrl!);
        var confirmReq = new HttpRequestMessage(HttpMethod.Get, uri.PathAndQuery);
        confirmReq.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        var confirmRes = await _client.SendAsync(confirmReq);
        confirmRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // Köhnə refresh token ləğv edilib
        var refreshRes = await _client.PostAsJsonAsync("/api/v1/auth/refresh",
            new RefreshTokenRequestDto(userA.RefreshToken));
        refreshRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Yeni e-poçtla giriş uğurludur və /me yeni e-poçtu qaytarır
        var loginRes = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(newEmail, pwA));
        loginRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var newAuth = await loginRes.Content.ReadFromJsonAsync<AuthResponseDto>();
        newAuth!.User.Email.Should().Be(newEmail);
    }

    [Fact]
    public async Task Preferences_PersistsInDatabase_AndValidatesAllowedValues()
    {
        var (auth, _) = await RegisterFreshStudentAsync();
        using var client = CreateAuthedClient(auth.AccessToken);

        var invalidRes = await client.PutAsJsonAsync("/api/v1/account/preferences",
            new UpdatePreferencesRequest("fr", "dark"));
        invalidRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var okRes = await client.PutAsJsonAsync("/api/v1/account/preferences",
            new UpdatePreferencesRequest("en", "system", false, true, 45, true, 1.5m, true, false));
        okRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var prefs = await client.GetFromJsonAsync<AccountPreferencesDto>("/api/v1/account/preferences");
        prefs!.PreferredLanguage.Should().Be("en");
        prefs.ThemePreference.Should().Be("system");
        prefs.NotifyAnnouncements.Should().BeFalse();
        prefs.NotifyGradesAndReviews.Should().BeTrue();
        prefs.DailyGoalMinutes.Should().Be(45);
        prefs.AutoPlayNextLesson.Should().BeTrue();
        prefs.DefaultPlaybackSpeed.Should().Be(1.5m);
        prefs.IsProfilePublic.Should().BeTrue();
        prefs.ShowProgressOnProfile.Should().BeFalse();

        var me = await client.GetFromJsonAsync<AccountProfileDto>("/api/v1/account/me");
        me!.PreferredLanguage.Should().Be("en");
        me.ThemePreference.Should().Be("system");
        me.DailyGoalMinutes.Should().Be(45);
        me.AutoPlayNextLesson.Should().BeTrue();
        me.DefaultPlaybackSpeed.Should().Be(1.5m);
    }

    [Fact]
    public async Task LogoutOtherDevices_RevokesOtherDevice_AndKeepsCurrentSessionAlive()
    {
        var (device1, pw) = await RegisterFreshStudentAsync();
        var login2Res = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(device1.User.Email, pw));
        login2Res.StatusCode.Should().Be(HttpStatusCode.OK);
        var device2 = await login2Res.Content.ReadFromJsonAsync<AuthResponseDto>();

        using var client1 = CreateAuthedClient(device1.AccessToken);
        var res = await client1.PostAsJsonAsync("/api/v1/account/logout-other-devices",
            new LogoutOtherDevicesRequest(device1.RefreshToken));
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await res.Content.ReadFromJsonAsync<ChangePasswordResultDto>();
        result.Should().NotBeNull();
        result!.RefreshToken.Should().NotBeNullOrWhiteSpace();

        // Device 2 refresh token ləğv edilməlidir
        var refresh2 = await _client.PostAsJsonAsync("/api/v1/auth/refresh",
            new RefreshTokenRequestDto(device2!.RefreshToken));
        refresh2.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Device 1 rotated refresh token işləməyə davam etməlidir
        var refresh1 = await _client.PostAsJsonAsync("/api/v1/auth/refresh",
            new RefreshTokenRequestDto(result.RefreshToken));
        refresh1.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task PublicProfile_EnforcesPrivacyAndLeaderboardVisibility()
    {
        var (owner, _) = await RegisterFreshStudentAsync();
        var (viewer, _) = await RegisterFreshStudentAsync();

        using var ownerClient = CreateAuthedClient(owner.AccessToken);
        using var viewerClient = CreateAuthedClient(viewer.AccessToken);

        // 1. Default public + showProgress=true
        var publicRes = await viewerClient.GetAsync($"/api/v1/account/users/{owner.User.Id}/public-profile");
        publicRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var dto1 = await publicRes.Content.ReadFromJsonAsync<PublicProfileDto>();
        dto1!.ShowProgress.Should().BeTrue();
        dto1.TotalXp.Should().NotBeNull();

        // 2. ShowProgress=false -> stats hidden
        await ownerClient.PutAsJsonAsync("/api/v1/account/preferences",
            new UpdatePreferencesRequest("az", "dark", true, true, 30, false, 1.0m, true, false));
        var hiddenProgRes = await viewerClient.GetAsync($"/api/v1/account/users/{owner.User.Id}/public-profile");
        hiddenProgRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var dto2 = await hiddenProgRes.Content.ReadFromJsonAsync<PublicProfileDto>();
        dto2!.ShowProgress.Should().BeFalse();
        dto2.TotalXp.Should().BeNull();

        // 3. IsProfilePublic=false -> 403 for viewer, 200 for self, hidden from leaderboard
        await ownerClient.PutAsJsonAsync("/api/v1/account/preferences",
            new UpdatePreferencesRequest("az", "dark", true, true, 30, false, 1.0m, false, false));
        var privateRes = await viewerClient.GetAsync($"/api/v1/account/users/{owner.User.Id}/public-profile");
        privateRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var selfRes = await ownerClient.GetAsync($"/api/v1/account/users/{owner.User.Id}/public-profile");
        selfRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var lb = await viewerClient.GetFromJsonAsync<List<Pragma.Application.DTOs.Gamification.LeaderboardEntryDto>>("/api/gamification/leaderboard");
        lb!.Should().NotContain(x => x.UserId == owner.User.Id);
    }

    [Fact]
    public async Task NewStudent_MyStats_ReturnsZeroXpAndZeroStreak_AndDoesNotJoinLeaderboard()
    {
        var (fresh, _) = await RegisterFreshStudentAsync();
        using var client = CreateAuthedClient(fresh.AccessToken);

        var statsRes = await client.GetAsync("/api/gamification/my-stats");
        statsRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var stats = await statsRes.Content.ReadFromJsonAsync<Pragma.Application.DTOs.Gamification.UserGamificationStatsDto>();
        stats!.CurrentStreak.Should().Be(0);
        stats.LongestStreak.Should().Be(0);
        stats.TotalXp.Should().Be(0);
        stats.Badges.Should().BeEmpty();

        var lb = await client.GetFromJsonAsync<List<Pragma.Application.DTOs.Gamification.LeaderboardEntryDto>>("/api/gamification/leaderboard");
        lb!.Should().NotContain(x => x.UserId == fresh.User.Id);
    }

    [Fact]
    public async Task PortalStaticPages_ContainUpdatedInstructorRoleCopyAndAvatarChangeLabel()
    {
        var registerRes = await _client.GetAsync("/portal/register.html");
        registerRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var registerHtml = await registerRes.Content.ReadAsStringAsync();
        registerHtml.Should().Contain("Hesab admin təsdiqindən sonra aktivləşir");
        registerHtml.Should().NotContain("Kurs yaradın;");
        registerHtml.Should().NotContain("Create courses;");
        registerHtml.Should().NotContain("Создавайте курсы;");

        var indexRes = await _client.GetAsync("/portal/index.html");
        indexRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var indexHtml = await indexRes.Content.ReadAsStringAsync();
        indexHtml.Should().Contain("acc_avatar_change");
        indexHtml.Should().Contain("Profil şəklini dəyiş");
        indexHtml.Should().Contain("setInitialPassword");
        indexHtml.Should().Contain("toggleNotificationsDropdown");
        indexHtml.Should().Contain("getResumeCandidate");
        indexHtml.Should().Contain("icon-flame");
        indexHtml.Should().NotContain("x-html");
        indexHtml.Should().NotContain("👑 PRO");

        var azJsRes = await _client.GetAsync("/portal/js/i18n/az.js");
        azJsRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var azJs = await azJsRes.Content.ReadAsStringAsync();
        azJs.Should().Contain("set_initial_pw_title");
        azJs.Should().Contain("dash_resume_label");
        azJs.Should().NotContain("👑 PRO");
        azJs.Should().NotContain("🤖");
    }

    [Fact]
    public async Task SetInitialPassword_ForPasswordlessUser_SucceedsOnceAndRejectsSecondAttempt()
    {
        string accessToken;
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider
                .GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<Pragma.Infrastructure.Identity.ApplicationUser>>();
            var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();

            var email = $"pwless_{Guid.NewGuid():N}@pragma.az";
            var user = new Pragma.Infrastructure.Identity.ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FirstName = "Kamran",
                LastName = "Həsənov",
                IsActive = true
            };
            var createRes = await userManager.CreateAsync(user);
            createRes.Succeeded.Should().BeTrue();
            await userManager.AddToRoleAsync(user, UserRoles.Student);

            var tokens = await tokenService.GenerateTokensAsync(
                user.Id, email, user.FullName, [UserRoles.Student], "127.0.0.1", "IntegrationTest");
            accessToken = tokens.AccessToken;
        }

        using var client = CreateAuthedClient(accessToken);

        var meBefore = await client.GetFromJsonAsync<AccountProfileDto>("/api/v1/account/me");
        meBefore!.HasPassword.Should().BeFalse();

        var newPw = NewRuntimePassword("S3t!");
        var setRes = await client.PostAsJsonAsync("/api/v1/account/set-password",
            new SetInitialPasswordRequest(newPw, newPw));
        setRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var setResult = await setRes.Content.ReadFromJsonAsync<ChangePasswordResultDto>();
        setResult!.Success.Should().BeTrue();
        setResult.AccessToken.Should().NotBeNullOrWhiteSpace();

        // Köhnə token security stamp yenilənməsi səbəbilə artıq keçərsiz olmalıdır
        var oldAfterRes = await client.GetAsync("/api/v1/account/me");
        oldAfterRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        using var rotatedClient = CreateAuthedClient(setResult.AccessToken!);
        var meAfter = await rotatedClient.GetFromJsonAsync<AccountProfileDto>("/api/v1/account/me");
        meAfter!.HasPassword.Should().BeTrue();

        var secondRes = await rotatedClient.PostAsJsonAsync("/api/v1/account/set-password",
            new SetInitialPasswordRequest(newPw, newPw));
        secondRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Leaderboard_ReturnsAvatarUrl_AfterUserRecordsActivity()
    {
        var (student, _) = await RegisterFreshStudentAsync();
        using var client = CreateAuthedClient(student.AccessToken);

        var pngBytes = new byte[]
        {
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
            0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
            0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4,
            0x89, 0x00, 0x00, 0x00, 0x0A, 0x49, 0x44, 0x41,
            0x54, 0x78, 0x9C, 0x63, 0x00, 0x01, 0x00, 0x00,
            0x05, 0x00, 0x01, 0x0D, 0x0A, 0x2D, 0xB4, 0x00,
            0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE,
            0x42, 0x60, 0x82
        };
        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(pngBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(fileContent, "file", "avatar.png");

        var uploadRes = await client.PostAsync("/api/v1/account/avatar", form);
        uploadRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var uploaded = await uploadRes.Content.ReadFromJsonAsync<AccountProfileDto>();
        uploaded!.AvatarUrl.Should().NotBeNullOrWhiteSpace();

        using (var scope = _factory.Services.CreateScope())
        {
            var gamification = scope.ServiceProvider.GetRequiredService<IGamificationService>();
            await gamification.RecordActivityAsync(student.User.Id);
        }

        var lb = await client.GetFromJsonAsync<List<Pragma.Application.DTOs.Gamification.LeaderboardEntryDto>>("/api/gamification/leaderboard?top=50");
        var entry = lb!.FirstOrDefault(x => x.UserId == student.User.Id);
        entry.Should().NotBeNull();
        entry!.AvatarUrl.Should().Be(uploaded.AvatarUrl);
    }
}

public class AdminProfileMvcIntegrationTests : IClassFixture<AdminMvcWebApplicationFactory>
{
    private readonly AdminMvcWebApplicationFactory _factory;

    public AdminProfileMvcIntegrationTests(AdminMvcWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private static string ExtractAntiForgeryToken(string html)
    {
        var match = Regex.Match(html, @"name=""__RequestVerificationToken""\s+type=""hidden""\s+value=""([^""]+)""");
        if (!match.Success)
            match = Regex.Match(html, @"value=""([^""]+)""\s+name=""__RequestVerificationToken""");
        return match.Groups[1].Value;
    }

    private async Task<HttpClient> CreateAuthenticatedAdminClientAsync()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        var getLogin = await client.GetAsync("/Account/Login");
        var token = ExtractAntiForgeryToken(await getLogin.Content.ReadAsStringAsync());

        var adminPw = CustomWebApplicationFactory.TestAdminPassword;
        _factory.ApiClientMock.Setup(x => x.LoginAsync("admin@pragma.edu.az", adminPw, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthResponseDto(
                "fake-admin-jwt",
                120,
                new UserDto(Guid.NewGuid(), "admin@pragma.edu.az", "Admin", "Super", "Admin Super", null, [UserRoles.Admin])));

        var loginPost = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = "admin@pragma.edu.az",
            ["Password"] = adminPw,
            ["__RequestVerificationToken"] = token
        }));
        loginPost.StatusCode.Should().Be(HttpStatusCode.Redirect);
        return client;
    }

    [Fact]
    public async Task Profile_Unauthenticated_RedirectsToLogin()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var res = await client.GetAsync("/Profile");
        res.StatusCode.Should().Be(HttpStatusCode.Redirect);
        res.Headers.Location?.ToString().Should().Contain("/Account/Login");
    }

    [Fact]
    public async Task Profile_AuthenticatedAdmin_CanViewAndUpdateProfileAndChangePassword()
    {
        var adminId = Guid.NewGuid();
        var profile = new AdminAccountProfileDto(adminId, "admin@pragma.edu.az", "Admin", "Super", "Admin Super", "+994501112233", "SysAdmin");
        _factory.ApiClientMock.Setup(x => x.GetMyProfileAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(profile);
        _factory.ApiClientMock.Setup(x => x.UpdateMyProfileAsync(It.IsAny<AdminUpdateProfileRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(profile with { FirstName = "Updated", FullName = "Updated Super" });
        _factory.ApiClientMock.Setup(x => x.ChangeMyPasswordAsync(It.IsAny<AdminChangePasswordRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AdminChangePasswordResponse(true, "new-admin-jwt", "new-admin-rt", 120, DateTime.UtcNow.AddMinutes(120)));

        var client = await CreateAuthenticatedAdminClientAsync();

        var getProfile = await client.GetAsync("/Profile");
        getProfile.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await getProfile.Content.ReadAsStringAsync();
        html.Should().Contain("admin@pragma.edu.az");
        var csrf = ExtractAntiForgeryToken(html);

        var updateRes = await client.PostAsync("/Profile/Update", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UpdateProfile.FirstName"] = "Updated",
            ["UpdateProfile.LastName"] = "Super",
            ["UpdateProfile.PhoneNumber"] = "+994501112233",
            ["UpdateProfile.Bio"] = "Updated Bio",
            ["__RequestVerificationToken"] = csrf
        }));
        updateRes.StatusCode.Should().Be(HttpStatusCode.Redirect);

        var pw1 = $"TestOld!{Guid.NewGuid():N}1a";
        var pw2 = $"TestNew!{Guid.NewGuid():N}2b";
        var pwRes = await client.PostAsync("/Profile/ChangePassword", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ChangePassword.CurrentPassword"] = pw1,
            ["ChangePassword.NewPassword"] = pw2,
            ["ChangePassword.ConfirmNewPassword"] = pw2,
            ["__RequestVerificationToken"] = csrf
        }));
        pwRes.StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Fact]
    public async Task Profile_AuthenticatedAdmin_CanUploadViewAndDeleteAvatar()
    {
        var adminId = Guid.NewGuid();
        var profile = new AdminAccountProfileDto(
            adminId, "admin@pragma.edu.az", "Admin", "Super", "Admin Super", null, null, "/media/avatars/test-admin.png");

        _factory.ApiClientMock.Setup(x => x.GetMyProfileAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(profile);
        _factory.ApiClientMock.Setup(x => x.UploadMyAvatarAsync(
                It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(("/media/avatars/new-admin.png", null));
        _factory.ApiClientMock.Setup(x => x.GetAvatarBytesAsync("/media/avatars/test-admin.png", It.IsAny<CancellationToken>()))
            .ReturnsAsync((new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, "image/png"));
        _factory.ApiClientMock.Setup(x => x.DeleteMyAvatarAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((true, null));

        var client = await CreateAuthenticatedAdminClientAsync();
        var getProfile = await client.GetAsync("/Profile");
        getProfile.StatusCode.Should().Be(HttpStatusCode.OK);
        var csrf = ExtractAntiForgeryToken(await getProfile.Content.ReadAsStringAsync());

        using var form = new MultipartFormDataContent();
        var png = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        png.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        form.Add(png, "avatarFile", "admin.png");
        form.Add(new StringContent(csrf), "__RequestVerificationToken");

        var uploadRes = await client.PostAsync("/Profile/UploadAvatar", form);
        uploadRes.StatusCode.Should().Be(HttpStatusCode.Redirect);

        var avatarRes = await client.GetAsync("/Profile/Avatar");
        avatarRes.StatusCode.Should().Be(HttpStatusCode.OK);
        avatarRes.Headers.TryGetValues("X-Content-Type-Options", out var nosniff).Should().BeTrue();
        nosniff!.Should().Contain("nosniff");

        var deleteRes = await client.PostAsync("/Profile/DeleteAvatar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = csrf
        }));
        deleteRes.StatusCode.Should().Be(HttpStatusCode.Redirect);
    }
}
