using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.IntegrationTests;

public class SeedVideoCatalogIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public SeedVideoCatalogIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task ReseedAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        await PragmaDbSeeder.SeedAsync(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<UserManager<ApplicationUser>>(),
            sp.GetRequiredService<RoleManager<ApplicationRole>>(),
            NullLogger.Instance,
            sp.GetRequiredService<IConfiguration>(),
            sp.GetRequiredService<IHostEnvironment>());
    }

    [Fact]
    public async Task SeededCourses_EveryCatalogLesson_IsVideoWithCatalogUrlAndDuration()
    {
        _factory.CreateClient();
        await ReseedAsync();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var slugs = SeedVideoCatalog.Lessons.Select(v => v.CourseSlug).Distinct().ToList();
        var lessons = await db.Lessons.AsNoTracking()
            .Where(l => slugs.Contains(l.Module!.Course!.Slug))
            .Select(l => new { Slug = l.Module!.Course!.Slug, l.Title, l.Type, l.VideoUrl, l.DurationSeconds })
            .ToListAsync();

        foreach (var video in SeedVideoCatalog.Lessons)
        {
            var lesson = lessons.SingleOrDefault(l => l.Slug == video.CourseSlug && l.Title == video.LessonTitle);
            lesson.Should().NotBeNull(video.LessonTitle);
            lesson!.Type.Should().Be(LessonType.Video, video.LessonTitle);
            lesson.VideoUrl.Should().Be(video.Url, video.LessonTitle);
            lesson.DurationSeconds.Should().Be(video.DurationSeconds, video.LessonTitle);
        }

        var catalogUrls = SeedVideoCatalog.Lessons.Select(v => v.Url).ToHashSet();
        lessons.Where(l => l.Type == LessonType.Video)
            .Should().OnlyContain(l => l.VideoUrl != null && catalogUrls.Contains(l.VideoUrl));
    }

    [Fact]
    public async Task Reseed_RepairsBrokenLessonVideoAndRecordingUrls()
    {
        _factory.CreateClient();
        await ReseedAsync();
        var target = SeedVideoCatalog.Lessons[0];
        var recording = SeedVideoCatalog.Recordings[0];

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var lesson = await db.Lessons.FirstAsync(l => l.Module!.Course!.Slug == target.CourseSlug && l.Title == target.LessonTitle);
            lesson.VideoUrl = "https://www.youtube.com/watch?v=yF_04-o32Ww";
            var session = await db.LiveSessions.FirstOrDefaultAsync(s => s.RoomName == recording.RoomName);
            if (session != null)
                session.RecordingUrl = "https://www.youtube.com/watch?v=2yJgwwDcgV8";
            await db.SaveChangesAsync();
        }

        await ReseedAsync();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var url = await db.Lessons.AsNoTracking()
                .Where(l => l.Module!.Course!.Slug == target.CourseSlug && l.Title == target.LessonTitle)
                .Select(l => l.VideoUrl)
                .SingleAsync();
            url.Should().Be(target.Url);

            var recordingUrls = await db.LiveSessions.AsNoTracking()
                .Where(s => s.RoomName == recording.RoomName)
                .Select(s => s.RecordingUrl)
                .ToListAsync();
            recordingUrls.Should().OnlyContain(u => u == recording.Url);
        }
    }
}
