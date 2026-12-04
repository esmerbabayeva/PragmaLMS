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
using Pragma.Application.DTOs.Admin;
using Pragma.Application.DTOs.Courses;
using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Persistence;
using Pragma.Infrastructure.Services;
using Xunit;

namespace Pragma.UnitTests;

public class PhaseBUserManagementTests
{
    private sealed class FakeHostEnvironment(string envName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = envName;
        public string ApplicationName { get; set; } = "Pragma.API";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static AppDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    private static Mock<UserManager<ApplicationUser>> CreateMockUserManager(AppDbContext? dbContext = null)
    {
        var store = new Mock<IUserStore<ApplicationUser>>();
        var mock = new Mock<UserManager<ApplicationUser>>(
            store.Object,
            new Mock<IOptions<IdentityOptions>>().Object,
            new Mock<IPasswordHasher<ApplicationUser>>().Object,
            Array.Empty<IUserValidator<ApplicationUser>>(),
            Array.Empty<IPasswordValidator<ApplicationUser>>(),
            new Mock<ILookupNormalizer>().Object,
            new Mock<IdentityErrorDescriber>().Object,
            new Mock<IServiceProvider>().Object,
            new Mock<ILogger<UserManager<ApplicationUser>>>().Object);

        if (dbContext != null)
        {
            mock.Setup(m => m.Users).Returns(dbContext.Users);
        }

        return mock;
    }

    private static Mock<RoleManager<ApplicationRole>> CreateMockRoleManager()
    {
        var roleStore = new Mock<IRoleStore<ApplicationRole>>();
        return new Mock<RoleManager<ApplicationRole>>(
            roleStore.Object,
            Array.Empty<IRoleValidator<ApplicationRole>>(),
            new Mock<ILookupNormalizer>().Object,
            new IdentityErrorDescriber(),
            new Mock<ILogger<RoleManager<ApplicationRole>>>().Object);
    }

    // ==========================================
    // PRE-CHECK UNIT TESTS
    // ==========================================

    [Fact]
    public async Task CourseService_DraftVisibility_And_CohortEnrollmentAccess_AreEnforced()
    {
        using var context = CreateInMemoryContext();

        var cat = new Category { Name = "Cloud", Slug = "cloud" };
        context.Categories.Add(cat);

        var instructorA = Guid.NewGuid();
        var instructorB = Guid.NewGuid();
        var cohortStudent = Guid.NewGuid();
        var cohortTeacher = Guid.NewGuid();
        var outsider = Guid.NewGuid();

        var draftByA = new Course
        {
            Title = "Draft By A",
            Slug = "draft-by-a",
            Status = CourseStatus.Draft,
            Category = cat,
            InstructorId = instructorA
        };
        var publishedCohortCourse = new Course
        {
            Title = "Published Cohort Course",
            Slug = "pub-cohort-course",
            Status = CourseStatus.Published,
            DeliveryMode = DeliveryMode.Cohort,
            Category = cat,
            InstructorId = instructorA
        };
        var cohort = new Cohort
        {
            Name = "BE-201",
            Course = publishedCohortCourse,
            TeacherId = cohortTeacher,
            StartDate = DateTime.UtcNow.AddDays(-3),
            Status = CohortStatus.Active
        };
        var ce = new CohortEnrollment
        {
            Cohort = cohort,
            StudentId = cohortStudent,
            Status = CohortEnrollmentStatus.Enrolled
        };

        context.Courses.AddRange(draftByA, publishedCohortCourse);
        context.Cohorts.Add(cohort);
        context.CohortEnrollments.Add(ce);
        await context.SaveChangesAsync();

        var accessService = new CourseAccessService(context);
        var courseService = new CourseService(
            context,
            accessService,
            new Mock<IValidator<CreateCourseDto>>().Object,
            new Mock<IValidator<UpdateCourseDto>>().Object);

        // 1. Anon / Student / InstructorB cannot see Draft even with IncludeAllStatuses = true
        var anonAll = await courseService.GetCoursesAsync(new CourseFilterDto(IncludeAllStatuses: true), null, isAdmin: false);
        Assert.DoesNotContain(anonAll.Items, c => c.Id == draftByA.Id);

        var studentDraftFilter = await courseService.GetCoursesAsync(new CourseFilterDto(Status: CourseStatus.Draft), cohortStudent, isAdmin: false);
        Assert.Empty(studentDraftFilter.Items);

        var otherInstructorAll = await courseService.GetCoursesAsync(new CourseFilterDto(IncludeAllStatuses: true), instructorB, isAdmin: false);
        Assert.DoesNotContain(otherInstructorAll.Items, c => c.Id == draftByA.Id);

        // 2. Owner instructorA and Admin can see Draft
        var ownerAll = await courseService.GetCoursesAsync(new CourseFilterDto(IncludeAllStatuses: true), instructorA, isAdmin: false);
        Assert.Contains(ownerAll.Items, c => c.Id == draftByA.Id);

        var adminAll = await courseService.GetCoursesAsync(new CourseFilterDto(IncludeAllStatuses: true), Guid.NewGuid(), isAdmin: true);
        Assert.Contains(adminAll.Items, c => c.Id == draftByA.Id);

        // 3. Cohort-enrolled student gets IsEnrolled=true and HasAccess=true; teacher gets HasAccess=true
        var studentCatalog = await courseService.GetCoursesAsync(new CourseFilterDto(), cohortStudent, isAdmin: false);
        var studentCourse = studentCatalog.Items.Single(c => c.Id == publishedCohortCourse.Id);
        Assert.True(studentCourse.IsEnrolled);
        Assert.True(studentCourse.HasAccess);

        var teacherCatalog = await courseService.GetCoursesAsync(new CourseFilterDto(), cohortTeacher, isAdmin: false);
        var teacherCourse = teacherCatalog.Items.Single(c => c.Id == publishedCohortCourse.Id);
        Assert.True(teacherCourse.HasAccess);

        var outsiderCatalog = await courseService.GetCoursesAsync(new CourseFilterDto(), outsider, isAdmin: false);
        var outsiderCourse = outsiderCatalog.Items.Single(c => c.Id == publishedCohortCourse.Id);
        Assert.False(outsiderCourse.IsEnrolled);
        Assert.False(outsiderCourse.HasAccess);
    }

    [Fact]
    public async Task ChangeEmailAsync_InDevelopmentWhenSmtpMissing_SavesPendingEmailWithConsoleWarning()
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "devstudent@pragma.edu.az",
            FirstName = "Dev",
            IsActive = true,
            IsDeleted = false
        };

        var pw = $"TestDev!{Guid.NewGuid():N}1a";
        var userManager = CreateMockUserManager();
        userManager.Setup(m => m.FindByIdAsync(user.Id.ToString())).ReturnsAsync(user);
        userManager.Setup(m => m.HasPasswordAsync(user)).ReturnsAsync(true);
        userManager.Setup(m => m.CheckPasswordAsync(user, pw)).ReturnsAsync(true);
        userManager.Setup(m => m.FindByEmailAsync("newdev@pragma.edu.az")).ReturnsAsync((ApplicationUser?)null);
        userManager.Setup(m => m.GenerateChangeEmailTokenAsync(user, "newdev@pragma.edu.az")).ReturnsAsync("raw-tok");
        userManager.Setup(m => m.UpdateAsync(user)).ReturnsAsync(IdentityResult.Success);

        var audit = new Mock<IAuditLogService>();
        var emailSender = new Mock<IEmailSender>();
        emailSender.Setup(e => e.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new SmtpNotConfiguredException("Missing SMTP"));
        var pub = new Mock<ICertificatePublicSettings>();
        pub.Setup(p => p.GetPublicBaseUrl()).Returns("http://localhost:5298");
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();

        var devService = new AccountService(
            userManager.Object,
            new Mock<ITokenService>().Object,
            audit.Object,
            emailSender.Object,
            pub.Object,
            cfg,
            new Mock<ILogger<AccountService>>().Object,
            new FakeHostEnvironment("Development"));

        var devRes = await devService.ChangeEmailAsync(user.Id, new ChangeEmailRequest(pw, "newdev@pragma.edu.az"));
        Assert.True(devRes.IsSuccess);
        Assert.False(devRes.Value.ConfirmationSent);
        Assert.True(devRes.Value.DevConsoleFallback);
        Assert.Equal("newdev@pragma.edu.az", user.PendingEmail);

        // Production must still fail cleanly without saving PendingEmail
        user.PendingEmail = null;
        var prodService = new AccountService(
            userManager.Object,
            new Mock<ITokenService>().Object,
            audit.Object,
            emailSender.Object,
            pub.Object,
            cfg,
            new Mock<ILogger<AccountService>>().Object,
            new FakeHostEnvironment("Production"));

        var prodRes = await prodService.ChangeEmailAsync(user.Id, new ChangeEmailRequest(pw, "newdev@pragma.edu.az"));
        Assert.True(prodRes.IsFailure);
        Assert.Equal("Account.SmtpNotConfigured", prodRes.Error.Code);
        Assert.Null(user.PendingEmail);
    }

    // ==========================================
    // PHASE B UNIT TESTS
    // ==========================================

    [Fact]
    public void AdminUserDtos_NeverExposePasswordHashOrSecurityStamp()
    {
        var dtoTypes = new[]
        {
            typeof(AdminUserListItemDto),
            typeof(AdminUserDetailDto),
            typeof(CreateStaffUserResultDto)
        };

        foreach (var t in dtoTypes)
        {
            var names = t.GetProperties().Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Assert.DoesNotContain("PasswordHash", names);
            Assert.DoesNotContain("SecurityStamp", names);
            Assert.DoesNotContain("ConcurrencyStamp", names);
        }
    }

    [Fact]
    public async Task AdminService_CreateStaffUser_ValidatesRole_GeneratesCompliantPassword_AndDoesNotLogPassword()
    {
        using var context = CreateInMemoryContext();
        var userManager = CreateMockUserManager(context);
        var roleManager = CreateMockRoleManager();
        var audit = new Mock<IAuditLogService>();

        string? capturedAuditDetails = null;
        audit.Setup(a => a.LogAsync(
                It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback<Guid?, string?, string, string, string, string, string?, CancellationToken>((_, _, _, _, _, details, _, _) => capturedAuditDetails = details)
            .Returns(Task.CompletedTask);

        roleManager.Setup(r => r.RoleExistsAsync(It.IsAny<string>())).ReturnsAsync(true);
        userManager.Setup(m => m.FindByEmailAsync(It.IsAny<string>())).ReturnsAsync((ApplicationUser?)null);
        userManager.Setup(m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>())).ReturnsAsync(IdentityResult.Success);
        userManager.Setup(m => m.AddToRoleAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>())).ReturnsAsync(IdentityResult.Success);

        var service = new AdminService(userManager.Object, roleManager.Object, context, audit.Object);
        var adminId = Guid.NewGuid();

        // Reject invalid role (Admin / Student)
        var badRoleRes = await service.CreateStaffUserAsync(new CreateStaffUserDto("Test", "a@b.az", UserRoles.Admin), adminId, "admin@pragma.edu.az");
        Assert.True(badRoleRes.IsFailure);
        Assert.Equal("Admin.InvalidStaffRole", badRoleRes.Error.Code);

        // Valid Teacher creation
        var okRes = await service.CreateStaffUserAsync(new CreateStaffUserDto("Orxan Məmmədov", "orxan@pragma.edu.az", UserRoles.Teacher), adminId, "admin@pragma.edu.az");
        Assert.True(okRes.IsSuccess);
        Assert.Equal(UserRoles.Teacher, okRes.Value.Role);
        Assert.Empty(PasswordPolicy.Validate(okRes.Value.TemporaryPassword));
        Assert.NotNull(capturedAuditDetails);
        Assert.DoesNotContain(okRes.Value.TemporaryPassword, capturedAuditDetails!);
    }

    [Fact]
    public async Task AdminService_GrantAndRevokePro_And_LastAdminLockProtection_Work()
    {
        using var context = CreateInMemoryContext();
        var userManager = CreateMockUserManager(context);
        var roleManager = CreateMockRoleManager();
        var audit = new Mock<IAuditLogService>();

        var student = new ApplicationUser { Id = Guid.NewGuid(), Email = "st@pragma.edu.az", IsActive = true };
        var lastAdmin = new ApplicationUser { Id = Guid.NewGuid(), Email = "last@pragma.edu.az", IsActive = true };

        userManager.Setup(m => m.FindByIdAsync(student.Id.ToString())).ReturnsAsync(student);
        userManager.Setup(m => m.FindByIdAsync(lastAdmin.Id.ToString())).ReturnsAsync(lastAdmin);
        userManager.Setup(m => m.UpdateAsync(It.IsAny<ApplicationUser>())).ReturnsAsync(IdentityResult.Success);
        userManager.Setup(m => m.IsInRoleAsync(lastAdmin, UserRoles.Admin)).ReturnsAsync(true);
        userManager.Setup(m => m.GetUsersInRoleAsync(UserRoles.Admin)).ReturnsAsync([lastAdmin]);

        var service = new AdminService(userManager.Object, roleManager.Object, context, audit.Object);
        var callingAdmin = Guid.NewGuid();

        // Invalid months rejected
        var badGrant = await service.GrantProAsync(student.Id, 0, callingAdmin, "admin@pragma.edu.az");
        Assert.True(badGrant.IsFailure);

        // Valid 6-month Pro grant
        var grantRes = await service.GrantProAsync(student.Id, 6, callingAdmin, "admin@pragma.edu.az");
        Assert.True(grantRes.IsSuccess);
        Assert.True(student.IsProActive);
        Assert.NotNull(student.ProExpiresAtUtc);
        Assert.True(student.ProExpiresAtUtc > DateTime.UtcNow.AddMonths(5));

        // Revoke Pro
        var revokeRes = await service.RevokeProAsync(student.Id, callingAdmin, "admin@pragma.edu.az");
        Assert.True(revokeRes.IsSuccess);
        Assert.False(student.IsProActive);
        Assert.Null(student.ProExpiresAtUtc);

        // Cannot lock last active admin
        var lockLastRes = await service.ToggleUserLockAsync(lastAdmin.Id, callingAdmin, "admin@pragma.edu.az");
        Assert.True(lockLastRes.IsFailure);
        Assert.Equal("Admin.LastAdmin", lockLastRes.Error.Code);

        audit.Verify(a => a.LogAsync(callingAdmin, "admin@pragma.edu.az", "UserProGranted", "User", student.Id.ToString(), It.IsAny<string>(), null, It.IsAny<CancellationToken>()), Times.Once);
        audit.Verify(a => a.LogAsync(callingAdmin, "admin@pragma.edu.az", "UserProRevoked", "User", student.Id.ToString(), It.IsAny<string>(), null, It.IsAny<CancellationToken>()), Times.Once);
    }
}
