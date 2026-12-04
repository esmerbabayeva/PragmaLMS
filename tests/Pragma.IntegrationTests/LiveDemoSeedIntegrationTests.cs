using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Pragma.Application.DTOs.Auth;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.IntegrationTests;

public class LiveDemoSeedIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public LiveDemoSeedIntegrationTests(CustomWebApplicationFactory factory)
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
    public async Task LiveDemoAccounts_CanLogIn_WithSeedDefaultPassword()
    {
        var client = _factory.CreateClient();

        foreach (var email in new[] { PragmaDbSeeder.LiveDemoTeacherEmail, PragmaDbSeeder.LiveDemoStudentEmail })
        {
            var res = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto(email, CustomWebApplicationFactory.TestDefaultPassword));
            res.StatusCode.Should().Be(HttpStatusCode.OK, email);
        }
    }

    [Fact]
    public async Task LiveDemoCohort_HasSingleScheduledSessionSoon_AndReseedIsIdempotent()
    {
        _factory.CreateClient();
        await ReseedAsync();
        var before = DateTime.UtcNow;
        await ReseedAsync();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var teacher = (await users.FindByEmailAsync(PragmaDbSeeder.LiveDemoTeacherEmail))!;
        var student = (await users.FindByEmailAsync(PragmaDbSeeder.LiveDemoStudentEmail))!;

        var cohort = await db.Cohorts.AsNoTracking().SingleAsync(c => c.Name == PragmaDbSeeder.LiveDemoCohortName);
        cohort.TeacherId.Should().Be(teacher.Id);
        cohort.Status.Should().Be(CohortStatus.Active);
        (await db.CohortEnrollments.CountAsync(e => e.CohortId == cohort.Id && e.StudentId == student.Id)).Should().Be(1);
        (await users.IsInRoleAsync(teacher, UserRoles.Teacher)).Should().BeTrue();
        (await users.IsInRoleAsync(student, UserRoles.Student)).Should().BeTrue();

        var session = await db.LiveSessions.AsNoTracking().SingleAsync(s => s.CohortId == cohort.Id);
        session.Status.Should().Be(LiveSessionStatus.Scheduled);
        session.ScheduledStartUtc.Should().BeOnOrAfter(before.Add(PragmaDbSeeder.LiveDemoLeadTime).AddSeconds(-1));
        session.ScheduledStartUtc.Should().BeOnOrBefore(DateTime.UtcNow.Add(PragmaDbSeeder.LiveDemoLeadTime));
        session.MeetingUrl.Should().Contain(PragmaDbSeeder.LiveDemoRoomName);
    }

    [Fact]
    public async Task Reseed_ResetsLeftoverLiveDemoSession_ToScheduled()
    {
        _factory.CreateClient();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var demo = await db.LiveSessions.SingleAsync(s => s.RoomName == PragmaDbSeeder.LiveDemoRoomName);
            demo.Status = LiveSessionStatus.Live;
            demo.StartedAtUtc = DateTime.UtcNow.AddMinutes(-5);
            await db.SaveChangesAsync();
        }

        await ReseedAsync();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var reset = await verifyDb.LiveSessions.AsNoTracking().SingleAsync(s => s.RoomName == PragmaDbSeeder.LiveDemoRoomName);
        reset.Status.Should().Be(LiveSessionStatus.Scheduled);
        reset.StartedAtUtc.Should().BeNull();
    }

    [Fact]
    public async Task ExtraSeedLessons_AreCreatedOnce_WithCatalogVideosAndOpenTextQuiz()
    {
        _factory.CreateClient();
        await ReseedAsync();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var modules = await db.Modules.AsNoTracking()
            .Where(m => m.Title == "Modul 3: Xəta idarəsi və autentifikasiya" || m.Title == "Modul 2: Fetch API və əlçatanlıq" || m.Title == "Modul 2: Prompt mühəndisliyi və AI təhlükəsizliyi")
            .Select(m => new { m.Id, Lessons = m.Lessons.Count, VideoLessons = m.Lessons.Count(l => l.VideoUrl != null) })
            .ToListAsync();
        modules.Should().HaveCount(3, "təkrar seed dublikat modul yaratmamalıdır");
        modules.Should().OnlyContain(m => m.Lessons == 3 && m.VideoLessons == 2, "mövzu dərsləri kataloq videosu alır, bölmə testi isə mətn qalır");

        var moduleIds = modules.Select(m => m.Id).ToList();
        var quizzes = await db.Quizzes.AsNoTracking()
            .Where(q => moduleIds.Contains(q.Lesson!.ModuleId))
            .Select(q => new { q.PassingScorePercentage, Open = q.Questions.Count(x => x.Type == QuestionType.OpenText && x.SampleAnswer != null) })
            .ToListAsync();
        quizzes.Should().HaveCount(3);
        quizzes.Should().OnlyContain(q => q.PassingScorePercentage == 60 && q.Open == 1);
    }
}
