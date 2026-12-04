using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Announcements;
using Pragma.Application.DTOs.Certificates;
using Pragma.Application.DTOs.Cohorts;
using Pragma.Application.DTOs.Courses;
using Pragma.Application.DTOs.LessonQa;
using Pragma.Application.DTOs.Lessons;
using Pragma.Application.DTOs.Notifications;
using Pragma.Application.Services;
using Pragma.Application.Validators.Announcements;
using Pragma.Application.Validators.Cohorts;
using Pragma.Application.Validators.Courses;
using Pragma.Application.Validators.LessonQa;
using Pragma.Application.Validators.Lessons;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Pragma.Infrastructure.Services;
using UglyToad.PdfPig;
using Xunit;

namespace Pragma.UnitTests;

public class StageRequirementsTests
{
    private static AppDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    #region MƏRHƏLƏ 1: Dərs Q&A Testləri

    [Fact]
    public async Task LessonQa_UnregisteredStudent_ReturnsForbidden403()
    {
        using var context = CreateInMemoryContext();
        var instructorId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        var course = new Course { Title = "C# Nüvə", InstructorId = instructorId, Slug = "csharp-core", Description = "Desc" };
        var module = new Module { Title = "M1", Course = course, OrderIndex = 1 };
        var lesson = new Lesson { Title = "L1", Module = module, OrderIndex = 1 };
        context.Courses.Add(course);
        context.Modules.Add(module);
        context.Lessons.Add(lesson);
        await context.SaveChangesAsync();

        var notifMock = new Mock<INotificationService>();
        var userMock = new Mock<IUserLookupService>();
        var loggerMock = new Mock<ILogger<LessonQaService>>();
        var service = new LessonQaService(context, notifMock.Object, userMock.Object, loggerMock.Object);

        // 1. Oxuma
        var getRes = await service.GetLessonQuestionsAsync(lesson.Id, userId: studentId, isAdmin: false);
        Assert.True(getRes.IsFailure);
        Assert.Equal(ErrorType.Forbidden, getRes.Error.Type);

        // 2. Sual vermə
        var askRes = await service.AskQuestionAsync(lesson.Id, studentId, new CreateLessonQuestionDto("Başlıq", "Mətn"), isAdmin: false);
        Assert.True(askRes.IsFailure);
        Assert.Equal(ErrorType.Forbidden, askRes.Error.Type);
    }

    [Fact]
    public async Task LessonQa_RegisteredStudent_ReturnsSuccess200()
    {
        using var context = CreateInMemoryContext();
        var instructorId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        var course = new Course { Title = "C# Nüvə", InstructorId = instructorId, Slug = "csharp-core-2", Description = "Desc" };
        var module = new Module { Title = "M1", Course = course, OrderIndex = 1 };
        var lesson = new Lesson { Title = "L1", Module = module, OrderIndex = 1 };
        var enrollment = new Enrollment { Course = course, StudentId = studentId };
        context.Courses.Add(course);
        context.Modules.Add(module);
        context.Lessons.Add(lesson);
        context.Enrollments.Add(enrollment);
        await context.SaveChangesAsync();

        var notifMock = new Mock<INotificationService>();
        var userMock = new Mock<IUserLookupService>();
        var loggerMock = new Mock<ILogger<LessonQaService>>();
        var service = new LessonQaService(context, notifMock.Object, userMock.Object, loggerMock.Object);

        var askRes = await service.AskQuestionAsync(lesson.Id, studentId, new CreateLessonQuestionDto("Sual 1", "Məzmun"), isAdmin: false);
        Assert.True(askRes.IsSuccess);
        Assert.Equal("Sual 1", askRes.Value.Title);

        var getRes = await service.GetLessonQuestionsAsync(lesson.Id, userId: studentId, isAdmin: false);
        Assert.True(getRes.IsSuccess);
        Assert.Single(getRes.Value.Items);
    }

    [Fact]
    public async Task LessonQa_DroppedCohortStudent_ReturnsForbidden403()
    {
        using var context = CreateInMemoryContext();
        var instructorId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        var course = new Course { Title = "C# Nüvə", InstructorId = instructorId, Slug = "csharp-core-3", Description = "Desc" };
        var module = new Module { Title = "M1", Course = course, OrderIndex = 1 };
        var lesson = new Lesson { Title = "L1", Module = module, OrderIndex = 1 };
        var cohort = new Cohort { Name = "CS-01", Course = course, TeacherId = teacherId };
        var enrollment = new CohortEnrollment { Cohort = cohort, StudentId = studentId, Status = CohortEnrollmentStatus.Dropped };

        context.Courses.Add(course);
        context.Modules.Add(module);
        context.Lessons.Add(lesson);
        context.Cohorts.Add(cohort);
        context.CohortEnrollments.Add(enrollment);
        await context.SaveChangesAsync();

        var notifMock = new Mock<INotificationService>();
        var userMock = new Mock<IUserLookupService>();
        var loggerMock = new Mock<ILogger<LessonQaService>>();
        var service = new LessonQaService(context, notifMock.Object, userMock.Object, loggerMock.Object);

        var askRes = await service.AskQuestionAsync(lesson.Id, studentId, new CreateLessonQuestionDto("Sual", "Mətn"), isAdmin: false);
        Assert.True(askRes.IsFailure);
        Assert.Equal(ErrorType.Forbidden, askRes.Error.Type);
    }

    [Fact]
    public async Task LessonQa_OtherCourseInstructor_ReturnsForbidden403()
    {
        using var context = CreateInMemoryContext();
        var instructorId = Guid.NewGuid();
        var otherInstructorId = Guid.NewGuid();

        var course = new Course { Title = "C# Nüvə", InstructorId = instructorId, Slug = "csharp-core-4", Description = "Desc" };
        var module = new Module { Title = "M1", Course = course, OrderIndex = 1 };
        var lesson = new Lesson { Title = "L1", Module = module, OrderIndex = 1 };
        context.Courses.Add(course);
        context.Modules.Add(module);
        context.Lessons.Add(lesson);
        await context.SaveChangesAsync();

        var notifMock = new Mock<INotificationService>();
        var userMock = new Mock<IUserLookupService>();
        var loggerMock = new Mock<ILogger<LessonQaService>>();
        var service = new LessonQaService(context, notifMock.Object, userMock.Object, loggerMock.Object);

        var getRes = await service.GetLessonQuestionsAsync(lesson.Id, userId: otherInstructorId, isAdmin: false);
        Assert.True(getRes.IsFailure);
        Assert.Equal(ErrorType.Forbidden, getRes.Error.Type);
    }

    [Fact]
    public async Task LessonQa_CourseInstructorCohortTeacherAndAdmin_ReturnsSuccess200()
    {
        using var context = CreateInMemoryContext();
        var instructorId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var adminId = Guid.NewGuid();

        var course = new Course { Title = "C# Nüvə", InstructorId = instructorId, Slug = "csharp-core-5", Description = "Desc" };
        var module = new Module { Title = "M1", Course = course, OrderIndex = 1 };
        var lesson = new Lesson { Title = "L1", Module = module, OrderIndex = 1 };
        var cohort = new Cohort { Name = "CS-02", Course = course, TeacherId = teacherId };
        context.Courses.Add(course);
        context.Modules.Add(module);
        context.Lessons.Add(lesson);
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var notifMock = new Mock<INotificationService>();
        var userMock = new Mock<IUserLookupService>();
        var loggerMock = new Mock<ILogger<LessonQaService>>();
        var service = new LessonQaService(context, notifMock.Object, userMock.Object, loggerMock.Object);

        // Course instructor
        var instructorRes = await service.GetLessonQuestionsAsync(lesson.Id, userId: instructorId, isAdmin: false);
        Assert.True(instructorRes.IsSuccess);

        // Cohort teacher
        var teacherRes = await service.GetLessonQuestionsAsync(lesson.Id, userId: teacherId, isAdmin: false);
        Assert.True(teacherRes.IsSuccess);

        // Admin
        var adminRes = await service.GetLessonQuestionsAsync(lesson.Id, userId: adminId, isAdmin: true);
        Assert.True(adminRes.IsSuccess);
    }

    [Fact]
    public void LessonQaValidators_LengthConstraints_Enforced()
    {
        var qValidator = new CreateLessonQuestionValidator();
        var aValidator = new CreateLessonAnswerValidator();

        // 2001 chars question content -> 400
        var longQuestionDto = new CreateLessonQuestionDto("Title", new string('a', 2001), 0);
        var qRes = qValidator.Validate(longQuestionDto);
        Assert.False(qRes.IsValid);
        Assert.Contains(qRes.Errors, e => e.PropertyName == nameof(CreateLessonQuestionDto.Content));

        // 4001 chars answer content -> 400
        var longAnswerDto = new CreateLessonAnswerDto(new string('a', 4001));
        var aRes = aValidator.Validate(longAnswerDto);
        Assert.False(aRes.IsValid);
        Assert.Contains(aRes.Errors, e => e.PropertyName == nameof(CreateLessonAnswerDto.Content));
    }

    #endregion

    #region MƏRHƏLƏ 2: Elanlar və Bildirişlər Testləri

    [Fact]
    public async Task Announcement_InstructorCreatesForCohort_DispatchesBulkNotificationWithSingleSaveChanges()
    {
        using var context = CreateInMemoryContext();
        var instructorId = Guid.NewGuid();
        var student1 = Guid.NewGuid();
        var student2 = Guid.NewGuid();

        var course = new Course { Title = "React", InstructorId = instructorId, Slug = "react-1", Description = "Desc" };
        var cohort = new Cohort { Name = "R-01", Course = course, TeacherId = Guid.NewGuid() };
        cohort.Enrollments.Add(new CohortEnrollment { Cohort = cohort, StudentId = student1 });
        cohort.Enrollments.Add(new CohortEnrollment { Cohort = cohort, StudentId = student2 });
        context.Courses.Add(course);
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var emailMock = new Mock<IEmailSender>();
        var userLookupMock = new Mock<IUserLookupService>();
        var notifLoggerMock = new Mock<ILogger<NotificationService>>();
        var notifService = new NotificationService(context, emailMock.Object, userLookupMock.Object, notifLoggerMock.Object);

        var annLoggerMock = new Mock<ILogger<AnnouncementService>>();
        var annService = new AnnouncementService(context, notifService, userLookupMock.Object, annLoggerMock.Object);

        var createRes = await annService.CreateAnnouncementAsync(
            new CreateAnnouncementDto("Qrup Dərsi", "Sabah dərs var", CohortId: cohort.Id),
            authorId: instructorId,
            isAdmin: false
        );

        Assert.True(createRes.IsSuccess);
        var notifications = await context.Notifications.ToListAsync();
        Assert.Equal(2, notifications.Count);
        Assert.All(notifications, n => Assert.Equal(NotificationType.Announcement, n.Type));
    }

    [Fact]
    public async Task Announcement_OtherInstructor_ReturnsForbidden403()
    {
        using var context = CreateInMemoryContext();
        var instructorId = Guid.NewGuid();
        var otherInstructorId = Guid.NewGuid();

        var course = new Course { Title = "Vue", InstructorId = instructorId, Slug = "vue-1", Description = "Desc" };
        var cohort = new Cohort { Name = "V-01", Course = course, TeacherId = Guid.NewGuid() };
        context.Courses.Add(course);
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var notifMock = new Mock<INotificationService>();
        var userMock = new Mock<IUserLookupService>();
        var annLoggerMock = new Mock<ILogger<AnnouncementService>>();
        var annService = new AnnouncementService(context, notifMock.Object, userMock.Object, annLoggerMock.Object);

        var res = await annService.CreateAnnouncementAsync(
            new CreateAnnouncementDto("Elan", "Mətn", CohortId: cohort.Id),
            authorId: otherInstructorId,
            isAdmin: false
        );

        Assert.True(res.IsFailure);
        Assert.Equal(ErrorType.Forbidden, res.Error.Type);
    }

    [Fact]
    public async Task Announcement_TeacherCreatesGlobalAnnouncement_ReturnsForbidden403()
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();

        var notifMock = new Mock<INotificationService>();
        var userMock = new Mock<IUserLookupService>();
        var annLoggerMock = new Mock<ILogger<AnnouncementService>>();
        var annService = new AnnouncementService(context, notifMock.Object, userMock.Object, annLoggerMock.Object);

        var res = await annService.CreateAnnouncementAsync(
            new CreateAnnouncementDto("Qlobal", "Mətn", CohortId: null),
            authorId: teacherId,
            isAdmin: false
        );

        Assert.True(res.IsFailure);
        Assert.Equal(ErrorType.Forbidden, res.Error.Type);
    }

    [Fact]
    public void Announcement_Validator_EnforcesLengthConstraints()
    {
        var validator = new CreateAnnouncementValidator();
        var longDto = new CreateAnnouncementDto("Title", new string('b', 4001), null);
        var res = validator.Validate(longDto);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.PropertyName == nameof(CreateAnnouncementDto.Content));
    }

    [Fact]
    public async Task NotificationService_ReadOtherUsersNotification_ReturnsNotFound404()
    {
        using var context = CreateInMemoryContext();
        var user1 = Guid.NewGuid();
        var user2 = Guid.NewGuid();

        var notif = new Notification { UserId = user1, Title = "T1", Message = "M1", IsRead = false };
        context.Notifications.Add(notif);
        await context.SaveChangesAsync();

        var notifService = new NotificationService(context, Mock.Of<IEmailSender>(), Mock.Of<IUserLookupService>(), Mock.Of<ILogger<NotificationService>>());

        // user2 başqasının bildirişini oxumağa cəhd edir
        var res = await notifService.MarkAsReadAsync(notif.Id, userId: user2);
        Assert.True(res.IsFailure);
        Assert.Equal(ErrorType.NotFound, res.Error.Type);
    }

    [Fact]
    public async Task NotificationService_MarkAllAsRead_DoesNotAffectOtherUsers()
    {
        using var context = CreateInMemoryContext();
        var user1 = Guid.NewGuid();
        var user2 = Guid.NewGuid();

        var notif1 = new Notification { UserId = user1, Title = "T1", Message = "M1", IsRead = false };
        var notif2 = new Notification { UserId = user2, Title = "T2", Message = "M2", IsRead = false };
        context.Notifications.AddRange(notif1, notif2);
        await context.SaveChangesAsync();

        var notifService = new NotificationService(context, Mock.Of<IEmailSender>(), Mock.Of<IUserLookupService>(), Mock.Of<ILogger<NotificationService>>());

        var res = await notifService.MarkAllAsReadAsync(user1);
        Assert.True(res.IsSuccess);

        var n1 = await context.Notifications.FindAsync(notif1.Id);
        var n2 = await context.Notifications.FindAsync(notif2.Id);

        Assert.True(n1!.IsRead);
        Assert.False(n2!.IsRead); // user2-nin bildirişi dəyişməz qalır
    }

    #endregion

    #region MƏRHƏLƏ 3: Sertifikat Testləri

    private class MockCertPublicSettings : ICertificatePublicSettings
    {
        public string PublicBaseUrl { get; set; } = "https://custom.lms.az";
        public string? GetPublicBaseUrl() => PublicBaseUrl;
        public bool ShowGrade { get; set; } = false;
        public bool ShowFullName { get; set; } = true;
    }

    [Fact]
    public async Task Certificate_IssueTwice_ReturnsSameActiveCertificate()
    {
        using var context = CreateInMemoryContext();
        var studentId = Guid.NewGuid();
        var course = new Course { Title = "Angular", Slug = "angular-1", Description = "Desc" };
        var enrollment = new Enrollment { Course = course, StudentId = studentId, ProgressPercentage = 100 };
        context.Courses.Add(course);
        context.Enrollments.Add(enrollment);
        await context.SaveChangesAsync();

        var settings = new MockCertPublicSettings();
        var currentUserMock = new Mock<ICurrentUserService>();
        currentUserMock.Setup(u => u.UserId).Returns(studentId);
        var userLookupMock = new Mock<IUserLookupService>();
        userLookupMock.Setup(u => u.GetUserByIdAsync(studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserBasicInfoDto(studentId, "Test Tələbə", "student@pragma.az"));

        var service = new CertificateService(
            context,
            currentUserMock.Object,
            userLookupMock.Object,
            new QuestPdfCertificateGenerator(),
            new CertificateEligibilityPolicy(),
            Mock.Of<IAuditLogService>(),
            Mock.Of<INotificationService>(),
            settings
        );

        var res1 = await service.GenerateCertificateAsync(course.Id);
        Assert.True(res1.IsSuccess);

        var res2 = await service.GenerateCertificateAsync(course.Id);
        Assert.True(res2.IsSuccess);

        Assert.Equal(res1.Value.CertificateCode, res2.Value.CertificateCode);
        var certCount = await context.Certificates.CountAsync(c => c.StudentId == studentId && c.CourseId == course.Id);
        Assert.Equal(1, certCount);
    }

    [Fact]
    public async Task Certificate_PublicVerify_ShowGradeAndShowFullName_Toggles()
    {
        using var context = CreateInMemoryContext();
        var studentId = Guid.NewGuid();
        var course = new Course { Title = "DevOps", Slug = "devops-1", Description = "Desc" };
        var cert = new Certificate
        {
            StudentId = studentId,
            Course = course,
            StudentFullName = "Əhməd Bəkirov",
            CertificateCode = "PRAGMA-2026-DEVOPS-0123456789",
            VerificationCode = "abcdef0123456789abcdef0123456789",
            Type = CertificateType.Diploma,
            GradePercentage = 88.5,
            IssuedAtUtc = DateTime.UtcNow
        };
        context.Courses.Add(course);
        context.Certificates.Add(cert);
        await context.SaveChangesAsync();

        var currentUserMock = new Mock<ICurrentUserService>();
        var userLookupMock = new Mock<IUserLookupService>();

        // 1. Default: ShowGrade = false -> GradePercentage null
        var defaultSettings = new MockCertPublicSettings { ShowGrade = false, ShowFullName = true };
        var service1 = new CertificateService(context, currentUserMock.Object, userLookupMock.Object, new QuestPdfCertificateGenerator(), new CertificateEligibilityPolicy(), Mock.Of<IAuditLogService>(), Mock.Of<INotificationService>(), defaultSettings);

        var verify1 = await service1.VerifyCertificateAsync(cert.CertificateCode);
        Assert.True(verify1.IsSuccess);
        Assert.Null(verify1.Value.GradePercentage);
        Assert.Equal("Əhməd Bəkirov", verify1.Value.StudentFullName);

        // 2. ShowGrade = true, ShowFullName = false -> Masked name
        var customSettings = new MockCertPublicSettings { ShowGrade = true, ShowFullName = false };
        var service2 = new CertificateService(context, currentUserMock.Object, userLookupMock.Object, new QuestPdfCertificateGenerator(), new CertificateEligibilityPolicy(), Mock.Of<IAuditLogService>(), Mock.Of<INotificationService>(), customSettings);

        var verify2 = await service2.VerifyCertificateAsync(cert.VerificationCode); // Həm VerificationCode ilə
        Assert.True(verify2.IsSuccess);
        Assert.Equal(88.5, verify2.Value.GradePercentage);
        Assert.Equal("Ə**** B******", verify2.Value.StudentFullName);
    }

    [Fact]
    public async Task Certificate_PublicVerify_RevokedCertificate_ReturnsStatusRevoked()
    {
        using var context = CreateInMemoryContext();
        var course = new Course { Title = "Security", Slug = "sec-1", Description = "Desc" };
        var cert = new Certificate
        {
            StudentId = Guid.NewGuid(),
            Course = course,
            StudentFullName = "Tələbə",
            CertificateCode = "PRAGMA-2026-SEC-0123456789",
            VerificationCode = "112233445566778899aabbccddeeff00",
            Type = CertificateType.Diploma,
            IsRevoked = true,
            RevokedAtUtc = DateTime.UtcNow,
            RevokedReason = "Akademik pozuntu",
            IssuedAtUtc = DateTime.UtcNow
        };
        context.Courses.Add(course);
        context.Certificates.Add(cert);
        await context.SaveChangesAsync();

        var service = new CertificateService(context, Mock.Of<ICurrentUserService>(), Mock.Of<IUserLookupService>(), new QuestPdfCertificateGenerator(), new CertificateEligibilityPolicy(), Mock.Of<IAuditLogService>(), Mock.Of<INotificationService>(), new MockCertPublicSettings());
        var res = await service.VerifyCertificateAsync(cert.CertificateCode);

        Assert.True(res.IsSuccess);
        Assert.True(res.Value.IsRevoked);
        Assert.False(res.Value.IsValid);
    }

    [Fact]
    public async Task Certificate_PublicVerify_NotFound_ReturnsNotFoundStatus()
    {
        using var context = CreateInMemoryContext();
        var service = new CertificateService(context, Mock.Of<ICurrentUserService>(), Mock.Of<IUserLookupService>(), new QuestPdfCertificateGenerator(), new CertificateEligibilityPolicy(), Mock.Of<IAuditLogService>(), Mock.Of<INotificationService>(), new MockCertPublicSettings());
        var res = await service.VerifyCertificateAsync("NON-EXISTENT-CODE");

        Assert.True(res.IsSuccess);
        Assert.False(res.Value.IsValid);
        Assert.False(res.Value.IsRevoked);
    }

    [Fact]
    public async Task Certificate_DownloadById_ReturnsValidPdfBytes()
    {
        using var context = CreateInMemoryContext();
        var studentId = Guid.NewGuid();
        var course = new Course { Title = "Cloud", Slug = "cloud-1", Description = "Desc" };
        var cert = new Certificate
        {
            StudentId = studentId,
            Course = course,
            StudentFullName = "Əli Əliyev",
            CertificateCode = "PRAGMA-2026-CLOUD-0123456789",
            VerificationCode = "99887766554433221100aabbccddeeff",
            Type = CertificateType.Diploma,
            GradePercentage = 95.0,
            IssuedAtUtc = DateTime.UtcNow
        };
        context.Courses.Add(course);
        context.Certificates.Add(cert);
        await context.SaveChangesAsync();

        var currentUserMock = new Mock<ICurrentUserService>();
        currentUserMock.Setup(u => u.UserId).Returns(studentId);

        var service = new CertificateService(context, currentUserMock.Object, Mock.Of<IUserLookupService>(), new QuestPdfCertificateGenerator(), new CertificateEligibilityPolicy(), Mock.Of<IAuditLogService>(), Mock.Of<INotificationService>(), new MockCertPublicSettings());

        // 1. Doğru tələbə yükləyir -> OK
        var dlRes = await service.DownloadCertificateByIdPdfAsync(cert.Id);
        Assert.True(dlRes.IsSuccess);
        Assert.NotEmpty(dlRes.Value.Content);
        Assert.Contains(".pdf", dlRes.Value.FileName);

        // 2. Başqa tələbə yükləməyə çalışır -> 403 Forbidden
        var otherUserMock = new Mock<ICurrentUserService>();
        otherUserMock.Setup(u => u.UserId).Returns(Guid.NewGuid());
        var forbiddenService = new CertificateService(context, otherUserMock.Object, Mock.Of<IUserLookupService>(), new QuestPdfCertificateGenerator(), new CertificateEligibilityPolicy(), Mock.Of<IAuditLogService>(), Mock.Of<INotificationService>(), new MockCertPublicSettings());

        var forbiddenRes = await forbiddenService.DownloadCertificateByIdPdfAsync(cert.Id);
        Assert.True(forbiddenRes.IsFailure);
        Assert.Equal(ErrorType.Forbidden, forbiddenRes.Error.Type);
    }

    [Fact]
    public void Certificate_PdfAzerbaijaniGlyphs_ExtractsAllAzerbaijaniCharacters()
    {
        // 3.6 PDF Azərbaycan hərfləri: "Əsmər Şükürzadə Ğaziyev İsmayıl ıüöçş"
        var generator = new QuestPdfCertificateGenerator();
        var studentName = "Əsmər Şükürzadə Ğaziyev İsmayıl ıüöçş";
        var model = new CertificateRenderModel(
            CertificateCode: "PRAGMA-2026-TEST-AZGLYPHS01",
            StudentFullName: studentName,
            CourseTitle: "Azərbaycan Dili və Proqramlaşdırma Mühəndisliyi",
            InstructorName: "Baş Mühəndis Əşrəf Əliyev",
            IssuedAtUtc: DateTime.UtcNow,
            VerificationUrl: "https://pragma.edu.az/verify/PRAGMA-2026-TEST-AZGLYPHS01",
            Type: CertificateType.Diploma,
            GradePercentage: 99.9
        );

        var pdfBytes = generator.GeneratePdf(model);
        Assert.NotNull(pdfBytes);
        Assert.NotEmpty(pdfBytes);

        // PdfPig ilə mətni çıxar və yoxla
        using var pdfDoc = PdfDocument.Open(pdfBytes);
        Assert.True(pdfDoc.NumberOfPages > 0);

        var page = pdfDoc.GetPage(1);
        var text = page.Text;
        Assert.NotNull(text);

        // Bütün Azərbaycan hərflərinin PDF-də mövcudluğunu yoxla:
        // Ə, ə, Ş, ş, Ğ, ı, ü, ö, ç
        var expectedChars = new[] { 'Ə', 'ə', 'Ş', 'ş', 'Ğ', 'ı', 'ü', 'ö', 'ç' };
        foreach (var ch in expectedChars)
        {
            Assert.Contains(ch, text);
        }
    }

    #endregion

    #region MƏRHƏLƏ 5: Excel Testləri

    [Fact]
    public void ExcelExport_SetTextSafe_FormulaInjectionAndApostropheHandling()
    {
        using var workbook = new ClosedXML.Excel.XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Test Nəticələri");

        var cell1 = worksheet.Cell(1, 1);
        ClosedXMLExcelExporter.SetTextSafe(cell1, "=1+1");
        Assert.False(cell1.HasFormula);
        Assert.Equal("=1+1", cell1.GetString());

        var cell2 = worksheet.Cell(2, 1);
        ClosedXMLExcelExporter.SetTextSafe(cell2, "+1+1");
        Assert.False(cell2.HasFormula);

        var cell3 = worksheet.Cell(3, 1);
        ClosedXMLExcelExporter.SetTextSafe(cell3, "-1+1");
        Assert.False(cell3.HasFormula);

        var cell4 = worksheet.Cell(4, 1);
        ClosedXMLExcelExporter.SetTextSafe(cell4, "@SUM(A1:A10)");
        Assert.False(cell4.HasFormula);

        var cell5 = worksheet.Cell(5, 1);
        ClosedXMLExcelExporter.SetTextSafe(cell5, "\tTAB_VAL");
        Assert.False(cell5.HasFormula);

        var cell6 = worksheet.Cell(6, 1);
        ClosedXMLExcelExporter.SetTextSafe(cell6, "\rCR_VAL");
        Assert.False(cell6.HasFormula);

        // Leading space: Trim olunmur və ilk simvol boşluq olduğu üçün apostrof əlavə olunmur
        var cell7 = worksheet.Cell(7, 1);
        ClosedXMLExcelExporter.SetTextSafe(cell7, " =1+1");
        Assert.False(cell7.HasFormula);
        Assert.Equal(" =1+1", cell7.GetString());

        // Normal mətn
        var cell8 = worksheet.Cell(8, 1);
        ClosedXMLExcelExporter.SetTextSafe(cell8, "https://github.com/student/final-project");
        Assert.Equal("https://github.com/student/final-project", cell8.GetString());
    }

    #endregion

    #region MƏRHƏLƏ 7: URL Validator Testləri

    [Theory]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("data:text/html,<script>alert(1)</script>", false)]
    [InlineData("ftp://files.example.com/project.zip", false)]
    [InlineData("file:///C:/passwords.txt", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("https://github.com/user/my-final-project", true)]
    [InlineData("http://gitlab.com/user/repo", true)]
    public void SubmitFinalProjectValidator_UrlSchemeAndLengthValidation(string url, bool expectedValid)
    {
        var validator = new SubmitFinalProjectValidator();
        var dto = new SubmitFinalProjectDto(url);
        var result = validator.Validate(dto);

        Assert.Equal(expectedValid, result.IsValid);
    }

    [Fact]
    public void SubmitFinalProjectValidator_UrlOver500Chars_ReturnsValidationError()
    {
        var validator = new SubmitFinalProjectValidator();
        var longUrl = "https://example.com/" + new string('a', 500);
        var dto = new SubmitFinalProjectDto(longUrl);
        var result = validator.Validate(dto);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(SubmitFinalProjectDto.Url));
    }

    [Fact]
    public void CourseAndLessonValidators_UrlSchemeEnforced()
    {
        var courseVal = new CreateCourseValidator();
        var courseDto = new CreateCourseDto(
            Title: "Test",
            ShortDescription: "Desc",
            Description: "Full",
            ThumbnailUrl: "javascript:evil()",
            Price: 0,
            IsFree: true,
            Level: CourseLevel.Beginner,
            CategoryId: Guid.NewGuid()
        );
        var courseRes = courseVal.Validate(courseDto);
        Assert.False(courseRes.IsValid);
        Assert.Contains(courseRes.Errors, e => e.PropertyName == nameof(CreateCourseDto.ThumbnailUrl));

        var lessonVal = new CreateLessonValidator();
        var lessonDto = new CreateLessonDto(
            Title: "Dərs",
            OrderIndex: 1,
            Type: LessonType.Video,
            Content: "Məzmun",
            VideoUrl: "data:video/mp4;base64,x",
            DurationSeconds: 600,
            IsPreview: false
        );
        var lessonRes = lessonVal.Validate(lessonDto);
        Assert.False(lessonRes.IsValid);
        Assert.Contains(lessonRes.Errors, e => e.PropertyName == nameof(CreateLessonDto.VideoUrl));
    }

    #endregion
}
