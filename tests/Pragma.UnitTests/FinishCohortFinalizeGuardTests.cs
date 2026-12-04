using Microsoft.EntityFrameworkCore;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.Services;
using Pragma.Application.Validators.Cohorts;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class FinishCohortFinalizeGuardTests
{
    [Fact]
    public async Task FinishCohort_WhenGradeFinalizationFails_ReturnsErrorAndKeepsCohortActive()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var context = new AppDbContext(options);
        var course = new Course { Title = "Backend", Slug = "backend", InstructorId = Guid.NewGuid(), DeliveryMode = DeliveryMode.Cohort };
        var cohort = new Cohort { Name = "BE", Course = course, TeacherId = Guid.NewGuid(), StartDate = DateTime.UtcNow.AddMonths(-1), Status = CohortStatus.Active };
        cohort.Enrollments.Add(new CohortEnrollment { StudentId = Guid.NewGuid(), Status = CohortEnrollmentStatus.Enrolled });
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var deadlineError = Error.Conflict("Cohort.DeadlineNotPassed", "Təhvil müddəti bitməyib.");
        var gradeService = new Mock<IAcademicGradeService>();
        gradeService
            .Setup(g => g.FinalizeCohortGradesAsync(cohort.Id, It.IsAny<Guid>(), true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Failure(deadlineError));

        var service = new CohortService(
            context,
            new Mock<IUserLookupService>().Object,
            new CreateCohortValidator(),
            new UpdateCohortValidator(),
            new CreateCohortScheduleValidator(),
            gradeService.Object,
            new Mock<ICertificateEligibilityPolicy>().Object);

        var result = await service.FinishCohortAsync(cohort.Id, Guid.NewGuid(), isAdmin: true);

        Assert.True(result.IsFailure);
        Assert.Equal("Cohort.DeadlineNotPassed", result.Error.Code);
        context.ChangeTracker.Clear();
        var stored = await context.Cohorts.Include(c => c.Enrollments).SingleAsync(c => c.Id == cohort.Id);
        Assert.Equal(CohortStatus.Active, stored.Status);
        Assert.Empty(await context.Certificates.ToListAsync());
        Assert.All(stored.Enrollments, e => Assert.Equal(CohortEnrollmentStatus.Enrolled, e.Status));
    }
}
