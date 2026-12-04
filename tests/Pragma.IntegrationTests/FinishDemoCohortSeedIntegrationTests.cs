using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Pragma.Application.Services;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.IntegrationTests;

public class FinishDemoCohortSeedIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public FinishDemoCohortSeedIntegrationTests(CustomWebApplicationFactory factory) => _factory = factory;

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
    public async Task FinishDemoCohort_IsActiveWithPassedDeadline_HasThreeOutcomes_AndReseedIsIdempotent()
    {
        _factory.CreateClient();
        await ReseedAsync();
        await ReseedAsync();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var cohort = await db.Cohorts.AsNoTracking().SingleAsync(c => c.Name == PragmaDbSeeder.FinishDemoCohortName);
        cohort.Status.Should().Be(CohortStatus.Active);
        cohort.FinalDeadlineUtc.Should().BeBefore(DateTime.UtcNow);
        (cohort.QuizWeight + cohort.MiniProjectWeight + cohort.FinalWeight).Should().Be(100m);

        var enrollments = await db.CohortEnrollments.AsNoTracking().Where(e => e.CohortId == cohort.Id).ToListAsync();
        enrollments.Should().HaveCount(3);

        var grades = await db.CohortGradeEntries.AsNoTracking().Where(g => g.CohortId == cohort.Id).ToListAsync();
        var attendance = await db.AttendanceRecords.AsNoTracking().Where(a => a.CohortId == cohort.Id).ToListAsync();

        var outcomes = enrollments.Select(e =>
        {
            var mini = grades.Single(g => g.StudentId == e.StudentId && g.ComponentType == GradeComponentType.MiniProject).Score;
            var final = grades.Single(g => g.StudentId == e.StudentId && g.ComponentType == GradeComponentType.Final).Score;
            var (score, _) = AcademicGradeService.CalculateFinalScore(null, mini, final, cohort.QuizWeight, cohort.MiniProjectWeight, cohort.FinalWeight, isCohortFinished: true);
            var records = attendance.Where(a => a.StudentId == e.StudentId).ToList();
            var absences = records.Count(a => a.Status == AttendanceStatus.Absent) + records.Count(a => a.Status == AttendanceStatus.Late) / cohort.LateToAbsenceRatio;
            return absences > cohort.MaxAbsenceLimit ? "None" : score >= 70m ? "Diploma" : "Attendance";
        }).ToList();

        outcomes.Should().BeEquivalentTo(new[] { "Diploma", "Attendance", "None" });
    }
}
