using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Account;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Notifications;
using Pragma.Application.Services;
using Pragma.Application.Validators.Account;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Persistence;
using Pragma.Infrastructure.Services;
using Xunit;

namespace Pragma.UnitTests;

public class AccountServiceAndValidatorTests
{
    private static string RuntimePass(string suffix = "1a!") => $"TestAcc!{Guid.NewGuid():N}{suffix}";

    // ==========================================
    // VALIDATOR TESTS
    // ==========================================

    [Fact]
    public void UpdateProfileValidator_ValidInput_Passes()
    {
        var validator = new UpdateProfileRequestValidator();
        var req = new UpdateProfileRequest("Əsmər", "Cəfərova", "+994501234567", "Backend developer.");
        var res = validator.Validate(req);
        Assert.True(res.IsValid);
    }

    [Fact]
    public void UpdateProfileValidator_BioOver500Chars_Fails()
    {
        var validator = new UpdateProfileRequestValidator();
        var req = new UpdateProfileRequest("Əsmər", "Cəfərova", null, new string('a', 501));
        var res = validator.Validate(req);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.PropertyName == nameof(UpdateProfileRequest.Bio));
    }

    [Fact]
    public void UpdateProfileValidator_EmptyNames_Fails()
    {
        var validator = new UpdateProfileRequestValidator();
        var req = new UpdateProfileRequest("", "   ", null, null);
        var res = validator.Validate(req);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.PropertyName == nameof(UpdateProfileRequest.FirstName));
        Assert.Contains(res.Errors, e => e.PropertyName == nameof(UpdateProfileRequest.LastName));
    }

    [Theory]
    [InlineData("short1!")]          // < 8 chars
    [InlineData("alllowercase1!")]   // no uppercase
    [InlineData("ALLUPPERCASE1!")]   // no lowercase
    [InlineData("NoDigitsHere!!")]   // no digit
    [InlineData("NoSpecialChar12")]  // no special char
    public void ChangePasswordValidator_WeakPassword_FailsMatchingRegisterPolicy(string weakPw)
    {
        var validator = new ChangePasswordRequestValidator();
        var currentPw = RuntimePass();
        var req = new ChangePasswordRequest(currentPw, weakPw, weakPw);
        var res = validator.Validate(req);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.PropertyName == nameof(ChangePasswordRequest.NewPassword));
    }

    [Fact]
    public void ChangePasswordValidator_SameAsCurrentPassword_Fails()
    {
        var validator = new ChangePasswordRequestValidator();
        var pw = RuntimePass();
        var req = new ChangePasswordRequest(pw, pw, pw);
        var res = validator.Validate(req);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.ErrorCode == "Password.SameAsCurrent");
    }

    [Fact]
    public void ChangePasswordValidator_MismatchConfirm_Fails()
    {
        var validator = new ChangePasswordRequestValidator();
        var req = new ChangePasswordRequest(RuntimePass("1a!"), RuntimePass("2b@"), RuntimePass("3c#"));
        var res = validator.Validate(req);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.PropertyName == nameof(ChangePasswordRequest.ConfirmNewPassword));
    }

    [Theory]
    [InlineData("az", "light")]
    [InlineData("en", "dark")]
    [InlineData("ru", "system")]
    public void UpdatePreferencesValidator_AllowedValues_Passes(string lang, string theme)
    {
        var validator = new UpdatePreferencesRequestValidator();
        var res = validator.Validate(new UpdatePreferencesRequest(lang, theme));
        Assert.True(res.IsValid);
    }

    [Theory]
    [InlineData("fr", "dark")]
    [InlineData("az", "neon")]
    public void UpdatePreferencesValidator_InvalidValues_Fails(string lang, string theme)
    {
        var validator = new UpdatePreferencesRequestValidator();
        var res = validator.Validate(new UpdatePreferencesRequest(lang, theme));
        Assert.False(res.IsValid);
    }

    // ==========================================
    // ACCOUNT SERVICE UNIT TESTS
    // ==========================================

    [Fact]
    public void AccountProfileDto_DoesNotExposeSensitiveFields()
    {
        var propNames = typeof(AccountProfileDto).GetProperties().Select(p => p.Name).ToHashSet();
        Assert.DoesNotContain("PasswordHash", propNames);
        Assert.DoesNotContain("SecurityStamp", propNames);
        Assert.DoesNotContain("ConcurrencyStamp", propNames);
    }

    [Fact]
    public async Task ChangePasswordAsync_Valid_UpdatesSecurityStampAndRevokesAllTokens()
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "student@pragma.edu.az",
            UserName = "student@pragma.edu.az",
            FirstName = "Test",
            LastName = "Student",
            IsActive = true,
            IsDeleted = false
        };

        var oldPw = RuntimePass("1a!");
        var newPw = RuntimePass("2b@");

        var userManager = CreateMockUserManager();
        userManager.Setup(m => m.FindByIdAsync(user.Id.ToString())).ReturnsAsync(user);
        userManager.Setup(m => m.HasPasswordAsync(user)).ReturnsAsync(true);
        userManager.Setup(m => m.CheckPasswordAsync(user, oldPw)).ReturnsAsync(true);
        userManager.Setup(m => m.ChangePasswordAsync(user, oldPw, newPw)).ReturnsAsync(IdentityResult.Success);
        userManager.Setup(m => m.UpdateSecurityStampAsync(user)).ReturnsAsync(IdentityResult.Success);

        var tokenService = new Mock<ITokenService>();
        tokenService.Setup(t => t.RevokeAllUserTokensAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));

        var service = CreateAccountService(userManager, tokenService: tokenService);
        var result = await service.ChangePasswordAsync(user.Id, new ChangePasswordRequest(oldPw, newPw, newPw));

        Assert.True(result.IsSuccess);
        userManager.Verify(m => m.UpdateSecurityStampAsync(user), Times.Once);
        tokenService.Verify(t => t.RevokeAllUserTokensAsync(user.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ChangePasswordAsync_WrongCurrentPassword_IncrementsAccessFailedAndFails()
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "student@pragma.edu.az",
            LockoutEnabled = true,
            IsActive = true,
            IsDeleted = false
        };

        var userManager = CreateMockUserManager();
        userManager.Setup(m => m.FindByIdAsync(user.Id.ToString())).ReturnsAsync(user);
        userManager.Setup(m => m.HasPasswordAsync(user)).ReturnsAsync(true);
        userManager.Setup(m => m.CheckPasswordAsync(user, It.IsAny<string>())).ReturnsAsync(false);
        userManager.Setup(m => m.AccessFailedAsync(user)).ReturnsAsync(IdentityResult.Success);

        var tokenService = new Mock<ITokenService>();
        var service = CreateAccountService(userManager, tokenService: tokenService);

        var result = await service.ChangePasswordAsync(user.Id, new ChangePasswordRequest(RuntimePass("Wrong1!"), RuntimePass("New1!"), RuntimePass("New1!")));

        Assert.True(result.IsFailure);
        Assert.Equal("Account.WrongCurrentPassword", result.Error.Code);
        userManager.Verify(m => m.AccessFailedAsync(user), Times.Once);
        tokenService.Verify(t => t.RevokeAllUserTokensAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task LogoutAllDevicesAsync_UpdatesSecurityStampAndRevokesAllTokens()
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "user@pragma.edu.az",
            IsActive = true,
            IsDeleted = false
        };

        var userManager = CreateMockUserManager();
        userManager.Setup(m => m.FindByIdAsync(user.Id.ToString())).ReturnsAsync(user);
        userManager.Setup(m => m.UpdateSecurityStampAsync(user)).ReturnsAsync(IdentityResult.Success);

        var tokenService = new Mock<ITokenService>();
        tokenService.Setup(t => t.RevokeAllUserTokensAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));

        var service = CreateAccountService(userManager, tokenService: tokenService);
        var result = await service.LogoutAllDevicesAsync(user.Id);

        Assert.True(result.IsSuccess);
        userManager.Verify(m => m.UpdateSecurityStampAsync(user), Times.Once);
        tokenService.Verify(t => t.RevokeAllUserTokensAsync(user.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdatePreferencesAsync_SavesLanguageAndTheme()
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "user@pragma.edu.az",
            IsActive = true,
            IsDeleted = false
        };

        var userManager = CreateMockUserManager();
        userManager.Setup(m => m.FindByIdAsync(user.Id.ToString())).ReturnsAsync(user);
        userManager.Setup(m => m.UpdateAsync(user)).ReturnsAsync(IdentityResult.Success);

        var service = CreateAccountService(userManager);
        var result = await service.UpdatePreferencesAsync(user.Id, new UpdatePreferencesRequest("en", "system"));

        Assert.True(result.IsSuccess);
        Assert.Equal("en", user.PreferredLanguage);
        Assert.Equal("system", user.ThemePreference);
    }

    [Fact]
    public async Task NewAccount_DefaultThemePreference_IsSystem()
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "newstudent@pragma.edu.az",
            IsActive = true,
            IsDeleted = false
        };

        Assert.Equal("system", user.ThemePreference);

        var userManager = CreateMockUserManager();
        userManager.Setup(m => m.FindByIdAsync(user.Id.ToString())).ReturnsAsync(user);
        userManager.Setup(m => m.GetRolesAsync(user)).ReturnsAsync(["Student"]);

        var service = CreateAccountService(userManager);
        var prefs = await service.GetPreferencesAsync(user.Id);
        var profile = await service.GetProfileAsync(user.Id);

        Assert.True(prefs.IsSuccess);
        Assert.Equal("system", prefs.Value.ThemePreference);
        Assert.True(profile.IsSuccess);
        Assert.Equal("system", profile.Value.ThemePreference);
    }

    [Fact]
    public async Task ChangeEmailAsync_SendsConfirmationEmailWithoutImmediateMutation()
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "old@pragma.edu.az",
            NormalizedEmail = "OLD@PRAGMA.EDU.AZ",
            FirstName = "Murad",
            IsActive = true,
            IsDeleted = false
        };

        var pw = RuntimePass();
        var userManager = CreateMockUserManager();
        userManager.Setup(m => m.FindByIdAsync(user.Id.ToString())).ReturnsAsync(user);
        userManager.Setup(m => m.HasPasswordAsync(user)).ReturnsAsync(true);
        userManager.Setup(m => m.CheckPasswordAsync(user, pw)).ReturnsAsync(true);
        userManager.Setup(m => m.FindByEmailAsync("new@pragma.edu.az")).ReturnsAsync((ApplicationUser?)null);
        userManager.Setup(m => m.GenerateChangeEmailTokenAsync(user, "new@pragma.edu.az")).ReturnsAsync("raw-email-token");

        var emailSender = new Mock<IEmailSender>();
        emailSender.Setup(e => e.SendAsync("new@pragma.edu.az", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var service = CreateAccountService(userManager, emailSender: emailSender);
        var result = await service.ChangeEmailAsync(user.Id, new ChangeEmailRequest(pw, "new@pragma.edu.az"));

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.ConfirmationSent);
        Assert.Equal("old@pragma.edu.az", user.Email);
        emailSender.Verify(e => e.SendAsync("new@pragma.edu.az", It.IsAny<string>(), It.Is<string>(b => b.Contains("confirm-email")), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(15, 0.75)]
    [InlineData(30, 1.0)]
    [InlineData(45, 1.25)]
    [InlineData(60, 1.5)]
    [InlineData(120, 1.75)]
    [InlineData(240, 2.0)]
    public void UpdatePreferencesValidator_ValidExtendedSettings_Passes(int goalMinutes, decimal speed)
    {
        var validator = new UpdatePreferencesRequestValidator();
        var req = new UpdatePreferencesRequest(
            "az", "dark", true, true, goalMinutes, true, speed, true, true);
        var res = validator.Validate(req);
        Assert.True(res.IsValid);
    }

    [Theory]
    [InlineData(10, 1.0)]
    [InlineData(300, 1.0)]
    [InlineData(30, 3.0)]
    [InlineData(30, 0.5)]
    public void UpdatePreferencesValidator_InvalidGoalOrSpeed_Fails(int goalMinutes, decimal speed)
    {
        var validator = new UpdatePreferencesRequestValidator();
        var req = new UpdatePreferencesRequest(
            "az", "dark", true, true, goalMinutes, true, speed, true, true);
        var res = validator.Validate(req);
        Assert.False(res.IsValid);
    }

    [Fact]
    public async Task LogoutOtherDevicesAsync_RevokesOtherTokens_AndKeepsCurrentSession()
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "user@pragma.edu.az",
            FirstName = "Test",
            LastName = "User",
            IsActive = true,
            IsDeleted = false
        };

        var userManager = CreateMockUserManager();
        userManager.Setup(m => m.FindByIdAsync(user.Id.ToString())).ReturnsAsync(user);
        userManager.Setup(m => m.GetRolesAsync(user)).ReturnsAsync([UserRoles.Student]);

        var tokenService = new Mock<ITokenService>();
        tokenService.Setup(t => t.RevokeOtherUserTokensAsync(user.Id, "rt-current", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
        tokenService.Setup(t => t.RotateRefreshTokenAsync("rt-current", null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<TokenResultDto>.Success(new TokenResultDto(
                "new-access",
                "new-rt",
                30,
                DateTime.UtcNow.AddMinutes(30),
                new UserDto(user.Id, user.Email!, user.FirstName!, user.LastName!, "Test User", null, [UserRoles.Student]))));

        var service = CreateAccountService(userManager, tokenService: tokenService);
        var result = await service.LogoutOtherDevicesAsync(user.Id, "rt-current");

        Assert.True(result.IsSuccess);
        Assert.Equal("new-access", result.Value.AccessToken);
        Assert.Equal("new-rt", result.Value.RefreshToken);
        tokenService.Verify(t => t.RevokeOtherUserTokensAsync(user.Id, "rt-current", It.IsAny<CancellationToken>()), Times.Once);
        tokenService.Verify(t => t.RevokeAllUserTokensAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetPublicProfileAsync_RespectsPrivacyFlags()
    {
        var privateUser = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "private@pragma.edu.az",
            FirstName = "Gizli",
            LastName = "Tələbə",
            IsActive = true,
            IsDeleted = false,
            IsProfilePublic = false,
            ShowProgressOnProfile = false
        };

        var userManager = CreateMockUserManager();
        userManager.Setup(m => m.FindByIdAsync(privateUser.Id.ToString())).ReturnsAsync(privateUser);
        userManager.Setup(m => m.GetRolesAsync(privateUser)).ReturnsAsync([UserRoles.Student]);

        var service = CreateAccountService(userManager);
        var denied = await service.GetPublicProfileAsync(privateUser.Id, Guid.NewGuid());
        Assert.True(denied.IsFailure);
        Assert.Equal("Account.ProfilePrivate", denied.Error.Code);

        var selfView = await service.GetPublicProfileAsync(privateUser.Id, privateUser.Id);
        Assert.True(selfView.IsSuccess);
        Assert.False(selfView.Value.ShowProgress);
        Assert.Null(selfView.Value.TotalXp);
    }

    [Fact]
    public async Task NotificationService_EnforcesNotificationPreferences_ExceptAbsenceWarning()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"NotifPrefTests_{Guid.NewGuid()}")
            .Options;
        await using var db = new AppDbContext(options);

        var userId = Guid.NewGuid();
        var lookup = new Mock<IUserLookupService>();
        lookup.Setup(l => l.GetUserNotificationPreferencesAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserNotificationPreferencesDto(userId, NotifyAnnouncements: false, NotifyGradesAndReviews: false));

        var emailSender = new Mock<IEmailSender>();
        var svc = new NotificationService(db, emailSender.Object, lookup.Object, new Mock<ILogger<NotificationService>>().Object);

        await svc.CreateNotificationAsync(new CreateNotificationDto(userId, "Ann", "Body", NotificationType.Announcement));
        await svc.CreateNotificationAsync(new CreateNotificationDto(userId, "Grade", "Body", NotificationType.GradePosted));
        await svc.CreateNotificationAsync(new CreateNotificationDto(userId, "QB Warning", "Urgent", NotificationType.AbsenceWarning));

        var notifications = await db.Notifications.Where(n => n.UserId == userId).ToListAsync();
        Assert.Single(notifications);
        Assert.Equal(NotificationType.AbsenceWarning, notifications[0].Type);
    }

    [Fact]
    public void SetInitialPasswordRequestValidator_ValidatesPolicyAndMatch()
    {
        var validator = new SetInitialPasswordRequestValidator();
        var validPw = RuntimePass();

        Assert.True(validator.Validate(new SetInitialPasswordRequest(validPw, validPw)).IsValid);
        Assert.False(validator.Validate(new SetInitialPasswordRequest("weak", "weak")).IsValid);
        Assert.False(validator.Validate(new SetInitialPasswordRequest(validPw, validPw + "x")).IsValid);
    }

    [Fact]
    public async Task SetInitialPasswordAsync_WhenUserHasNoPassword_AddsPasswordAndReflectsHasPassword()
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "google.user@pragma.edu.az",
            FirstName = "Aysel",
            LastName = "Vəliyeva",
            IsActive = true,
            IsDeleted = false
        };
        var pw = RuntimePass();
        var userManager = CreateMockUserManager();
        userManager.Setup(m => m.FindByIdAsync(user.Id.ToString())).ReturnsAsync(user);
        userManager.Setup(m => m.HasPasswordAsync(user)).ReturnsAsync(false);
        userManager.Setup(m => m.AddPasswordAsync(user, pw)).ReturnsAsync(IdentityResult.Success);
        userManager.Setup(m => m.GetRolesAsync(user)).ReturnsAsync([UserRoles.Student]);
        userManager.Setup(m => m.UpdateAsync(user)).ReturnsAsync(IdentityResult.Success);

        var tokenService = new Mock<ITokenService>();
        tokenService.Setup(t => t.RevokeAllUserTokensAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
        tokenService.Setup(t => t.GenerateTokensAsync(
                user.Id, user.Email!, user.FullName, It.IsAny<IEnumerable<string>>(), null, null, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TokenResultDto(
                "fresh-jwt",
                "fresh-rt",
                30,
                DateTime.UtcNow.AddMinutes(30),
                new UserDto(user.Id, user.Email!, user.FirstName!, user.LastName!, user.FullName, null, [UserRoles.Student])));

        var service = CreateAccountService(userManager, tokenService: tokenService);
        var beforeProfile = await service.GetProfileAsync(user.Id);
        Assert.True(beforeProfile.IsSuccess);
        Assert.False(beforeProfile.Value.HasPassword);

        var setResult = await service.SetInitialPasswordAsync(user.Id, new SetInitialPasswordRequest(pw, pw));
        Assert.True(setResult.IsSuccess);
        Assert.Equal("fresh-jwt", setResult.Value.AccessToken);
        userManager.Verify(m => m.AddPasswordAsync(user, pw), Times.Once);
    }

    [Fact]
    public async Task SetInitialPasswordAsync_WhenUserAlreadyHasPassword_ReturnsConflict()
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "pw.user@pragma.edu.az",
            IsActive = true,
            IsDeleted = false
        };
        var pw = RuntimePass();
        var userManager = CreateMockUserManager();
        userManager.Setup(m => m.FindByIdAsync(user.Id.ToString())).ReturnsAsync(user);
        userManager.Setup(m => m.HasPasswordAsync(user)).ReturnsAsync(true);

        var service = CreateAccountService(userManager);
        var result = await service.SetInitialPasswordAsync(user.Id, new SetInitialPasswordRequest(pw, pw));

        Assert.True(result.IsFailure);
        Assert.Equal("Account.PasswordAlreadySet", result.Error.Code);
        userManager.Verify(m => m.AddPasswordAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
    }

    private static AccountService CreateAccountService(
        Mock<UserManager<ApplicationUser>> userManager,
        Mock<ITokenService>? tokenService = null,
        Mock<IEmailSender>? emailSender = null)
    {
        var audit = new Mock<IAuditLogService>();
        audit.Setup(a => a.LogAsync(
                It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var pub = new Mock<ICertificatePublicSettings>();
        pub.Setup(p => p.GetPublicBaseUrl()).Returns("http://localhost:5298");

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();

        return new AccountService(
            userManager.Object,
            (tokenService ?? new Mock<ITokenService>()).Object,
            audit.Object,
            (emailSender ?? new Mock<IEmailSender>()).Object,
            pub.Object,
            config,
            new Mock<ILogger<AccountService>>().Object);
    }

    private static Mock<UserManager<ApplicationUser>> CreateMockUserManager()
    {
        var store = new Mock<IUserStore<ApplicationUser>>();
        return new Mock<UserManager<ApplicationUser>>(
            store.Object,
            new Mock<IOptions<IdentityOptions>>().Object,
            new Mock<IPasswordHasher<ApplicationUser>>().Object,
            Array.Empty<IUserValidator<ApplicationUser>>(),
            Array.Empty<IPasswordValidator<ApplicationUser>>(),
            new Mock<ILookupNormalizer>().Object,
            new Mock<IdentityErrorDescriber>().Object,
            new Mock<IServiceProvider>().Object,
            new Mock<ILogger<UserManager<ApplicationUser>>>().Object);
    }
}
