using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.LiveSession;
using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Pragma.Infrastructure.Services;
using Xunit;

namespace Pragma.UnitTests;

public class InstructorGroupAccessTests
{
    private readonly Guid _ownerId = Guid.NewGuid();
    private readonly Guid _pendingId = Guid.NewGuid();
    private readonly Guid _otherId = Guid.NewGuid();
    private readonly AppDbContext _context;
    private readonly Mock<IUserLookupService> _lookup = new();
    private readonly Guid _ownerCohortId;
    private readonly Guid _pendingCohortId;

    public InstructorGroupAccessTests()
    {
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _lookup.Setup(l => l.IsPendingInstructorAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => id == _pendingId);
        _lookup.Setup(l => l.GetUsersByIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, UserBasicInfoDto>());

        _ownerCohortId = AddCohort(_ownerId);
        _pendingCohortId = AddCohort(_pendingId);
        _context.SaveChanges();
    }

    private Guid AddCohort(Guid instructorId)
    {
        var category = new Category { Name = "Net", Slug = $"net-{Guid.NewGuid():N}" };
        var course = new Course { Title = "C#", Slug = $"cs-{Guid.NewGuid():N}", Status = CourseStatus.Published, CategoryId = category.Id, InstructorId = instructorId };
        var cohort = new Cohort { CourseId = course.Id, Name = "G", TeacherId = Guid.NewGuid(), StartDate = DateTime.UtcNow.AddDays(-1) };
        _context.AddRange(category, course, cohort);
        return cohort.Id;
    }

    private GroupService Groups() => new(_context, _lookup.Object);

    private LiveSessionService Live(bool isInstructor)
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.Setup(c => c.IsInRole(UserRoles.Instructor)).Returns(isInstructor);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Jitsi:Domain"] = "meet.jit.si" }).Build();
        return new LiveSessionService(_context, currentUser.Object, Mock.Of<ICourseAccessService>(),
            new JitsiLiveRoomProvider(config, NullLogger<JitsiLiveRoomProvider>.Instance),
            NullLogger<LiveSessionService>.Instance, _lookup.Object);
    }

    [Fact]
    public async Task ApprovedOwner_CanOpenGroupAndStartNow()
    {
        var detail = await Groups().GetGroupDetailAsync(_ownerCohortId, _ownerId, isAdmin: false, isInstructor: true);
        Assert.True(detail.IsSuccess);
        Assert.True(detail.Value.CanHost);

        var live = Live(isInstructor: true);
        var start = await live.StartNowAsync(_ownerCohortId, _ownerId, isAdmin: false);
        Assert.True(start.IsSuccess);
        Assert.True((await live.HeartbeatAsync(start.Value.SessionId!.Value, _ownerId, isAdmin: false)).IsSuccess);
        Assert.True((await live.EndLiveSessionAsync(start.Value.SessionId!.Value, _ownerId, isAdmin: false)).IsSuccess);
    }

    [Fact]
    public async Task OtherInstructor_PendingInstructor_AndModerator_AreForbidden()
    {
        Assert.Equal(ErrorType.Forbidden, (await Groups().GetGroupDetailAsync(_ownerCohortId, _otherId, false, isInstructor: true)).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await Groups().GetGroupDetailAsync(_pendingCohortId, _pendingId, false, isInstructor: true)).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await Groups().GetGroupDetailAsync(_ownerCohortId, _ownerId, false, isInstructor: false)).Error.Type);

        Assert.Equal(ErrorType.Forbidden, (await Live(true).StartNowAsync(_ownerCohortId, _otherId, false)).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await Live(true).StartNowAsync(_pendingCohortId, _pendingId, false)).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await Live(false).StartNowAsync(_ownerCohortId, _ownerId, false)).Error.Type);
    }

    [Fact]
    public async Task Admin_CannotStartNow_ForAnotherTeachersGroup()
    {
        var result = await Live(false).StartNowAsync(_ownerCohortId, Guid.NewGuid(), isAdmin: true);

        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
        Assert.Equal("LiveSession.AdminCannotJoin", result.Error.Code);
    }

    [Fact]
    public async Task MyGroups_ReturnsOnlyGroupsTheInstructorCanOpen()
    {
        var owner = await Groups().GetMyGroupsAsync(_ownerId, false, isTeacher: false, isInstructor: true);
        var pending = await Groups().GetMyGroupsAsync(_pendingId, false, isTeacher: false, isInstructor: true);
        var other = await Groups().GetMyGroupsAsync(_otherId, false, isTeacher: false, isInstructor: true);

        Assert.Equal([_ownerCohortId], owner.Value.Select(g => g.CohortId));
        Assert.Empty(pending.Value);
        Assert.Empty(other.Value);
    }

    private static CreateLiveSessionDto Schedule(Guid cohortId) =>
        new(cohortId, "Planlı dərs", DateTime.UtcNow.AddHours(2), 60, null);

    private static UpdateLiveSessionDto Reschedule() =>
        new("Yenilənmiş dərs", DateTime.UtcNow.AddHours(3), 45, null);

    [Fact]
    public async Task ApprovedOwner_CanCreateUpdateCancelAndDeleteScheduledSession()
    {
        var live = Live(isInstructor: true);

        var created = await live.CreateLiveSessionAsync(Schedule(_ownerCohortId), _ownerId, isAdmin: false);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Message : null);

        Assert.True((await live.UpdateLiveSessionAsync(created.Value, Reschedule(), _ownerId, isAdmin: false)).IsSuccess);
        Assert.True((await live.CancelLiveSessionAsync(created.Value, _ownerId, isAdmin: false)).IsSuccess);
        Assert.True((await live.DeleteLiveSessionAsync(created.Value, _ownerId, isAdmin: false)).IsSuccess);
    }

    [Fact]
    public async Task ScheduleOperations_RejectOtherInstructorPendingInstructorModeratorAndAdmin()
    {
        var sessionId = (await Live(true).CreateLiveSessionAsync(Schedule(_ownerCohortId), _ownerId, false)).Value;
        var pendingSession = new LiveSession
        {
            CohortId = _pendingCohortId,
            Title = "Pending",
            ScheduledStartUtc = DateTime.UtcNow.AddHours(2),
            DurationMinutes = 60,
            Status = LiveSessionStatus.Scheduled
        };
        _context.LiveSessions.Add(pendingSession);
        await _context.SaveChangesAsync();
        var pendingSessionId = pendingSession.Id;

        var cases = new (LiveSessionService Service, Guid CohortId, Guid SessionId, Guid UserId, bool IsAdmin, string Code)[]
        {
            (Live(true), _ownerCohortId, sessionId, _otherId, false, "LiveSession.NotCohortHost"),
            (Live(true), _pendingCohortId, pendingSessionId, _pendingId, false, "InstructorPendingApproval"),
            (Live(false), _ownerCohortId, sessionId, _ownerId, false, "LiveSession.NotCohortHost"),
            (Live(false), _ownerCohortId, sessionId, Guid.NewGuid(), true, "LiveSession.AdminCannotManage"),
        };

        foreach (var c in cases)
        {
            AssertForbidden(await c.Service.CreateLiveSessionAsync(Schedule(c.CohortId), c.UserId, c.IsAdmin), c.Code);
            AssertForbidden(await c.Service.UpdateLiveSessionAsync(c.SessionId, Reschedule(), c.UserId, c.IsAdmin), c.Code);
            AssertForbidden(await c.Service.CancelLiveSessionAsync(c.SessionId, c.UserId, c.IsAdmin), c.Code);
            AssertForbidden(await c.Service.DeleteLiveSessionAsync(c.SessionId, c.UserId, c.IsAdmin), c.Code);
        }
    }

    [Fact]
    public async Task PendingInstructor_GetsPendingCodeOnGroupDetail()
    {
        var result = await Groups().GetGroupDetailAsync(_pendingCohortId, _pendingId, false, isInstructor: true);

        Assert.Equal("InstructorPendingApproval", result.Error.Code);
    }

    private static void AssertForbidden(Result result, string code)
    {
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
        Assert.Equal(code, result.Error.Code);
    }

    private static void AssertForbidden<T>(Result<T> result, string code)
    {
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
        Assert.Equal(code, result.Error.Code);
    }
}
