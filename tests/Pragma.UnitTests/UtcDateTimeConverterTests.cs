using Microsoft.EntityFrameworkCore;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class UtcDateTimeConverterTests
{
    private static DbContextOptions<AppDbContext> NewOptions() =>
        new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

    private static LiveSession NewSession(DateTime scheduled, DateTime? started) => new()
    {
        CohortId = Guid.NewGuid(),
        Title = "UTC",
        ScheduledStartUtc = scheduled,
        StartedAtUtc = started,
        DurationMinutes = 90,
        Status = LiveSessionStatus.Scheduled
    };

    [Fact]
    public async Task DateTimesReadFromDatabase_AreMarkedUtc_WithoutShiftingValue()
    {
        var options = NewOptions();
        var raw = new DateTime(2026, 12, 4, 10, 0, 0, DateTimeKind.Unspecified);
        Guid id;
        await using (var db = new AppDbContext(options))
        {
            var session = NewSession(raw, raw.AddMinutes(5));
            db.LiveSessions.Add(session);
            await db.SaveChangesAsync();
            id = session.Id;
        }

        await using (var db = new AppDbContext(options))
        {
            var loaded = await db.LiveSessions.AsNoTracking().SingleAsync(s => s.Id == id);
            Assert.Equal(DateTimeKind.Utc, loaded.ScheduledStartUtc.Kind);
            Assert.Equal(raw.Ticks, loaded.ScheduledStartUtc.Ticks);
            Assert.Equal(DateTimeKind.Utc, loaded.StartedAtUtc!.Value.Kind);
            Assert.Null(loaded.EndedAtUtc);
            Assert.Equal(DateTimeKind.Utc, loaded.CreatedAtUtc.Kind);
        }
    }

    [Fact]
    public async Task LocalDateTime_IsStoredAsUtcInstant()
    {
        var options = NewOptions();
        var utc = new DateTime(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc);
        Guid id;
        await using (var db = new AppDbContext(options))
        {
            var session = NewSession(utc.ToLocalTime(), null);
            db.LiveSessions.Add(session);
            await db.SaveChangesAsync();
            id = session.Id;
        }

        await using (var db = new AppDbContext(options))
        {
            var loaded = await db.LiveSessions.AsNoTracking().SingleAsync(s => s.Id == id);
            Assert.Equal(utc, loaded.ScheduledStartUtc);
            Assert.Equal(DateTimeKind.Utc, loaded.ScheduledStartUtc.Kind);
        }
    }
}
