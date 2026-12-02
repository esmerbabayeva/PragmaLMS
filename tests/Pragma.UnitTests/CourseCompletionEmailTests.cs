using Microsoft.EntityFrameworkCore;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Certificates;
using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class CourseCompletionEmailTests
{
    private static AppDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static Mock<IUserLookupService> Lookup(string? language = "az")
    {
        var lookup = new Mock<IUserLookupService>();
        lookup.Setup(l => l.GetUserByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync((Guid id, CancellationToken _) => new UserBasicInfoDto(id, "Morena <Watts>", "morena@example.com", PreferredLanguage: language));
        return lookup;
    }

    private static async Task<(Guid StudentId, Course Course, Lesson Lesson)> SeedAsync(AppDbContext db, DeliveryMode mode)
    {
        var studentId = Guid.NewGuid();
        var course = new Course { Title = "Frontend", Slug = "fe-" + Guid.NewGuid().ToString("N")[..6], InstructorId = Guid.NewGuid(), DeliveryMode = mode, Status = CourseStatus.Published };
        var module = new Module { Title = "M", OrderIndex = 1, Course = course };
        var lesson = new Lesson { Title = "L1", OrderIndex = 1, Module = module };
        db.Courses.Add(course);
        db.Lessons.Add(lesson);
        db.Enrollments.Add(new Enrollment { CourseId = course.Id, StudentId = studentId });
        await db.SaveChangesAsync();
        return (studentId, course, lesson);
    }

    private static LearningProgressService Progress(AppDbContext db, Guid studentId, ICourseCompletionMailer mailer, ICertificateService? certificates = null)
    {
        var user = new Mock<ICurrentUserService>();
        user.Setup(u => u.UserId).Returns(studentId);
        var access = new Mock<ICourseAccessService>();
        access.Setup(a => a.CanAccessLessonAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        return new LearningProgressService(db, user.Object, access.Object, certificates: certificates, completionMailer: mailer);
    }

    [Theory]
    [InlineData("az", "Təbriklər!", "Sertifikatı doğrula")]
    [InlineData("en", "Congratulations!", "Verify certificate")]
    [InlineData("ru", "Поздравляем!", "Проверить сертификат")]
    public void Build_UsesPreferredLanguage_AndContainsVerifyLink(string lang, string subjectStart, string verifyText)
    {
        var email = CourseCompletionMailer.Build(lang, "Morena", "Frontend", DeliveryMode.Cohort, CertificateType.Diploma, "PRAGMA-DIP-2026-ABC", "https://pragma.test");

        Assert.StartsWith(subjectStart, email.Subject);
        Assert.Contains("Frontend", email.Subject);
        Assert.Contains("https://pragma.test/verify/PRAGMA-DIP-2026-ABC", email.HtmlBody);
        Assert.Contains(verifyText, email.HtmlBody);
    }

    [Fact]
    public void Build_EncodesHtml_AndLabelsCertificateType()
    {
        var cohort = CourseCompletionMailer.Build("az", "<b>X</b>", "C# <101>", DeliveryMode.Cohort, CertificateType.Attendance, "C1", "https://p");
        var selfPaced = CourseCompletionMailer.Build("xx", "Y", "AI", DeliveryMode.SelfPaced, CertificateType.Diploma, null, "https://p");

        Assert.DoesNotContain("<b>X</b>", cohort.HtmlBody);
        Assert.Contains("&lt;b&gt;X&lt;/b&gt;", cohort.HtmlBody);
        Assert.Contains("Dərsdə iştirak sertifikatı", cohort.HtmlBody);
        Assert.Contains("Kurs tamamlama sertifikatı", selfPaced.HtmlBody);
        Assert.DoesNotContain("/verify/", selfPaced.HtmlBody);
    }

    [Fact]
    public async Task Mailer_SendsOnlyOnce_AndStoresFlag()
    {
        await using var db = CreateDb();
        var (studentId, course, _) = await SeedAsync(db, DeliveryMode.Cohort);
        var sender = new Mock<IEmailSender>();
        var mailer = new CourseCompletionMailer(db, Lookup("en").Object, sender.Object);

        Assert.True(await mailer.SendOnceAsync(studentId, course.Id, "CODE-1", CertificateType.Diploma));
        Assert.False(await mailer.SendOnceAsync(studentId, course.Id, "CODE-1", CertificateType.Diploma));

        sender.Verify(s => s.SendAsync("morena@example.com", It.Is<string>(x => x.StartsWith("Congratulations")), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.NotNull((await db.Enrollments.AsNoTracking().SingleAsync()).CompletionEmailSentUtc);
    }

    [Fact]
    public async Task Mailer_SmtpFailure_DoesNotThrow_AndLeavesFlagEmpty()
    {
        await using var db = CreateDb();
        var (studentId, course, _) = await SeedAsync(db, DeliveryMode.Cohort);
        var sender = new Mock<IEmailSender>();
        sender.Setup(s => s.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
              .ThrowsAsync(new SmtpNotConfiguredException("SMTP yoxdur"));

        var sent = await new CourseCompletionMailer(db, Lookup().Object, sender.Object).SendOnceAsync(studentId, course.Id, null, null);

        Assert.False(sent);
        Assert.Null((await db.Enrollments.AsNoTracking().SingleAsync()).CompletionEmailSentUtc);
    }

    [Fact]
    public async Task SelfPaced_FirstCompletion_SendsEmailWithVerifyLink_ReCompletionDoesNot()
    {
        await using var db = CreateDb();
        var (studentId, course, lesson) = await SeedAsync(db, DeliveryMode.SelfPaced);
        var sender = new Mock<IEmailSender>();
        var certificates = new Mock<ICertificateService>();
        certificates.Setup(c => c.GenerateCertificateForStudentAsync(course.Id, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<CertificateDto>.Success(new CertificateDto(Guid.NewGuid(), course.Id, null, CertificateType.Diploma, "PRAGMA-2026-FRON-1", "v", "M", "Frontend", "I", 100, DateTime.UtcNow, "url")));
        var progress = Progress(db, studentId, new CourseCompletionMailer(db, Lookup().Object, sender.Object), certificates.Object);

        await progress.ToggleLessonCompleteAsync(lesson.Id);
        await progress.ToggleLessonCompleteAsync(lesson.Id);
        await progress.ToggleLessonCompleteAsync(lesson.Id);

        Assert.True((await db.Enrollments.AsNoTracking().SingleAsync()).IsCompleted);
        sender.Verify(s => s.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.Is<string>(b => b.Contains("/verify/PRAGMA-2026-FRON-1")), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SelfPaced_SmtpFailure_KeepsCourseCompleted()
    {
        await using var db = CreateDb();
        var (studentId, _, lesson) = await SeedAsync(db, DeliveryMode.SelfPaced);
        var sender = new Mock<IEmailSender>();
        sender.Setup(s => s.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
              .ThrowsAsync(new InvalidOperationException("smtp down"));

        var result = await Progress(db, studentId, new CourseCompletionMailer(db, Lookup().Object, sender.Object)).ToggleLessonCompleteAsync(lesson.Id);

        Assert.True(result.IsSuccess);
        var enrollment = await db.Enrollments.AsNoTracking().SingleAsync();
        Assert.True(enrollment.IsCompleted);
        Assert.Null(enrollment.CompletionEmailSentUtc);
    }

    [Fact]
    public async Task CohortCourse_LessonCompletion_DoesNotSendEmail()
    {
        await using var db = CreateDb();
        var (studentId, _, lesson) = await SeedAsync(db, DeliveryMode.Cohort);
        var sender = new Mock<IEmailSender>();

        await Progress(db, studentId, new CourseCompletionMailer(db, Lookup().Object, sender.Object)).ToggleLessonCompleteAsync(lesson.Id);

        sender.Verify(s => s.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CohortCertificateIssuance_SendsEmailOnce()
    {
        await using var db = CreateDb();
        var (studentId, course, _) = await SeedAsync(db, DeliveryMode.Cohort);
        var teacherId = Guid.NewGuid();
        course.InstructorId = teacherId;
        var cohort = new Cohort { Name = "FE-1", CourseId = course.Id, TeacherId = teacherId, Status = CohortStatus.Finished, StartDate = DateTime.UtcNow.AddMonths(-3) };
        db.Cohorts.Add(cohort);
        db.CohortEnrollments.Add(new CohortEnrollment { Cohort = cohort, StudentId = studentId, OfficialFinalScore = 85m, IsProvisional = false });
        await db.SaveChangesAsync();
        var sender = new Mock<IEmailSender>();
        var lookup = Lookup();
        lookup.Setup(l => l.GetUsersByIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync(new Dictionary<Guid, UserBasicInfoDto>());
        var mailer = new CourseCompletionMailer(db, lookup.Object, sender.Object);
        var service = new CertificateService(db, Mock.Of<ICurrentUserService>(), lookup.Object, Mock.Of<ICertificateGenerator>(), new CertificateEligibilityPolicy(),
            Mock.Of<IAuditLogService>(), completionMailer: mailer);

        var first = await service.IssueCohortCertificatesAsync(cohort.Id, teacherId, isAdmin: false);
        var second = await service.IssueCohortCertificatesAsync(cohort.Id, teacherId, isAdmin: false);

        Assert.Equal(1, first.Value);
        Assert.Equal(0, second.Value);
        sender.Verify(s => s.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.Is<string>(b => b.Contains("/verify/PRAGMA-DIP-") && b.Contains("Diplom")), It.IsAny<CancellationToken>()), Times.Once);
    }
}
