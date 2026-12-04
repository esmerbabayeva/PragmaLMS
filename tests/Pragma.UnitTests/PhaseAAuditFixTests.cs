using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Account;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Courses;
using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Persistence;
using Pragma.Infrastructure.Services;
using Xunit;

namespace Pragma.UnitTests;

public class PhaseAAuditFixTests
{
    private static string RuntimePass(string suffix = "1a!") => $"TestPa!{Guid.NewGuid():N}{suffix}";

    private static AppDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    private sealed class FakeHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Pragma.API";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    // ==========================================
    // A2: Per-User Catalog IsEnrolled Isolation
    // ==========================================

    [Fact]
    public async Task CourseService_CatalogIsEnrolled_IsScopedPerUserWithoutLeakage()
    {
        using var context = CreateInMemoryContext();

        var cat = new Category { Name = "Backend", Slug = "backend" };
        context.Categories.Add(cat);

        var c1 = new Course
        {
            Title = "Course One",
            Slug = "course-one",
            ShortDescription = "Short 1",
            Status = CourseStatus.Published,
            Category = cat,
            InstructorId = Guid.NewGuid()
        };
        var c2 = new Course
        {
            Title = "Course Two",
            Slug = "course-two",
            ShortDescription = "Short 2",
            Status = CourseStatus.Published,
            Category = cat,
            InstructorId = Guid.NewGuid()
        };
        context.Courses.AddRange(c1, c2);

        var studentA = Guid.NewGuid();
        var studentB = Guid.NewGuid();
        context.Enrollments.Add(new Enrollment { CourseId = c1.Id, StudentId = studentA });
        await context.SaveChangesAsync();

        var accessMock = new Mock<ICourseAccessService>();
        var service = new CourseService(
            context,
            accessMock.Object,
            new Mock<IValidator<CreateCourseDto>>().Object,
            new Mock<IValidator<UpdateCourseDto>>().Object);

        var anonList = await service.GetCoursesAsync(new CourseFilterDto(), currentUserId: null);
        Assert.All(anonList.Items, i => Assert.False(i.IsEnrolled));

        var listA = await service.GetCoursesAsync(new CourseFilterDto(), currentUserId: studentA);
        Assert.True(listA.Items.Single(x => x.Id == c1.Id).IsEnrolled);
        Assert.False(listA.Items.Single(x => x.Id == c2.Id).IsEnrolled);

        var listB = await service.GetCoursesAsync(new CourseFilterDto(), currentUserId: studentB);
        Assert.All(listB.Items, i => Assert.False(i.IsEnrolled));

        var detailA = await service.GetCourseByIdAsync(c1.Id, null, currentUserId: studentA);
        var detailB = await service.GetCourseByIdAsync(c1.Id, null, currentUserId: studentB);
        Assert.True(detailA.Value.IsEnrolled);
        Assert.False(detailB.Value.IsEnrolled);

        var slugA = await service.GetCourseBySlugAsync(c1.Slug, null, currentUserId: studentA);
        var slugB = await service.GetCourseBySlugAsync(c1.Slug, null, currentUserId: studentB);
        Assert.True(slugA.Value.IsEnrolled);
        Assert.False(slugB.Value.IsEnrolled);
    }

    // ==========================================
    // A3: Publish / Unpublish Writes Audit Logs
    // ==========================================

    [Fact]
    public async Task CourseService_PublishAndUnpublish_LogsToAuditLogService()
    {
        using var context = CreateInMemoryContext();

        var cat = new Category { Name = "Arch", Slug = "arch" };
        var course = new Course
        {
            Title = "Publishable Course",
            Slug = "publishable-course",
            ShortDescription = "Has module and lesson",
            Status = CourseStatus.Draft,
            Category = cat,
            InstructorId = Guid.NewGuid()
        };
        var mod = new Module { Title = "M1", OrderIndex = 1, Course = course };
        var lesson = new Lesson { Title = "L1", OrderIndex = 1, Type = LessonType.Video, Module = mod };
        context.Categories.Add(cat);
        context.Courses.Add(course);
        context.Modules.Add(mod);
        context.Lessons.Add(lesson);
        await context.SaveChangesAsync();

        var accessMock = new Mock<ICourseAccessService>();
        accessMock.Setup(a => a.CanManageCourseAsync(course.Id, It.IsAny<Guid>(), true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var auditMock = new Mock<IAuditLogService>();
        var service = new CourseService(
            context,
            accessMock.Object,
            new Mock<IValidator<CreateCourseDto>>().Object,
            new Mock<IValidator<UpdateCourseDto>>().Object,
            auditMock.Object);

        var adminId = Guid.NewGuid();
        var pubRes = await service.PublishCourseAsync(course.Id, adminId, isAdmin: true);
        Assert.True(pubRes.IsSuccess);
        Assert.Equal(CourseStatus.Published, course.Status);

        var unpubRes = await service.UnpublishCourseAsync(course.Id, adminId, isAdmin: true);
        Assert.True(unpubRes.IsSuccess);
        Assert.Equal(CourseStatus.Draft, course.Status);

        auditMock.Verify(a => a.LogAsync(
            adminId, null, "CoursePublished", "Course", course.Id.ToString(),
            It.IsAny<string>(), null, It.IsAny<CancellationToken>()), Times.Once);
        auditMock.Verify(a => a.LogAsync(
            adminId, null, "CourseUnpublished", "Course", course.Id.ToString(),
            It.IsAny<string>(), null, It.IsAny<CancellationToken>()), Times.Once);
    }

    // ==========================================
    // A6: Password Change Preserves Current Session
    // ==========================================

    [Fact]
    public async Task ChangePasswordAsync_WithCurrentRefreshToken_RevokesOnlyOtherTokensAndRotatesCurrentPair()
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "student@pragma.edu.az",
            UserName = "student@pragma.edu.az",
            FirstName = "Ali",
            LastName = "Valiyev",
            IsActive = true,
            IsDeleted = false
        };

        var oldPw = RuntimePass("1a!");
        var newPw = RuntimePass("2b@");
        const string currentRt = "current-session-rt";

        var userManager = CreateMockUserManager();
        userManager.Setup(m => m.FindByIdAsync(user.Id.ToString())).ReturnsAsync(user);
        userManager.Setup(m => m.HasPasswordAsync(user)).ReturnsAsync(true);
        userManager.Setup(m => m.CheckPasswordAsync(user, oldPw)).ReturnsAsync(true);
        userManager.Setup(m => m.ChangePasswordAsync(user, oldPw, newPw)).ReturnsAsync(IdentityResult.Success);
        userManager.Setup(m => m.UpdateSecurityStampAsync(user)).ReturnsAsync(IdentityResult.Success);

        var userDto = new UserDto(user.Id, user.Email!, user.FirstName, user.LastName, user.FullName, null, [UserRoles.Student]);
        var tokenService = new Mock<ITokenService>();
        tokenService.Setup(t => t.RevokeOtherUserTokensAsync(user.Id, currentRt, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
        tokenService.Setup(t => t.RotateRefreshTokenAsync(currentRt, It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<TokenResultDto>.Success(new TokenResultDto("new-access", "new-refresh", 120, DateTime.UtcNow.AddHours(2), userDto)));

        var service = CreateAccountService(userManager, tokenService: tokenService);
        var result = await service.ChangePasswordAsync(user.Id, new ChangePasswordRequest(oldPw, newPw, newPw, currentRt));

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.Success);
        Assert.Equal("new-access", result.Value.AccessToken);
        Assert.Equal("new-refresh", result.Value.RefreshToken);
        userManager.Verify(m => m.UpdateSecurityStampAsync(user), Times.Once);
        tokenService.Verify(t => t.RevokeOtherUserTokensAsync(user.Id, currentRt, It.IsAny<CancellationToken>()), Times.Once);
        tokenService.Verify(t => t.RotateRefreshTokenAsync(currentRt, It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        tokenService.Verify(t => t.RevokeAllUserTokensAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ==========================================
    // A8: SMTP Missing/Failure Handling & PendingEmail
    // ==========================================

    [Fact]
    public async Task SmtpEmailSender_WhenMissingConfig_ThrowsAndNeverLogsLinkInProduction()
    {
        var emptyConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();

        var devLogger = new Mock<ILogger<SmtpEmailSender>>();
        var devSender = new SmtpEmailSender(emptyConfig, devLogger.Object, new FakeHostEnvironment("Development"));
        await Assert.ThrowsAsync<SmtpNotConfiguredException>(() =>
            devSender.SendAsync("user@pragma.az", "Test", "<a href=\"https://example.test/confirm?token=secret\">Confirm</a>"));
        devLogger.Verify(
            x => x.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, _) => (v != null ? v.ToString() : string.Empty)!.Contains("confirm?token=secret")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);

        var prodLogger = new Mock<ILogger<SmtpEmailSender>>();
        var prodSender = new SmtpEmailSender(emptyConfig, prodLogger.Object, new FakeHostEnvironment("Production"));
        await Assert.ThrowsAsync<SmtpNotConfiguredException>(() =>
            prodSender.SendAsync("user@pragma.az", "Test", "<a href=\"https://example.test/confirm?token=secret\">Confirm</a>"));
        prodLogger.Verify(
            x => x.Log(
                It.IsAny<LogLevel>(),
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, _) => (v != null ? v.ToString() : string.Empty)!.Contains("secret")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Never);
    }

    [Fact]
    public async Task ChangeEmailAsync_WhenSmtpFailsOrUnconfigured_DoesNotSavePendingEmail()
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "old@pragma.edu.az",
            FirstName = "Nigar",
            IsActive = true,
            IsDeleted = false
        };

        var pw = RuntimePass();
        var userManager = CreateMockUserManager();
        userManager.Setup(m => m.FindByIdAsync(user.Id.ToString())).ReturnsAsync(user);
        userManager.Setup(m => m.HasPasswordAsync(user)).ReturnsAsync(true);
        userManager.Setup(m => m.CheckPasswordAsync(user, pw)).ReturnsAsync(true);
        userManager.Setup(m => m.FindByEmailAsync("new@pragma.edu.az")).ReturnsAsync((ApplicationUser?)null);
        userManager.Setup(m => m.GenerateChangeEmailTokenAsync(user, "new@pragma.edu.az")).ReturnsAsync("raw-token");

        var smtpMissingSender = new Mock<IEmailSender>();
        smtpMissingSender
            .Setup(e => e.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new SmtpNotConfiguredException("Not configured"));

        var svc1 = CreateAccountService(userManager, emailSender: smtpMissingSender);
        var res1 = await svc1.ChangeEmailAsync(user.Id, new ChangeEmailRequest(pw, "new@pragma.edu.az"));
        Assert.True(res1.IsFailure);
        Assert.Equal("Account.SmtpNotConfigured", res1.Error.Code);
        Assert.Null(user.PendingEmail);

        var failingSender = new Mock<IEmailSender>();
        failingSender
            .Setup(e => e.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("SMTP connection refused"));

        var svc2 = CreateAccountService(userManager, emailSender: failingSender);
        var res2 = await svc2.ChangeEmailAsync(user.Id, new ChangeEmailRequest(pw, "new@pragma.edu.az"));
        Assert.True(res2.IsFailure);
        Assert.Equal("Account.EmailDispatchFailed", res2.Error.Code);
        Assert.Null(user.PendingEmail);
    }

    [Fact]
    public async Task ResendAndCancelEmailChange_ManagePendingEmailProperly()
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "old@pragma.edu.az",
            FirstName = "Nigar",
            PendingEmail = null,
            IsActive = true,
            IsDeleted = false
        };

        var userManager = CreateMockUserManager();
        userManager.Setup(m => m.FindByIdAsync(user.Id.ToString())).ReturnsAsync(user);
        userManager.Setup(m => m.FindByEmailAsync("pending@pragma.edu.az")).ReturnsAsync((ApplicationUser?)null);
        userManager.Setup(m => m.GenerateChangeEmailTokenAsync(user, "pending@pragma.edu.az")).ReturnsAsync("raw-token");
        userManager.Setup(m => m.UpdateAsync(user)).ReturnsAsync(IdentityResult.Success);

        var emailSender = new Mock<IEmailSender>();
        emailSender.Setup(e => e.SendAsync("pending@pragma.edu.az", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var service = CreateAccountService(userManager, emailSender: emailSender);

        var emptyResend = await service.ResendEmailChangeAsync(user.Id);
        Assert.True(emptyResend.IsFailure);
        Assert.Equal("Account.NoPendingEmail", emptyResend.Error.Code);

        user.PendingEmail = "pending@pragma.edu.az";
        var okResend = await service.ResendEmailChangeAsync(user.Id);
        Assert.True(okResend.IsSuccess);
        Assert.Equal("pending@pragma.edu.az", okResend.Value.PendingEmail);
        emailSender.Verify(e => e.SendAsync("pending@pragma.edu.az", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);

        var cancelRes = await service.CancelEmailChangeAsync(user.Id);
        Assert.True(cancelRes.IsSuccess);
        Assert.Null(user.PendingEmail);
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
