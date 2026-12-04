using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.LiveSession;
using Pragma.Application.Services;
using Pragma.Application.Validators.LiveSessions;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Pragma.Infrastructure.Services;
using Xunit;

namespace Pragma.UnitTests;

public class LiveSessionsUnitTests
{
    private static AppDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    [Theory]
    [InlineData("https://daily.co/room-123", true)]
    [InlineData("https://my-team.daily.co/standup", true)]
    [InlineData("https://zoom.us/j/1234567890", true)]
    [InlineData("https://us04web.zoom.us/j/1234567890", true)]
    [InlineData("https://meet.google.com/abc-defg-hij", true)]
    [InlineData("https://youtube.com/watch?v=dQw4w9WgXcQ", true)]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ", true)]
    [InlineData("https://youtu.be/dQw4w9WgXcQ", true)]
    [InlineData("https://vimeo.com/123456789", true)]
    [InlineData("https://player.vimeo.com/video/123456789", true)]
    [InlineData("https://drive.google.com/file/d/123/view", true)]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("   ", true)]
    public void LiveSessionUrlValidator_AllowedHosts_PassValidation(string? url, bool expectedValid)
    {
        var isValid = LiveSessionUrlValidator.IsValidUrl(url, out var errorMessage);
        Assert.Equal(expectedValid, isValid);
        Assert.Null(errorMessage);
    }

    [Theory]
    [InlineData("http://daily.co/room-123", "https://")]
    [InlineData("http://zoom.us/j/123", "https://")]
    [InlineData("javascript:alert('xss')", "https://")]
    [InlineData("data:text/html;base64,PHNjcmlwdD4=", "https://")]
    [InlineData("vbscript:msgbox(1)", "https://")]
    [InlineData("not-a-valid-url", "URL")]
    [InlineData("https://evil-hacker.com/meeting", "domenlərdən")]
    [InlineData("https://phishing-daily.com/room", "domenlərdən")]
    public void LiveSessionUrlValidator_InvalidOrDangerousUrls_FailValidation(string url, string expectedErrorSubstr)
    {
        var isValid = LiveSessionUrlValidator.IsValidUrl(url, out var errorMessage);
        Assert.False(isValid);
        Assert.NotNull(errorMessage);
        Assert.Contains(expectedErrorSubstr, errorMessage);
    }

    [Fact]
    public async Task DailyLiveRoomProvider_WhenKeyMissing_IsEnabledIsFalseAndGracefullyFails()
    {
        // Arrange
        var inMemoryConfig = new Dictionary<string, string?>
        {
            { "Daily:ApiKey", null }
        };
        var config = new ConfigurationBuilder().AddInMemoryCollection(inMemoryConfig).Build();
        var httpClient = new HttpClient();
        var loggerMock = new Mock<ILogger<DailyLiveRoomProvider>>();

        var provider = new DailyLiveRoomProvider(httpClient, config, loggerMock.Object);

        // Assert
        Assert.False(provider.IsEnabled);

        // Act & Assert calls return Result.Failure with Daily.Disabled
        var roomResult = await provider.CreateRoomAsync("test-room", DateTime.UtcNow.AddHours(2));
        Assert.True(roomResult.IsFailure);
        Assert.Equal("Daily.Disabled", roomResult.Error.Code);

        var tokenResult = await provider.CreateMeetingTokenAsync("test-room", false, DateTime.UtcNow.AddHours(2));
        Assert.True(tokenResult.IsFailure);
        Assert.Equal("Daily.Disabled", tokenResult.Error.Code);

        var recordingsResult = await provider.GetRecordingsAsync("test-room");
        Assert.True(recordingsResult.IsFailure);
        Assert.Equal("Daily.Disabled", recordingsResult.Error.Code);

        var linkResult = await provider.GetRecordingAccessLinkAsync("rec-123");
        Assert.True(linkResult.IsFailure);
        Assert.Equal("Daily.Disabled", linkResult.Error.Code);
    }

    [Fact]
    public async Task JoinLiveSession_StudentBefore10MinutesWindow_ReturnsOutsideWindowForbidden()
    {
        // Arrange
        using var context = CreateInMemoryContext();
        var studentId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();

        var cohort = new Cohort
        {
            Name = "Backend Cohort",
            TeacherId = teacherId
        };
        cohort.Enrollments.Add(new CohortEnrollment
        {
            CohortId = cohort.Id,
            StudentId = studentId,
            Status = CohortEnrollmentStatus.Enrolled
        });

        // Dərs 30 dəqiqə sonraya planlaşdırılıb (pəncərə hələ açılmayıb: 10 dəqiqə qalmış açılmalıdır)
        var session = new LiveSession
        {
            CohortId = cohort.Id,
            Cohort = cohort,
            Title = "Gələcək Canlı Dərs",
            ScheduledStartUtc = DateTime.UtcNow.AddMinutes(30),
            DurationMinutes = 90,
            Status = LiveSessionStatus.Scheduled,
            MeetingUrl = "https://meet.google.com/abc-defg-hij"
        };

        context.Cohorts.Add(cohort);
        context.LiveSessions.Add(session);
        await context.SaveChangesAsync();

        var currentUserServiceMock = new Mock<ICurrentUserService>();
        currentUserServiceMock.Setup(u => u.UserId).Returns(studentId);
        currentUserServiceMock.Setup(u => u.IsInRole(UserRoles.Admin)).Returns(false);

        var accessServiceMock = new Mock<ICourseAccessService>();
        var providerMock = new Mock<ILiveRoomProvider>();
        providerMock.Setup(p => p.IsEnabled).Returns(false);
        var loggerMock = new Mock<ILogger<LiveSessionService>>();
        var notifService = new NotificationService(
            context,
            Mock.Of<IEmailSender>(),
            Mock.Of<IUserLookupService>(),
            Mock.Of<ILogger<NotificationService>>());

        var service = new LiveSessionService(
            context,
            currentUserServiceMock.Object,
            accessServiceMock.Object,
            providerMock.Object,
            loggerMock.Object,
            notificationService: notifService);

        // Act
        var result = await service.JoinLiveSessionAsync(session.Id, studentId, isAdmin: false);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("LiveSession.TeacherNotJoined", result.Error.Code);
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
    }

    [Fact]
    public async Task JoinLiveSession_StudentWithin10MinutesWindow_SucceedsAsNonOwner()
    {
        // Arrange
        using var context = CreateInMemoryContext();
        var studentId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();

        var cohort = new Cohort
        {
            Name = "Backend Cohort",
            TeacherId = teacherId
        };
        cohort.Enrollments.Add(new CohortEnrollment
        {
            CohortId = cohort.Id,
            StudentId = studentId,
            Status = CohortEnrollmentStatus.Enrolled
        });

        var session = new LiveSession
        {
            CohortId = cohort.Id,
            Cohort = cohort,
            Title = "Aktiv Canlı Dərs",
            ScheduledStartUtc = DateTime.UtcNow.AddMinutes(5),
            DurationMinutes = 90,
            Status = LiveSessionStatus.Live,
            LastHeartbeatUtc = DateTime.UtcNow,
            MeetingUrl = "https://meet.google.com/abc-defg-hij"
        };

        context.Cohorts.Add(cohort);
        context.LiveSessions.Add(session);
        await context.SaveChangesAsync();

        var currentUserServiceMock = new Mock<ICurrentUserService>();
        currentUserServiceMock.Setup(u => u.UserId).Returns(studentId);
        currentUserServiceMock.Setup(u => u.IsInRole(UserRoles.Admin)).Returns(false);

        var accessServiceMock = new Mock<ICourseAccessService>();
        var providerMock = new Mock<ILiveRoomProvider>();
        providerMock.Setup(p => p.IsEnabled).Returns(false);
        var loggerMock = new Mock<ILogger<LiveSessionService>>();
        var notifService = new NotificationService(
            context,
            Mock.Of<IEmailSender>(),
            Mock.Of<IUserLookupService>(),
            Mock.Of<ILogger<NotificationService>>());

        var service = new LiveSessionService(
            context,
            currentUserServiceMock.Object,
            accessServiceMock.Object,
            providerMock.Object,
            loggerMock.Object,
            notificationService: notifService);

        // Act
        var result = await service.JoinLiveSessionAsync(session.Id, studentId, isAdmin: false);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.False(result.Value.IsOwner);
        Assert.Equal("https://meet.google.com/abc-defg-hij", result.Value.MeetingUrl);
    }

    [Fact]
    public async Task JoinLiveSession_TeacherJoining60MinutesBefore_SucceedsAsOwner()
    {
        // Arrange
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();

        var cohort = new Cohort
        {
            Name = "Backend Cohort",
            TeacherId = teacherId
        };

        var session = new LiveSession
        {
            CohortId = cohort.Id,
            Cohort = cohort,
            Title = "Müəllim Dərsi",
            ScheduledStartUtc = DateTime.UtcNow.AddMinutes(45), // 45 dəq sonra (müəllim üçün 60 dəqiqəlik pəncərə aktivdir)
            DurationMinutes = 90,
            Status = LiveSessionStatus.Scheduled,
            MeetingUrl = "https://zoom.us/j/1234567890"
        };

        context.Cohorts.Add(cohort);
        context.LiveSessions.Add(session);
        await context.SaveChangesAsync();

        var currentUserServiceMock = new Mock<ICurrentUserService>();
        currentUserServiceMock.Setup(u => u.UserId).Returns(teacherId);
        currentUserServiceMock.Setup(u => u.IsInRole(UserRoles.Admin)).Returns(false);

        var accessServiceMock = new Mock<ICourseAccessService>();
        var providerMock = new Mock<ILiveRoomProvider>();
        providerMock.Setup(p => p.IsEnabled).Returns(false);
        var loggerMock = new Mock<ILogger<LiveSessionService>>();
        var notifService = new NotificationService(
            context,
            Mock.Of<IEmailSender>(),
            Mock.Of<IUserLookupService>(),
            Mock.Of<ILogger<NotificationService>>());

        var service = new LiveSessionService(
            context,
            currentUserServiceMock.Object,
            accessServiceMock.Object,
            providerMock.Object,
            loggerMock.Object,
            notificationService: notifService);

        // Act
        var result = await service.JoinLiveSessionAsync(session.Id, teacherId, isAdmin: false);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.True(result.Value.IsOwner);
    }

    [Fact]
    public async Task JoinLiveSession_AdminWhoIsNotCohortTeacher_IsForbidden()
    {
        using var context = CreateInMemoryContext();
        var cohort = new Cohort { Name = "Admin Join", CourseId = Guid.NewGuid(), TeacherId = Guid.NewGuid(), Status = CohortStatus.Active };
        var session = new LiveSession { Cohort = cohort, Title = "Canlı", ScheduledStartUtc = DateTime.UtcNow, Status = LiveSessionStatus.Live, MeetingUrl = "https://meet.jit.si/admin-join" };
        context.Cohorts.Add(cohort);
        context.LiveSessions.Add(session);
        await context.SaveChangesAsync();
        var providerMock = new Mock<ILiveRoomProvider>();
        providerMock.Setup(p => p.IsEnabled).Returns(false);
        var service = new LiveSessionService(context, Mock.Of<ICurrentUserService>(), Mock.Of<ICourseAccessService>(), providerMock.Object, Mock.Of<ILogger<LiveSessionService>>());

        var result = await service.JoinLiveSessionAsync(session.Id, Guid.NewGuid(), isAdmin: true);

        Assert.True(result.IsFailure);
        Assert.Equal("LiveSession.AdminCannotJoin", result.Error.Code);
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
    }

    [Fact]
    public async Task CreateLiveSession_WhenDailyDisabledAndNoMeetingUrl_ReturnsValidationFailure()
    {
        // Arrange
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();

        var cohort = new Cohort
        {
            Name = "Backend Cohort",
            TeacherId = teacherId
        };
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var currentUserServiceMock = new Mock<ICurrentUserService>();
        currentUserServiceMock.Setup(u => u.UserId).Returns(teacherId);

        var accessServiceMock = new Mock<ICourseAccessService>();
        var providerMock = new Mock<ILiveRoomProvider>();
        providerMock.Setup(p => p.IsEnabled).Returns(false); // Daily disabled
        var loggerMock = new Mock<ILogger<LiveSessionService>>();
        var notifService = new NotificationService(
            context,
            Mock.Of<IEmailSender>(),
            Mock.Of<IUserLookupService>(),
            Mock.Of<ILogger<NotificationService>>());

        var service = new LiveSessionService(
            context,
            currentUserServiceMock.Object,
            accessServiceMock.Object,
            providerMock.Object,
            loggerMock.Object,
            notificationService: notifService);

        var dto = new CreateLiveSessionDto(
            CohortId: cohort.Id,
            Title: "Dərs Başlığı",
            ScheduledStartUtc: DateTime.UtcNow.AddDays(1),
            DurationMinutes: 90,
            MeetingUrl: null // Boş buraxılıb
        );

        // Act
        var result = await service.CreateLiveSessionAsync(dto, teacherId, isAdmin: false);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("LiveSession.MeetingUrlRequired", result.Error.Code);
    }

    [Fact]
    public async Task CreateLiveSession_WhenDailyEnabled_CallsCreateRoomAndNotifiesStudents()
    {
        // Arrange
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var student1Id = Guid.NewGuid();
        var student2Id = Guid.NewGuid();

        var cohort = new Cohort
        {
            Name = "Backend Cohort",
            TeacherId = teacherId
        };
        cohort.Enrollments.Add(new CohortEnrollment { CohortId = cohort.Id, StudentId = student1Id, Status = CohortEnrollmentStatus.Enrolled });
        cohort.Enrollments.Add(new CohortEnrollment { CohortId = cohort.Id, StudentId = student2Id, Status = CohortEnrollmentStatus.Enrolled });

        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var currentUserServiceMock = new Mock<ICurrentUserService>();
        currentUserServiceMock.Setup(u => u.UserId).Returns(teacherId);

        var accessServiceMock = new Mock<ICourseAccessService>();
        var providerMock = new Mock<ILiveRoomProvider>();
        providerMock.Setup(p => p.IsEnabled).Returns(true);
        providerMock.Setup(p => p.CreateRoomAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LiveRoomResult>.Success(new LiveRoomResult("pragma-room-123", "https://pragma.daily.co/pragma-room-123", DateTime.UtcNow.AddHours(3))));

        var loggerMock = new Mock<ILogger<LiveSessionService>>();
        var notifService = new NotificationService(
            context,
            Mock.Of<IEmailSender>(),
            Mock.Of<IUserLookupService>(),
            Mock.Of<ILogger<NotificationService>>());

        var service = new LiveSessionService(
            context,
            currentUserServiceMock.Object,
            accessServiceMock.Object,
            providerMock.Object,
            loggerMock.Object,
            notificationService: notifService);

        var dto = new CreateLiveSessionDto(
            CohortId: cohort.Id,
            Title: "Gözəl Memarlıq Dərsi",
            ScheduledStartUtc: DateTime.UtcNow.AddDays(1),
            DurationMinutes: 90
        );

        // Act
        var result = await service.CreateLiveSessionAsync(dto, teacherId, isAdmin: false);

        // Assert
        Assert.True(result.IsSuccess);
        var createdSession = await context.LiveSessions.FindAsync(result.Value);
        Assert.NotNull(createdSession);
        Assert.Equal("pragma-room-123", createdSession.RoomName);
        Assert.Equal("https://pragma.daily.co/pragma-room-123", createdSession.MeetingUrl);

        // Hər iki tələbəyə bildiriş getməlidir
        var notifications = await context.Notifications.Where(n => n.UserId == student1Id || n.UserId == student2Id).ToListAsync();
        Assert.Equal(2, notifications.Count);
        Assert.All(notifications, n => Assert.Contains("Gözəl Memarlıq Dərsi", n.Message));
    }

    [Fact]
    public void LiveSessionValidators_PastStartMoreThan2Minutes_AreRejected_AndWithin1MinuteOrFutureAccepted()
    {
        var createValidator = new CreateLiveSessionValidator();
        var updateValidator = new UpdateLiveSessionValidator();

        var pastCreate = new CreateLiveSessionDto(Guid.NewGuid(), "Keçmiş Dərs", DateTime.UtcNow.AddMinutes(-5), 60, "https://meet.jit.si/past-test");
        Assert.False(createValidator.Validate(pastCreate).IsValid);

        var pastUpdate = new UpdateLiveSessionDto("Keçmiş Yeniləmə", DateTime.UtcNow.AddMinutes(-5), 60, "https://meet.jit.si/past-test");
        Assert.True(updateValidator.Validate(pastUpdate).IsValid);

        var tolerantCreate = new CreateLiveSessionDto(Guid.NewGuid(), "1 dəq əvvəl", DateTime.UtcNow.AddMinutes(-1), 60, "https://meet.jit.si/ok-1");
        Assert.True(createValidator.Validate(tolerantCreate).IsValid);

        var futureCreate = new CreateLiveSessionDto(Guid.NewGuid(), "Gələcək Dərs", DateTime.UtcNow.AddMinutes(30), 60, "https://meet.jit.si/ok-2");
        Assert.True(createValidator.Validate(futureCreate).IsValid);

        var futureUpdate = new UpdateLiveSessionDto("Gələcək Yeniləmə", DateTime.UtcNow.AddMinutes(30), 60, "https://meet.jit.si/ok-3");
        Assert.True(updateValidator.Validate(futureUpdate).IsValid);
    }

    [Fact]
    public async Task CreateAndUpdateLiveSession_WithPastStartTime_ReturnsValidationFailure()
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var cohort = new Cohort { Name = "C1", TeacherId = teacherId };
        var existingSession = new LiveSession
        {
            CohortId = cohort.Id,
            Cohort = cohort,
            Title = "Mövcud",
            ScheduledStartUtc = DateTime.UtcNow.AddHours(2),
            DurationMinutes = 60,
            Status = LiveSessionStatus.Scheduled,
            MeetingUrl = "https://meet.jit.si/existing-1"
        };
        context.Cohorts.Add(cohort);
        context.LiveSessions.Add(existingSession);
        await context.SaveChangesAsync();

        var currentUserMock = new Mock<ICurrentUserService>();
        currentUserMock.Setup(u => u.UserId).Returns(teacherId);
        var providerMock = new Mock<ILiveRoomProvider>();
        providerMock.Setup(p => p.IsEnabled).Returns(false);

        var service = new LiveSessionService(
            context,
            currentUserMock.Object,
            new Mock<ICourseAccessService>().Object,
            providerMock.Object,
            new Mock<ILogger<LiveSessionService>>().Object);

        var createPast = await service.CreateLiveSessionAsync(
            new CreateLiveSessionDto(cohort.Id, "Keçmiş", DateTime.UtcNow.AddMinutes(-10), 60, "https://meet.jit.si/past"),
            teacherId,
            isAdmin: false);
        Assert.True(createPast.IsFailure);
        Assert.Equal("LiveSession.Validation", createPast.Error.Code);

        var updatePast = await service.UpdateLiveSessionAsync(
            existingSession.Id,
            new UpdateLiveSessionDto("Keçmiş Update", DateTime.UtcNow.AddMinutes(-10), 60, "https://meet.jit.si/past"),
            teacherId,
            isAdmin: false);
        Assert.True(updatePast.IsFailure);
        Assert.Equal("LiveSession.Validation", updatePast.Error.Code);
    }

    [Fact]
    public async Task DeleteLiveSession_BlocksLiveSession_AndAllowsOwnerForScheduledSession()
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var otherTeacherId = Guid.NewGuid();
        var cohort = new Cohort { Name = "C2", TeacherId = teacherId };

        var liveSession = new LiveSession
        {
            CohortId = cohort.Id,
            Cohort = cohort,
            Title = "Hazırda Canlı",
            ScheduledStartUtc = DateTime.UtcNow.AddMinutes(-5),
            DurationMinutes = 60,
            Status = LiveSessionStatus.Live,
            MeetingUrl = "https://meet.jit.si/live-now"
        };
        var scheduledSession = new LiveSession
        {
            CohortId = cohort.Id,
            Cohort = cohort,
            Title = "Gələcək Dərs",
            ScheduledStartUtc = DateTime.UtcNow.AddHours(3),
            DurationMinutes = 60,
            Status = LiveSessionStatus.Scheduled,
            MeetingUrl = "https://meet.jit.si/future-1"
        };

        context.Cohorts.Add(cohort);
        context.LiveSessions.AddRange(liveSession, scheduledSession);
        await context.SaveChangesAsync();

        var service = new LiveSessionService(
            context,
            new Mock<ICurrentUserService>().Object,
            new Mock<ICourseAccessService>().Object,
            new Mock<ILiveRoomProvider>().Object,
            new Mock<ILogger<LiveSessionService>>().Object);

        var otherRes = await service.DeleteLiveSessionAsync(scheduledSession.Id, otherTeacherId, isAdmin: false);
        Assert.True(otherRes.IsFailure);
        Assert.Equal(ErrorType.Forbidden, otherRes.Error.Type);

        var liveRes = await service.DeleteLiveSessionAsync(liveSession.Id, teacherId, isAdmin: false);
        Assert.True(liveRes.IsFailure);
        Assert.Equal("LiveSession.CannotDeleteLive", liveRes.Error.Code);

        var okRes = await service.DeleteLiveSessionAsync(scheduledSession.Id, teacherId, isAdmin: false);
        Assert.True(okRes.IsSuccess);
        Assert.True(scheduledSession.IsDeleted);
    }

    [Fact]
    public async Task CreateLiveSession_WithEmptyCohortId_ReturnsValidationFailure_AndOnlyCohortHostMaySchedule()
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var otherTeacherId = Guid.NewGuid();
        var adminId = Guid.NewGuid();
        var cohort = new Cohort { Name = "Owned Cohort", TeacherId = teacherId };
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var providerMock = new Mock<ILiveRoomProvider>();
        providerMock.Setup(p => p.IsEnabled).Returns(false);

        var service = new LiveSessionService(
            context,
            new Mock<ICurrentUserService>().Object,
            new Mock<ICourseAccessService>().Object,
            providerMock.Object,
            new Mock<ILogger<LiveSessionService>>().Object);

        var emptyCohortRes = await service.CreateLiveSessionAsync(
            new CreateLiveSessionDto(Guid.Empty, "No Cohort", DateTime.UtcNow.AddHours(1), 60, "https://meet.jit.si/empty-cohort"),
            teacherId,
            isAdmin: false);
        Assert.True(emptyCohortRes.IsFailure);
        Assert.Equal("LiveSession.Validation", emptyCohortRes.Error.Code);

        var otherTeacherRes = await service.CreateLiveSessionAsync(
            new CreateLiveSessionDto(cohort.Id, "Other Teacher", DateTime.UtcNow.AddHours(1), 60, "https://meet.jit.si/other-teacher"),
            otherTeacherId,
            isAdmin: false);
        Assert.True(otherTeacherRes.IsFailure);
        Assert.Equal(ErrorType.Forbidden, otherTeacherRes.Error.Type);

        var adminRes = await service.CreateLiveSessionAsync(
            new CreateLiveSessionDto(cohort.Id, "Admin Created", DateTime.UtcNow.AddHours(1), 60, "https://meet.jit.si/admin-created"),
            adminId,
            isAdmin: true);
        Assert.Equal(ErrorType.Forbidden, adminRes.Error.Type);
        Assert.Equal("LiveSession.AdminCannotManage", adminRes.Error.Code);
    }

    [Fact]
    public async Task GetMyLiveSessions_ReturnsOnlyActiveNonDroppedCohortScheduledAndLiveSessions()
    {
        using var context = CreateInMemoryContext();
        var studentId = Guid.NewGuid();
        var courseId = Guid.NewGuid();

        var activeCohort = new Cohort { Name = "Active Cohort", CourseId = courseId, TeacherId = Guid.NewGuid() };
        var droppedCohort = new Cohort { Name = "Dropped Cohort", CourseId = courseId, TeacherId = Guid.NewGuid() };
        var otherCohort = new Cohort { Name = "Other Cohort", CourseId = courseId, TeacherId = Guid.NewGuid() };

        activeCohort.Enrollments.Add(new CohortEnrollment { CohortId = activeCohort.Id, StudentId = studentId, Status = CohortEnrollmentStatus.Enrolled });
        droppedCohort.Enrollments.Add(new CohortEnrollment { CohortId = droppedCohort.Id, StudentId = studentId, Status = CohortEnrollmentStatus.Dropped });

        var scheduledSession = new LiveSession
        {
            CohortId = activeCohort.Id,
            Cohort = activeCohort,
            Title = "Scheduled Session",
            ScheduledStartUtc = DateTime.UtcNow.AddHours(2),
            DurationMinutes = 60,
            Status = LiveSessionStatus.Scheduled,
            MeetingUrl = "https://meet.jit.si/active-scheduled"
        };
        var liveSession = new LiveSession
        {
            CohortId = activeCohort.Id,
            Cohort = activeCohort,
            Title = "Live Session",
            ScheduledStartUtc = DateTime.UtcNow.AddMinutes(-5),
            DurationMinutes = 60,
            Status = LiveSessionStatus.Live,
            MeetingUrl = "https://meet.jit.si/active-live"
        };
        var endedSession = new LiveSession
        {
            CohortId = activeCohort.Id,
            Cohort = activeCohort,
            Title = "Ended Session",
            ScheduledStartUtc = DateTime.UtcNow.AddHours(-3),
            DurationMinutes = 60,
            Status = LiveSessionStatus.Ended,
            MeetingUrl = "https://meet.jit.si/active-ended"
        };
        var cancelledSession = new LiveSession
        {
            CohortId = activeCohort.Id,
            Cohort = activeCohort,
            Title = "Cancelled Session",
            ScheduledStartUtc = DateTime.UtcNow.AddHours(4),
            DurationMinutes = 60,
            Status = LiveSessionStatus.Cancelled,
            MeetingUrl = "https://meet.jit.si/active-cancelled"
        };
        var droppedCohortSession = new LiveSession
        {
            CohortId = droppedCohort.Id,
            Cohort = droppedCohort,
            Title = "Dropped Cohort Session",
            ScheduledStartUtc = DateTime.UtcNow.AddHours(1),
            DurationMinutes = 60,
            Status = LiveSessionStatus.Scheduled,
            MeetingUrl = "https://meet.jit.si/dropped-cohort"
        };
        var otherCohortSession = new LiveSession
        {
            CohortId = otherCohort.Id,
            Cohort = otherCohort,
            Title = "Other Cohort Session",
            ScheduledStartUtc = DateTime.UtcNow.AddHours(1),
            DurationMinutes = 60,
            Status = LiveSessionStatus.Scheduled,
            MeetingUrl = "https://meet.jit.si/other-cohort"
        };

        context.Cohorts.AddRange(activeCohort, droppedCohort, otherCohort);
        context.LiveSessions.AddRange(scheduledSession, liveSession, endedSession, cancelledSession, droppedCohortSession, otherCohortSession);
        await context.SaveChangesAsync();

        var service = new LiveSessionService(
            context,
            new Mock<ICurrentUserService>().Object,
            new Mock<ICourseAccessService>().Object,
            new Mock<ILiveRoomProvider>().Object,
            new Mock<ILogger<LiveSessionService>>().Object);

        var result = await service.GetMyLiveSessionsAsync(studentId, courseId);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.Count);
        Assert.Contains(result.Value, s => s.Id == scheduledSession.Id && s.CohortName == "Active Cohort");
        Assert.Contains(result.Value, s => s.Id == liveSession.Id && s.CohortName == "Active Cohort");
    }

    [Fact]
    public async Task UpdateLiveSession_AllowsTitleOnlyOrLiveOrEndedWithPastStart_AndRejectsScheduledChangedToPast()
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var cohort = new Cohort { Name = "Update Cohort", TeacherId = teacherId };

        var liveSession = new LiveSession
        {
            CohortId = cohort.Id,
            Cohort = cohort,
            Title = "Live Old",
            ScheduledStartUtc = DateTime.UtcNow.AddMinutes(-10),
            DurationMinutes = 60,
            Status = LiveSessionStatus.Live,
            MeetingUrl = "https://meet.jit.si/live-upd"
        };
        var endedSession = new LiveSession
        {
            CohortId = cohort.Id,
            Cohort = cohort,
            Title = "Ended Old",
            ScheduledStartUtc = DateTime.UtcNow.AddHours(-3),
            DurationMinutes = 60,
            Status = LiveSessionStatus.Ended,
            MeetingUrl = "https://meet.jit.si/ended-upd"
        };
        var scheduledUnchangedPast = new LiveSession
        {
            CohortId = cohort.Id,
            Cohort = cohort,
            Title = "Scheduled Old",
            ScheduledStartUtc = DateTime.UtcNow.AddHours(3),
            DurationMinutes = 60,
            Status = LiveSessionStatus.Scheduled,
            MeetingUrl = "https://meet.jit.si/sched-upd"
        };

        context.Cohorts.Add(cohort);
        context.LiveSessions.AddRange(liveSession, endedSession, scheduledUnchangedPast);
        await context.SaveChangesAsync();

        var service = new LiveSessionService(
            context,
            new Mock<ICurrentUserService>().Object,
            new Mock<ICourseAccessService>().Object,
            new Mock<ILiveRoomProvider>().Object,
            new Mock<ILogger<LiveSessionService>>().Object);

        var liveTitleUpdate = await service.UpdateLiveSessionAsync(
            liveSession.Id,
            new UpdateLiveSessionDto("Live New Title", liveSession.ScheduledStartUtc, 60, liveSession.MeetingUrl),
            teacherId,
            isAdmin: false);
        Assert.True(liveTitleUpdate.IsSuccess);

        var endedUpdate = await service.UpdateLiveSessionAsync(
            endedSession.Id,
            new UpdateLiveSessionDto("Ended New Title", DateTime.UtcNow.AddHours(-2), 60, endedSession.MeetingUrl, "https://youtube.com/watch?v=dQw4w9WgXcQ"),
            teacherId,
            isAdmin: false);
        Assert.True(endedUpdate.IsSuccess);

        var schedTitleOnly = await service.UpdateLiveSessionAsync(
            scheduledUnchangedPast.Id,
            new UpdateLiveSessionDto("Scheduled New Title", scheduledUnchangedPast.ScheduledStartUtc, 60, scheduledUnchangedPast.MeetingUrl),
            teacherId,
            isAdmin: false);
        Assert.True(schedTitleOnly.IsSuccess);

        var schedChangedToPast = await service.UpdateLiveSessionAsync(
            scheduledUnchangedPast.Id,
            new UpdateLiveSessionDto("Scheduled Past Fail", DateTime.UtcNow.AddMinutes(-15), 60, scheduledUnchangedPast.MeetingUrl),
            teacherId,
            isAdmin: false);
        Assert.True(schedChangedToPast.IsFailure);
        Assert.Equal("LiveSession.Validation", schedChangedToPast.Error.Code);
    }

    [Fact]
    public async Task StartNow_IsIdempotent_AndBypassesPastTimeValidator()
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var cohort = new Cohort { Name = "Qrup A", TeacherId = teacherId };
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var providerMock = new Mock<ILiveRoomProvider>();
        providerMock.Setup(p => p.IsEnabled).Returns(false);

        var service = new LiveSessionService(
            context,
            new Mock<ICurrentUserService>().Object,
            new Mock<ICourseAccessService>().Object,
            providerMock.Object,
            new Mock<ILogger<LiveSessionService>>().Object);

        var first = await service.StartNowAsync(cohort.Id, teacherId, isAdmin: false);
        var second = await service.StartNowAsync(cohort.Id, teacherId, isAdmin: false);

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.True(first.Value.IsOwner);
        Assert.NotNull(first.Value.SessionId);
        Assert.Equal(first.Value.SessionId, second.Value.SessionId);

        var liveCount = await context.LiveSessions.CountAsync(s => s.CohortId == cohort.Id && s.Status == LiveSessionStatus.Live);
        Assert.Equal(1, liveCount);
    }

    [Fact]
    public async Task HeartbeatStale_MarksSessionEnded_AndEndBlocksStudentJoin()
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var cohort = new Cohort { Name = "Qrup Stale", TeacherId = teacherId };
        cohort.Enrollments.Add(new CohortEnrollment { CohortId = cohort.Id, StudentId = studentId, Status = CohortEnrollmentStatus.Enrolled });

        var staleHeartbeat = DateTime.UtcNow.AddSeconds(-150);
        var staleSession = new LiveSession
        {
            CohortId = cohort.Id,
            Cohort = cohort,
            Title = "Stale Live",
            ScheduledStartUtc = DateTime.UtcNow.AddMinutes(-10),
            StartedAtUtc = DateTime.UtcNow.AddMinutes(-10),
            LastHeartbeatUtc = staleHeartbeat,
            Status = LiveSessionStatus.Live,
            IsInstant = true,
            MeetingUrl = "https://meet.jit.si/stale-room"
        };

        var activeSession = new LiveSession
        {
            CohortId = cohort.Id,
            Cohort = cohort,
            Title = "Active Live",
            ScheduledStartUtc = DateTime.UtcNow.AddMinutes(-2),
            StartedAtUtc = DateTime.UtcNow.AddMinutes(-2),
            LastHeartbeatUtc = DateTime.UtcNow,
            Status = LiveSessionStatus.Live,
            IsInstant = true,
            MeetingUrl = "https://meet.jit.si/active-room"
        };

        context.Cohorts.Add(cohort);
        context.LiveSessions.AddRange(staleSession, activeSession);
        await context.SaveChangesAsync();

        var service = new LiveSessionService(
            context,
            new Mock<ICurrentUserService>().Object,
            new Mock<ICourseAccessService>().Object,
            new Mock<ILiveRoomProvider>().Object,
            new Mock<ILogger<LiveSessionService>>().Object);

        var staleJoin = await service.JoinLiveSessionAsync(staleSession.Id, studentId, isAdmin: false);
        Assert.True(staleJoin.IsFailure);
        Assert.Equal("LiveSession.Ended", staleJoin.Error.Code);

        var reloadedStale = await context.LiveSessions.FindAsync(staleSession.Id);
        Assert.Equal(LiveSessionStatus.Ended, reloadedStale!.Status);
        Assert.Equal(staleHeartbeat, reloadedStale.EndedAtUtc);

        var endRes = await service.EndLiveSessionAsync(activeSession.Id, teacherId, isAdmin: false);
        Assert.True(endRes.IsSuccess);

        var joinAfterEnd = await service.JoinLiveSessionAsync(activeSession.Id, studentId, isAdmin: false);
        Assert.True(joinAfterEnd.IsFailure);
        Assert.Equal("LiveSession.Ended", joinAfterEnd.Error.Code);
    }

    [Fact]
    public async Task GroupService_PermissionMatrix_AndNoEmailLeakage()
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var otherTeacherId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var droppedStudentId = Guid.NewGuid();
        var outsiderId = Guid.NewGuid();
        var adminId = Guid.NewGuid();

        var course = new Course { Title = "C# Bootcamp", InstructorId = teacherId };
        var cohort = new Cohort { Name = "CS-101", CourseId = course.Id, Course = course, TeacherId = teacherId };
        cohort.Enrollments.Add(new CohortEnrollment { CohortId = cohort.Id, StudentId = studentId, Status = CohortEnrollmentStatus.Enrolled });
        cohort.Enrollments.Add(new CohortEnrollment { CohortId = cohort.Id, StudentId = droppedStudentId, Status = CohortEnrollmentStatus.Dropped });

        context.Courses.Add(course);
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var lookupMock = new Mock<IUserLookupService>();
        lookupMock.Setup(u => u.GetUsersByIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, UserBasicInfoDto>
            {
                [teacherId] = new UserBasicInfoDto(teacherId, "Teacher Name", "secret-teacher@pragma.edu.az", false, "/avatars/t.png"),
                [studentId] = new UserBasicInfoDto(studentId, "Student Name", "secret-aytac@pragma.edu.az", false, "/avatars/s.png")
            });

        var groupService = new GroupService(context, lookupMock.Object);

        Assert.True((await groupService.GetGroupDetailAsync(cohort.Id, studentId, isAdmin: false)).IsSuccess);
        Assert.Equal(ErrorType.Forbidden, (await groupService.GetGroupDetailAsync(cohort.Id, outsiderId, isAdmin: false)).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await groupService.GetGroupDetailAsync(cohort.Id, droppedStudentId, isAdmin: false)).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await groupService.GetGroupDetailAsync(cohort.Id, otherTeacherId, isAdmin: false)).Error.Type);

        var adminDetail = await groupService.GetGroupDetailAsync(cohort.Id, adminId, isAdmin: true);
        Assert.True(adminDetail.IsSuccess);

        var detailJson = System.Text.Json.JsonSerializer.Serialize(adminDetail.Value);
        Assert.DoesNotContain("secret-teacher@pragma.edu.az", detailJson);
        Assert.DoesNotContain("secret-aytac@pragma.edu.az", detailJson);

        var myGroups = await groupService.GetMyGroupsAsync(studentId, isAdmin: false, isTeacher: false, isInstructor: false);
        Assert.True(myGroups.IsSuccess);
        var myJson = System.Text.Json.JsonSerializer.Serialize(myGroups.Value);
        Assert.DoesNotContain("secret-teacher@pragma.edu.az", myJson);
        Assert.DoesNotContain("secret-aytac@pragma.edu.az", myJson);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task JoinLiveSession_CohortTeacher_ModeratorOnlyWhenInstructorApproved(bool isPendingInstructor, bool expectedModerator)
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var cohort = new Cohort { Name = "Mod", CourseId = Guid.NewGuid(), TeacherId = teacherId, Status = CohortStatus.Active };
        var session = new LiveSession { Cohort = cohort, Title = "Canlı", RoomName = "pragma-mod", ScheduledStartUtc = DateTime.UtcNow, DurationMinutes = 60, Status = LiveSessionStatus.Live, LastHeartbeatUtc = DateTime.UtcNow };
        context.Cohorts.Add(cohort);
        context.LiveSessions.Add(session);
        await context.SaveChangesAsync();

        var providerMock = new Mock<ILiveRoomProvider>();
        providerMock.Setup(p => p.IsEnabled).Returns(true);
        providerMock.Setup(p => p.SupportsPrebuiltEmbed).Returns(true);
        providerMock.Setup(p => p.CreateMeetingTokenAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>(), It.IsAny<LiveMeetingParticipant?>()))
            .ReturnsAsync(Result<LiveMeetingTokenResult>.Success(new LiveMeetingTokenResult("jwt", "https://8x8.vc/app/pragma-mod", "JaaS", "8x8.vc", "pragma-mod", "app")));
        var userLookup = new Mock<IUserLookupService>();
        userLookup.Setup(u => u.IsPendingInstructorAsync(teacherId, It.IsAny<CancellationToken>())).ReturnsAsync(isPendingInstructor);
        var service = new LiveSessionService(context, Mock.Of<ICurrentUserService>(), Mock.Of<ICourseAccessService>(),
            providerMock.Object, Mock.Of<ILogger<LiveSessionService>>(), userLookup.Object);

        var result = await service.JoinLiveSessionAsync(session.Id, teacherId, isAdmin: false);

        Assert.True(result.IsSuccess);
        providerMock.Verify(p => p.CreateMeetingTokenAsync("pragma-mod", expectedModerator, It.IsAny<DateTime>(), It.IsAny<CancellationToken>(), It.IsAny<LiveMeetingParticipant?>()), Times.Once);
    }
}
