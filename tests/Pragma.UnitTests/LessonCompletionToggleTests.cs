using Microsoft.EntityFrameworkCore;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class LessonCompletionToggleTests
{
    private sealed record Fixture(AppDbContext Context, LearningProgressService Service, Guid StudentId, Guid CourseId, Guid TextLessonId, Guid VideoLessonId);

    private static async Task<Fixture> CreateAsync(bool canAccess = true)
    {
        var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var studentId = Guid.NewGuid();
        var course = new Course { Title = "Kurs", Slug = "kurs-" + Guid.NewGuid().ToString("N")[..6], InstructorId = Guid.NewGuid() };
        var module = new Module { Title = "Modul 1", OrderIndex = 1, Course = course };
        var textLesson = new Lesson { Title = "Mətn dərsi", OrderIndex = 1, Module = module, Content = "Yalnız mətn" };
        var videoLesson = new Lesson { Title = "Video dərsi", OrderIndex = 2, Module = module, VideoUrl = "https://www.youtube.com/watch?v=2yJgwwDcgV8" };
        context.AddRange(course, module, textLesson, videoLesson);
        context.Enrollments.Add(new Enrollment { CourseId = course.Id, StudentId = studentId });
        await context.SaveChangesAsync();

        var currentUser = new Mock<ICurrentUserService>();
        currentUser.Setup(u => u.UserId).Returns(studentId);
        var access = new Mock<ICourseAccessService>();
        access.Setup(a => a.CanAccessLessonAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync(canAccess);

        return new Fixture(context, new LearningProgressService(context, currentUser.Object, access.Object), studentId, course.Id, textLesson.Id, videoLesson.Id);
    }

    private static Task<Enrollment> EnrollmentAsync(Fixture f) =>
        f.Context.Enrollments.AsNoTracking().SingleAsync(e => e.CourseId == f.CourseId && e.StudentId == f.StudentId);

    [Fact]
    public async Task Toggle_TextLessonWithoutVideo_MarksCompleteAndRecalculatesProgress()
    {
        var f = await CreateAsync();

        var result = await f.Service.ToggleLessonCompleteAsync(f.TextLessonId);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.IsCompleted);
        var enrollment = await EnrollmentAsync(f);
        Assert.Equal(50.0, enrollment.ProgressPercentage, 1);
        Assert.False(enrollment.IsCompleted);
    }

    [Fact]
    public async Task Toggle_AllLessons_CompletesCourse_AndToggleBackReopensIt()
    {
        var f = await CreateAsync();

        await f.Service.ToggleLessonCompleteAsync(f.TextLessonId);
        await f.Service.ToggleLessonCompleteAsync(f.VideoLessonId);
        var completed = await EnrollmentAsync(f);

        var undo = await f.Service.ToggleLessonCompleteAsync(f.VideoLessonId);
        var reopened = await EnrollmentAsync(f);

        Assert.Equal(100.0, completed.ProgressPercentage, 1);
        Assert.True(completed.IsCompleted);
        Assert.False(undo.Value.IsCompleted);
        Assert.Equal(50.0, reopened.ProgressPercentage, 1);
        Assert.False(reopened.IsCompleted);
    }

    [Fact]
    public async Task Toggle_WithoutLessonAccess_ReturnsForbidden()
    {
        var f = await CreateAsync(canAccess: false);

        var result = await f.Service.ToggleLessonCompleteAsync(f.TextLessonId);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
        Assert.Empty(f.Context.LessonProgresses);
    }
}
