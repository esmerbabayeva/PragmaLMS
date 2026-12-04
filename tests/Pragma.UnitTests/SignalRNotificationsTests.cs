using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Connections.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Pragma.API.Hubs;
using Pragma.API.Services;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Cohorts;
using Pragma.Application.DTOs.LiveSession;
using Pragma.Application.DTOs.Notifications;
using Pragma.Application.DTOs.Teacher;
using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class SignalRNotificationsTests
{
    private static AppDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    [Fact]
    public async Task NotificationService_CreateNotificationAsync_PublishesAfterSavingToDatabase()
    {
        using var context = CreateInMemoryContext();
        var userId = Guid.NewGuid();
        var publisherMock = new Mock<INotificationPublisher>();

        NotificationPushDto? captured = null;
        var persistedCountAtPublish = 0;

        publisherMock
            .Setup(p => p.PublishAsync(It.IsAny<NotificationPushDto>(), It.IsAny<CancellationToken>()))
            .Callback<NotificationPushDto, CancellationToken>((dto, _) =>
            {
                captured = dto;
                persistedCountAtPublish = context.Notifications.Count(n => n.Id == dto.Id);
            })
            .Returns(Task.CompletedTask);

        var service = new NotificationService(
            context,
            Mock.Of<IEmailSender>(),
            Mock.Of<IUserLookupService>(),
            Mock.Of<ILogger<NotificationService>>(),
            publisherMock.Object);

        var result = await service.CreateNotificationAsync(new CreateNotificationDto(
            UserId: userId,
            Title: "Yeni Qiymət Daxil Edildi",
            Message: "Mini layihə üzrə 91 bal qeyd edildi.",
            Type: NotificationType.GradePosted,
            TargetUrl: "/portal/index.html#my-grades"));

        Assert.True(result.IsSuccess);
        Assert.NotEqual(Guid.Empty, result.Value);
        Assert.Equal(1, persistedCountAtPublish);
        Assert.NotNull(captured);
        Assert.Equal(result.Value, captured!.Id);
        Assert.Equal(userId, captured.UserId);
        Assert.Equal(NotificationType.GradePosted, captured.Type);
        Assert.Equal("Yeni Qiymət Daxil Edildi", captured.Title);
        Assert.Equal("Mini layihə üzrə 91 bal qeyd edildi.", captured.Message);
        Assert.Equal("/portal/index.html#my-grades", captured.Link);
    }

    [Fact]
    public async Task NotificationService_CreateNotificationAsync_WhenPublisherThrows_StillSavesAndReturnsSuccess()
    {
        using var context = CreateInMemoryContext();
        var userId = Guid.NewGuid();
        var publisherMock = new Mock<INotificationPublisher>();
        publisherMock
            .Setup(p => p.PublishAsync(It.IsAny<NotificationPushDto>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Simulated SignalR hub failure"));

        var service = new NotificationService(
            context,
            Mock.Of<IEmailSender>(),
            Mock.Of<IUserLookupService>(),
            Mock.Of<ILogger<NotificationService>>(),
            publisherMock.Object);

        var result = await service.CreateNotificationAsync(new CreateNotificationDto(
            UserId: userId,
            Title: "Elan",
            Message: "Mətn",
            Type: NotificationType.System));

        Assert.True(result.IsSuccess);
        var saved = await context.Notifications.FindAsync(result.Value);
        Assert.NotNull(saved);
        Assert.Equal("Elan", saved!.Title);
    }

    [Fact]
    public async Task NotificationService_CreateNotificationsAsync_WhenPublisherThrows_StillSavesAllAndReturnsCount()
    {
        using var context = CreateInMemoryContext();
        var student1 = Guid.NewGuid();
        var student2 = Guid.NewGuid();
        var publisherMock = new Mock<INotificationPublisher>();
        publisherMock
            .Setup(p => p.PublishManyAsync(It.IsAny<IEnumerable<NotificationPushDto>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException("Simulated hub timeout"));

        var service = new NotificationService(
            context,
            Mock.Of<IEmailSender>(),
            Mock.Of<IUserLookupService>(),
            Mock.Of<ILogger<NotificationService>>(),
            publisherMock.Object);

        var result = await service.CreateNotificationsAsync(
        [
            new CreateNotificationDto(student1, "Elan 1", "Mətn 1", NotificationType.Announcement),
            new CreateNotificationDto(student2, "Elan 2", "Mətn 2", NotificationType.Announcement)
        ]);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value);
        Assert.Equal(2, await context.Notifications.CountAsync());
    }

    [Fact]
    public async Task NotificationService_CreateNotificationAsync_WhenPreferenceDisabled_DoesNotPublish()
    {
        using var context = CreateInMemoryContext();
        var userId = Guid.NewGuid();
        var userLookupMock = new Mock<IUserLookupService>();
        userLookupMock
            .Setup(u => u.GetUserNotificationPreferencesAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserNotificationPreferencesDto(userId, NotifyAnnouncements: true, NotifyGradesAndReviews: false));

        var publisherMock = new Mock<INotificationPublisher>();
        var service = new NotificationService(
            context,
            Mock.Of<IEmailSender>(),
            userLookupMock.Object,
            Mock.Of<ILogger<NotificationService>>(),
            publisherMock.Object);

        var result = await service.CreateNotificationAsync(new CreateNotificationDto(
            userId,
            "Yeni Qiymət",
            "95 bal",
            NotificationType.GradePosted));

        Assert.True(result.IsSuccess);
        Assert.Equal(Guid.Empty, result.Value);
        publisherMock.Verify(p => p.PublishAsync(It.IsAny<NotificationPushDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task TeacherService_AssignGradeAsync_PersistsGradeAndPublishes_EvenWhenHubFails()
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        var course = new Course { Title = "Backend .NET", Slug = "backend-net", InstructorId = teacherId };
        var cohort = new Cohort { Name = "BE-201", Course = course, TeacherId = teacherId };
        cohort.Enrollments.Add(new CohortEnrollment { Cohort = cohort, StudentId = studentId });
        context.Courses.Add(course);
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var publisherMock = new Mock<INotificationPublisher>();
        publisherMock
            .Setup(p => p.PublishAsync(It.IsAny<NotificationPushDto>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Hub unreachable"));

        var notificationService = new NotificationService(
            context,
            Mock.Of<IEmailSender>(),
            Mock.Of<IUserLookupService>(),
            Mock.Of<ILogger<NotificationService>>(),
            publisherMock.Object);

        var teacherService = new TeacherService(
            context,
            Mock.Of<IUserLookupService>(),
            notificationService,
            Mock.Of<ILogger<TeacherService>>());

        var result = await teacherService.AssignGradeAsync(
            new AssignGradeDto(cohort.Id, studentId, MiniProjectGrade: 88.5m, FinalGrade: null, AbsentCount: null, LateCount: null, TeacherFeedback: "Əla iş"),
            teacherId,
            isAdmin: false);

        Assert.True(result.IsSuccess);
        var grade = await context.CohortGradeEntries.SingleAsync(g => g.CohortId == cohort.Id && g.StudentId == studentId);
        Assert.Equal(88.5m, grade.Score);
        var notif = await context.Notifications.SingleAsync(n => n.UserId == studentId);
        Assert.Equal(NotificationType.GradePosted, notif.Type);
        publisherMock.Verify(p => p.PublishAsync(It.Is<NotificationPushDto>(d => d.UserId == studentId && d.Type == NotificationType.GradePosted), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AcademicGradeService_SubmitBulkGradesAsync_PublishesNotificationOnlyForChangedGrades()
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var student1 = Guid.NewGuid();
        var student2 = Guid.NewGuid();

        var course = new Course { Title = "Frontend", Slug = "frontend-1", InstructorId = teacherId };
        var cohort = new Cohort { Name = "FE-101", Course = course, TeacherId = teacherId };
        cohort.Enrollments.Add(new CohortEnrollment { Cohort = cohort, StudentId = student1 });
        cohort.Enrollments.Add(new CohortEnrollment { Cohort = cohort, StudentId = student2 });
        context.Courses.Add(course);
        context.Cohorts.Add(cohort);
        context.CohortGradeEntries.Add(new CohortGradeEntry
        {
            CohortId = cohort.Id,
            StudentId = student2,
            ComponentType = GradeComponentType.MiniProject,
            Score = 75m,
            GradedByTeacherId = teacherId,
            GradedAtUtc = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        var publisherMock = new Mock<INotificationPublisher>();
        IReadOnlyCollection<NotificationPushDto>? pushedBatch = null;
        publisherMock
            .Setup(p => p.PublishManyAsync(It.IsAny<IEnumerable<NotificationPushDto>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<NotificationPushDto>, CancellationToken>((items, _) => pushedBatch = items.ToList())
            .Returns(Task.CompletedTask);

        var notificationService = new NotificationService(
            context,
            Mock.Of<IEmailSender>(),
            Mock.Of<IUserLookupService>(),
            Mock.Of<ILogger<NotificationService>>(),
            publisherMock.Object);

        var gradeService = new AcademicGradeService(
            context,
            Mock.Of<IUserLookupService>(),
            notificationService,
            Mock.Of<ILogger<AcademicGradeService>>());

        var result = await gradeService.SubmitBulkGradesAsync(
            cohort.Id,
            new BulkSubmitGradesDto(
            [
                new BulkGradeStudentItemDto(student1, MiniProjectScore: 92m, FinalScore: null),
                new BulkGradeStudentItemDto(student2, MiniProjectScore: 75m, FinalScore: null)
            ]),
            teacherId,
            isAdmin: false);

        Assert.True(result.IsSuccess);
        Assert.NotNull(pushedBatch);
        var pushed = Assert.Single(pushedBatch!);
        Assert.Equal(student1, pushed.UserId);
        Assert.Equal(NotificationType.GradePosted, pushed.Type);
    }

    [Fact]
    public async Task SignalRNotificationPublisher_SendsNotificationReceivedToUser_AndSwallowsExceptions()
    {
        var userId = Guid.NewGuid();
        var clientProxyMock = new Mock<IClientProxy>();
        var clientsMock = new Mock<IHubClients>();
        clientsMock.Setup(c => c.User(userId.ToString("D"))).Returns(clientProxyMock.Object);

        var hubContextMock = new Mock<IHubContext<NotificationHub>>();
        hubContextMock.Setup(h => h.Clients).Returns(clientsMock.Object);

        var publisher = new SignalRNotificationPublisher(
            hubContextMock.Object,
            Mock.Of<ILogger<SignalRNotificationPublisher>>());

        var pushDto = new NotificationPushDto(
            Id: Guid.NewGuid(),
            UserId: userId,
            Type: NotificationType.GradePosted,
            Title: "Qiymət",
            Message: "90 bal",
            CreatedAtUtc: DateTime.UtcNow,
            Link: "/portal/index.html#my-grades");

        await publisher.PublishAsync(pushDto);

        clientProxyMock.Verify(
            p => p.SendCoreAsync(
                SignalRNotificationPublisher.ClientMethodName,
                It.Is<object?[]>(args => args.Length == 1 && args[0] != null),
                It.IsAny<CancellationToken>()),
            Times.Once);

        clientProxyMock
            .Setup(p => p.SendCoreAsync(It.IsAny<string>(), It.IsAny<object?[]>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Transport error"));

        var exception = await Record.ExceptionAsync(() => publisher.PublishAsync(pushDto));
        Assert.Null(exception);
    }

    private sealed class TestConnectionUserFeature(ClaimsPrincipal? user) : IConnectionUserFeature
    {
        public ClaimsPrincipal? User { get; set; } = user;
    }

    private static HubConnectionContext CreateHubConnectionContext(ClaimsPrincipal principal)
    {
        var features = new FeatureCollection();
        features.Set<IConnectionUserFeature>(new TestConnectionUserFeature(principal));

        var connectionMock = new Mock<ConnectionContext>();
        connectionMock.SetupGet(c => c.Features).Returns(features);
        connectionMock.SetupGet(c => c.ConnectionId).Returns(Guid.NewGuid().ToString("N"));
        connectionMock.SetupProperty(c => c.Items, new Dictionary<object, object?>());

        return new HubConnectionContext(
            connectionMock.Object,
            new HubConnectionContextOptions(),
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
    }

    [Fact]
    public void NameIdentifierUserIdProvider_NormalizesNameIdentifierAndSubClaims()
    {
        var provider = new NameIdentifierUserIdProvider();
        var userId = Guid.NewGuid();

        var nameIdPrincipal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString("N").ToUpperInvariant())],
            "Bearer"));
        var subPrincipal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("sub", userId.ToString("N").ToUpperInvariant())],
            "Bearer"));

        var conn1 = CreateHubConnectionContext(nameIdPrincipal);
        var conn2 = CreateHubConnectionContext(subPrincipal);

        Assert.Equal(userId.ToString("D"), provider.GetUserId(conn1));
        Assert.Equal(userId.ToString("D"), provider.GetUserId(conn2));
    }

    [Fact]
    public void NotificationHub_IsAuthorized_AndExposesNoClientInvokableMethods()
    {
        var hubType = typeof(NotificationHub);
        var authorizeAttr = hubType.GetCustomAttribute<AuthorizeAttribute>();
        Assert.NotNull(authorizeAttr);

        var declaredMethods = hubType.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        Assert.Empty(declaredMethods);
    }

    [Fact]
    public async Task LiveSessionService_CreateLiveSessionAsync_DispatchesNotificationsViaPublisher()
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var activeStudentId = Guid.NewGuid();
        var droppedStudentId = Guid.NewGuid();

        var cohort = new Cohort { Name = "Live-101", TeacherId = teacherId };
        cohort.Enrollments.Add(new CohortEnrollment { Cohort = cohort, StudentId = activeStudentId, Status = CohortEnrollmentStatus.Enrolled });
        cohort.Enrollments.Add(new CohortEnrollment { Cohort = cohort, StudentId = droppedStudentId, Status = CohortEnrollmentStatus.Dropped });
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var publisherMock = new Mock<INotificationPublisher>();
        IReadOnlyCollection<NotificationPushDto>? pushed = null;
        publisherMock
            .Setup(p => p.PublishManyAsync(It.IsAny<IEnumerable<NotificationPushDto>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<NotificationPushDto>, CancellationToken>((items, _) => pushed = items.ToList())
            .Returns(Task.CompletedTask);

        var notificationService = new NotificationService(
            context,
            Mock.Of<IEmailSender>(),
            Mock.Of<IUserLookupService>(),
            Mock.Of<ILogger<NotificationService>>(),
            publisherMock.Object);

        var providerMock = new Mock<ILiveRoomProvider>();
        providerMock.Setup(p => p.IsEnabled).Returns(true);
        providerMock
            .Setup(p => p.CreateRoomAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Pragma.Application.Common.Result<LiveRoomResult>.Success(
                new LiveRoomResult("room-live-101", "https://pragma.daily.co/room-live-101", DateTime.UtcNow.AddHours(2))));

        var liveService = new LiveSessionService(
            context,
            Mock.Of<ICurrentUserService>(),
            Mock.Of<ICourseAccessService>(),
            providerMock.Object,
            Mock.Of<ILogger<LiveSessionService>>(),
            notificationService: notificationService);

        var result = await liveService.CreateLiveSessionAsync(
            new CreateLiveSessionDto(cohort.Id, "SignalR Canlı Dərs", DateTime.UtcNow.AddHours(1), 60),
            teacherId,
            isAdmin: false);

        Assert.True(result.IsSuccess);
        Assert.NotNull(pushed);
        var item = Assert.Single(pushed!);
        Assert.Equal(activeStudentId, item.UserId);
        Assert.Contains("SignalR Canlı Dərs", item.Message);
    }

    [Fact]
    public async Task LiveSessionService_SyncRecordingAsync_DispatchesRecordingNotificationViaPublisher()
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        var cohort = new Cohort { Name = "Live-Rec", TeacherId = teacherId };
        cohort.Enrollments.Add(new CohortEnrollment { Cohort = cohort, StudentId = studentId, Status = CohortEnrollmentStatus.Enrolled });
        var session = new LiveSession
        {
            Cohort = cohort,
            CohortId = cohort.Id,
            Title = "Memarlıq Sessiyası",
            RoomName = "room-rec-1",
            ScheduledStartUtc = DateTime.UtcNow.AddHours(-2),
            DurationMinutes = 60,
            Status = LiveSessionStatus.Ended
        };
        context.Cohorts.Add(cohort);
        context.LiveSessions.Add(session);
        await context.SaveChangesAsync();

        var publisherMock = new Mock<INotificationPublisher>();
        IReadOnlyCollection<NotificationPushDto>? pushed = null;
        publisherMock
            .Setup(p => p.PublishManyAsync(It.IsAny<IEnumerable<NotificationPushDto>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<NotificationPushDto>, CancellationToken>((items, _) => pushed = items.ToList())
            .Returns(Task.CompletedTask);

        var notificationService = new NotificationService(
            context,
            Mock.Of<IEmailSender>(),
            Mock.Of<IUserLookupService>(),
            Mock.Of<ILogger<NotificationService>>(),
            publisherMock.Object);

        var providerMock = new Mock<ILiveRoomProvider>();
        providerMock.Setup(p => p.IsEnabled).Returns(true);
        providerMock
            .Setup(p => p.GetRecordingsAsync("room-rec-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Pragma.Application.Common.Result<IReadOnlyList<LiveRecordingResult>>.Success(
                [new LiveRecordingResult("rec-1", "room-rec-1", "finished", 1800, DateTime.UtcNow)]));

        var liveService = new LiveSessionService(
            context,
            Mock.Of<ICurrentUserService>(),
            Mock.Of<ICourseAccessService>(),
            providerMock.Object,
            Mock.Of<ILogger<LiveSessionService>>(),
            notificationService: notificationService);

        var result = await liveService.SyncRecordingAsync(session.Id, teacherId, isAdmin: false);

        Assert.True(result.IsSuccess);
        Assert.NotNull(pushed);
        var item = Assert.Single(pushed!);
        Assert.Equal(studentId, item.UserId);
        Assert.Contains("Memarlıq Sessiyası", item.Message);
    }
}
