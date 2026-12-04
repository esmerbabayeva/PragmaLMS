using Microsoft.EntityFrameworkCore;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Courses;
using Pragma.Application.Services;
using Pragma.Application.Validators.Courses;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class CourseDeliveryModeTests
{
    private readonly AppDbContext _context = new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private CourseService Service()
    {
        var access = new Mock<ICourseAccessService>();
        access.Setup(a => a.CanManageCourseAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), true, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        return new CourseService(_context, access.Object, new CreateCourseValidator(), new UpdateCourseValidator(), Mock.Of<IAuditLogService>());
    }

    private Course AddCourse(DeliveryMode mode)
    {
        var category = new Category { Name = "Net", Slug = $"net-{Guid.NewGuid():N}" };
        var course = new Course { Title = "C#", Slug = $"cs-{Guid.NewGuid():N}", Category = category, DeliveryMode = mode, Level = CourseLevel.Beginner, InstructorId = Guid.NewGuid() };
        _context.AddRange(category, course);
        return course;
    }

    private static UpdateCourseDto Update(Course course, DeliveryMode mode) =>
        new(course.Title, null, null, null, 0, true, CourseLevel.Beginner, course.CategoryId, CourseStatus.Draft, DeliveryMode: mode);

    [Fact]
    public async Task SelfPacedCourse_CanSwitchToCohort()
    {
        var course = AddCourse(DeliveryMode.SelfPaced);
        await _context.SaveChangesAsync();

        var result = await Service().UpdateCourseAsync(course.Id, Update(course, DeliveryMode.Cohort), Guid.NewGuid(), isAdmin: true);

        Assert.True(result.IsSuccess);
        Assert.Equal(DeliveryMode.Cohort, course.DeliveryMode);
    }

    [Fact]
    public async Task CohortCourseWithCohorts_CannotSwitchBackToSelfPaced()
    {
        var course = AddCourse(DeliveryMode.Cohort);
        _context.Cohorts.Add(new Cohort { CourseId = course.Id, Name = "G", TeacherId = Guid.NewGuid() });
        await _context.SaveChangesAsync();

        var result = await Service().UpdateCourseAsync(course.Id, Update(course, DeliveryMode.SelfPaced), Guid.NewGuid(), isAdmin: true);

        Assert.Equal(ErrorType.Conflict, result.Error.Type);
        Assert.Equal("Course.DeliveryModeLocked", result.Error.Code);
        Assert.Equal(DeliveryMode.Cohort, course.DeliveryMode);
    }
}
