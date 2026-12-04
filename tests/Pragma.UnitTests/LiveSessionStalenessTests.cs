using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Pragma.Application.Contracts;
using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Pragma.Infrastructure.Services;
using Xunit;

namespace Pragma.UnitTests;

public class LiveSessionStalenessTests
{
    private readonly AppDbContext _context = new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private LiveSessionService Service()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Jitsi:Domain"] = "meet.jit.si" }).Build();
        return new LiveSessionService(_context, Mock.Of<ICurrentUserService>(), Mock.Of<ICourseAccessService>(),
            new JitsiLiveRoomProvider(config, NullLogger<JitsiLiveRoomProvider>.Instance), NullLogger<LiveSessionService>.Instance);
    }

    private LiveSession AddLive(Guid cohortId, DateTime startedUtc, DateTime? heartbeatUtc, int durationMinutes = 90)
    {
        var session = new LiveSession
        {
            CohortId = cohortId,
            Title = "Live",
            ScheduledStartUtc = startedUtc,
            StartedAtUtc = startedUtc,
            DurationMinutes = durationMinutes,
            Status = LiveSessionStatus.Live,
            LastHeartbeatUtc = heartbeatUtc
        };
        _context.LiveSessions.Add(session);
        return session;
    }

    private Guid AddCohort()
    {
        var cohort = new Cohort { Name = "G", CourseId = Guid.NewGuid(), TeacherId = Guid.NewGuid() };
        _context.Cohorts.Add(cohort);
        return cohort.Id;
    }

    [Fact]
    public async Task LiveSessionWithoutHeartbeat_PastDurationAndGrace_IsEnded()
    {
        var cohortId = AddCohort();
        var stale = AddLive(cohortId, DateTime.UtcNow.AddDays(-5), heartbeatUtc: null);
        await _context.SaveChangesAsync();

        var status = await Service().GetCohortLiveStatusAsync(cohortId, Guid.NewGuid(), isAdmin: true);

        Assert.False(status.Value.IsLive);
        Assert.Equal(LiveSessionStatus.Ended, stale.Status);
        Assert.Equal(stale.StartedAtUtc!.Value.AddMinutes(90 + LiveSessionStaleness.NoHeartbeatGraceMinutes), stale.EndedAtUtc);
    }

    [Fact]
    public async Task LiveSessionWithoutHeartbeat_WithinDuration_StaysLive()
    {
        var cohortId = AddCohort();
        var live = AddLive(cohortId, DateTime.UtcNow.AddMinutes(-20), heartbeatUtc: null);
        await _context.SaveChangesAsync();

        var status = await Service().GetCohortLiveStatusAsync(cohortId, Guid.NewGuid(), isAdmin: true);

        Assert.True(status.Value.IsLive);
        Assert.Equal(LiveSessionStatus.Live, live.Status);
    }

    [Fact]
    public async Task LiveSessionWithOldHeartbeat_IsEndedAtLastHeartbeat()
    {
        var cohortId = AddCohort();
        var heartbeat = DateTime.UtcNow.AddMinutes(-5);
        var stale = AddLive(cohortId, DateTime.UtcNow.AddMinutes(-10), heartbeat);
        await _context.SaveChangesAsync();

        var status = await Service().GetCohortLiveStatusAsync(cohortId, Guid.NewGuid(), isAdmin: true);

        Assert.False(status.Value.IsLive);
        Assert.Equal(heartbeat, stale.EndedAtUtc);
    }

    [Theory]
    [InlineData(-20, null, false)]
    [InlineData(-200, null, true)]
    [InlineData(-10, -1, false)]
    [InlineData(-10, -3, true)]
    public void IsStale_UsesHeartbeatWhenPresentOtherwiseDuration(int startedMinutesAgo, int? heartbeatMinutesAgo, bool expected)
    {
        var now = DateTime.UtcNow;
        var session = new LiveSession
        {
            ScheduledStartUtc = now.AddMinutes(startedMinutesAgo),
            DurationMinutes = 90,
            LastHeartbeatUtc = heartbeatMinutesAgo is { } m ? now.AddMinutes(m) : null
        };

        Assert.Equal(expected, LiveSessionStaleness.IsStale(session, now));
    }
}
