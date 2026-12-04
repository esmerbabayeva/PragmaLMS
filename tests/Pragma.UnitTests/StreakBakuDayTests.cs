using Microsoft.EntityFrameworkCore;
using Moq;
using Pragma.Application.Contracts;
using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class StreakBakuDayTests
{
    private readonly AppDbContext _db = new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly Guid _userId = Guid.NewGuid();

    private sealed class FixedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private static DateTimeOffset Baku(int day, int hour, int minute) =>
        new DateTimeOffset(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(4)).ToUniversalTime();

    private async Task<UserStreak> RecordAsync(DateTimeOffset lastActivityUtc, DateTimeOffset nowUtc, int currentStreak = 3, int totalXp = 100)
    {
        _db.UserStreaks.Add(new UserStreak
        {
            UserId = _userId,
            CurrentStreak = currentStreak,
            LongestStreak = currentStreak,
            TotalXp = totalXp,
            LastActivityDateUtc = lastActivityUtc.UtcDateTime
        });
        _db.UserBadges.Add(new UserBadge { UserId = _userId, BadgeCode = "STREAK_3" });
        await _db.SaveChangesAsync();

        var service = new GamificationService(_db, Mock.Of<ICurrentUserService>(), Mock.Of<IUserLookupService>(), new FixedClock(nowUtc));
        await service.RecordActivityAsync(_userId);
        return await _db.UserStreaks.SingleAsync(s => s.UserId == _userId);
    }

    [Fact]
    public async Task ConsecutiveBakuDay_IncrementsStreakAndGrantsBonus()
    {
        var streak = await RecordAsync(Baku(3, 20, 0), Baku(4, 20, 0));

        Assert.Equal(4, streak.CurrentStreak);
        Assert.Equal(4, streak.LongestStreak);
        Assert.Equal(125, streak.TotalXp);
    }

    [Fact]
    public async Task MissedBakuDay_ResetsStreakAndKeepsLongest()
    {
        var streak = await RecordAsync(Baku(1, 20, 0), Baku(4, 20, 0));

        Assert.Equal(1, streak.CurrentStreak);
        Assert.Equal(3, streak.LongestStreak);
        Assert.Equal(110, streak.TotalXp);
    }

    [Fact]
    public async Task SameBakuDay_KeepsStreakAndGrantsMinorXp()
    {
        var streak = await RecordAsync(Baku(4, 9, 0), Baku(4, 21, 0));

        Assert.Equal(3, streak.CurrentStreak);
        Assert.Equal(105, streak.TotalXp);
        Assert.Equal(Baku(4, 21, 0).UtcDateTime, streak.LastActivityDateUtc);
    }

    [Fact]
    public async Task Baku0359And0401_AcrossUtcMidnight_AreTheSameBakuDay()
    {
        var streak = await RecordAsync(Baku(4, 3, 59), Baku(4, 4, 1));

        Assert.Equal(3, streak.CurrentStreak);
        Assert.Equal(105, streak.TotalXp);
    }

    [Fact]
    public async Task Baku2330To0359_SameUtcDate_IsNextBakuDay()
    {
        var streak = await RecordAsync(Baku(3, 23, 30), Baku(4, 3, 59));

        Assert.Equal(4, streak.CurrentStreak);
        Assert.Equal(125, streak.TotalXp);
    }
}
