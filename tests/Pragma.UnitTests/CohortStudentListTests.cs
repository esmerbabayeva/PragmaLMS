using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Auth;
using Pragma.Application.DTOs.Cohorts;
using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class CohortStudentListTests
{
    [Fact]
    public async Task GetCohortStudents_ReturnsEnrollmentIdAndManualGrades()
    {
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

        var course = new Course { Title = "Course", Slug = "course-students", InstructorId = Guid.NewGuid() };
        context.Courses.Add(course);
        var cohort = new Cohort { Name = "C1", CourseId = course.Id, LateToAbsenceRatio = 3 };
        var gradedStudent = Guid.NewGuid();
        var ungradedStudent = Guid.NewGuid();
        var gradedEnrollment = new CohortEnrollment { CohortId = cohort.Id, StudentId = gradedStudent };
        var ungradedEnrollment = new CohortEnrollment { CohortId = cohort.Id, StudentId = ungradedStudent };
        context.Cohorts.Add(cohort);
        context.CohortEnrollments.AddRange(gradedEnrollment, ungradedEnrollment);
        context.CohortGradeEntries.AddRange(
            new CohortGradeEntry { CohortId = cohort.Id, StudentId = gradedStudent, ComponentType = GradeComponentType.MiniProject, Score = 82.5m },
            new CohortGradeEntry { CohortId = cohort.Id, StudentId = gradedStudent, ComponentType = GradeComponentType.Final, Score = 91m });
        await context.SaveChangesAsync();

        var userLookup = new Mock<IUserLookupService>();
        userLookup.Setup(u => u.GetUsersByIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, UserBasicInfoDto>());

        var service = new CohortService(
            context,
            userLookup.Object,
            new Mock<IValidator<CreateCohortDto>>().Object,
            new Mock<IValidator<UpdateCohortDto>>().Object,
            new Mock<IValidator<CreateCohortScheduleDto>>().Object,
            new Mock<IAcademicGradeService>().Object,
            new CertificateEligibilityPolicy());

        var result = await service.GetCohortStudentsAsync(cohort.Id, Guid.NewGuid(), isAdmin: true);

        Assert.True(result.IsSuccess);
        var graded = Assert.Single(result.Value!, s => s.StudentId == gradedStudent);
        Assert.Equal(gradedEnrollment.Id, graded.EnrollmentId);
        Assert.Equal(82.5m, graded.MiniProjectGrade);
        Assert.Equal(91m, graded.FinalGrade);

        var ungraded = Assert.Single(result.Value!, s => s.StudentId == ungradedStudent);
        Assert.Equal(ungradedEnrollment.Id, ungraded.EnrollmentId);
        Assert.Null(ungraded.MiniProjectGrade);
        Assert.Null(ungraded.FinalGrade);
    }
}
