using Microsoft.EntityFrameworkCore;
using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class StudentCourseGradeServiceTests
{
    private static AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static (Course Course, Lesson[] Lessons, Quiz[] Quizzes) BuildCourse(AppDbContext db, string title)
    {
        var course = new Course { Title = title, Slug = title.ToLowerInvariant() + "-" + Guid.NewGuid().ToString("N")[..4], InstructorId = Guid.NewGuid() };
        var module = new Module { Title = "M1", OrderIndex = 1, Course = course };
        var lessons = Enumerable.Range(1, 4).Select(i => new Lesson { Title = "L" + i, OrderIndex = i, Module = module }).ToArray();
        var quizzes = new[]
        {
            new Quiz { Title = "Quiz A", Lesson = lessons[1], MaxAttempts = 3, PassingScorePercentage = 70 },
            new Quiz { Title = "Quiz B", Lesson = lessons[3], MaxAttempts = 2, PassingScorePercentage = 60 }
        };
        db.AddRange(course, module);
        db.Lessons.AddRange(lessons);
        db.Quizzes.AddRange(quizzes);
        return (course, lessons, quizzes);
    }

    private static QuizAttempt Attempt(Guid studentId, Guid quizId, double score, bool passed, QuizAttemptStatus status = QuizAttemptStatus.Completed) =>
        new() { StudentId = studentId, QuizId = quizId, ScorePercentage = score, IsPassed = passed, Status = status, StartedAtUtc = DateTime.UtcNow.AddMinutes(-10), CompletedAtUtc = DateTime.UtcNow };

    [Fact]
    public async Task GetMyCourseGrades_ReturnsProgressAndBestScorePerQuiz()
    {
        await using var db = CreateContext();
        var studentId = Guid.NewGuid();
        var (course, lessons, quizzes) = BuildCourse(db, "Backend");
        db.Enrollments.Add(new Enrollment { CourseId = course.Id, StudentId = studentId });
        db.LessonProgresses.AddRange(
            new LessonProgress { StudentId = studentId, LessonId = lessons[0].Id, IsCompleted = true },
            new LessonProgress { StudentId = studentId, LessonId = lessons[1].Id, IsCompleted = true },
            new LessonProgress { StudentId = studentId, LessonId = lessons[2].Id, IsCompleted = false });
        db.QuizAttempts.AddRange(
            Attempt(studentId, quizzes[0].Id, 50, false),
            Attempt(studentId, quizzes[0].Id, 85, true),
            Attempt(studentId, quizzes[1].Id, 99, true, QuizAttemptStatus.InProgress),
            Attempt(Guid.NewGuid(), quizzes[1].Id, 100, true));
        await db.SaveChangesAsync();

        var result = await new StudentCourseGradeService(db).GetMyCourseGradesAsync(studentId);

        Assert.True(result.IsSuccess);
        var grade = Assert.Single(result.Value);
        Assert.Equal(50.0, grade.ProgressPercentage);
        Assert.Equal(2, grade.CompletedLessons);
        Assert.Equal(4, grade.TotalLessons);
        Assert.False(grade.IsCompleted);
        Assert.Equal(2, grade.TotalQuizzes);
        Assert.Equal(1, grade.QuizzesAttempted);
        Assert.Equal(85.0, grade.AverageQuizScore);

        var quizA = grade.Quizzes.Single(q => q.QuizTitle == "Quiz A");
        Assert.Equal(85.0, quizA.BestScorePercentage);
        Assert.True(quizA.IsPassed);
        Assert.Equal(2, quizA.AttemptCount);
        Assert.Equal("L2", quizA.LessonTitle);

        var quizB = grade.Quizzes.Single(q => q.QuizTitle == "Quiz B");
        Assert.Null(quizB.BestScorePercentage);
        Assert.Equal(0, quizB.AttemptCount);
        Assert.Equal(new[] { "Quiz A", "Quiz B" }, grade.Quizzes.Select(q => q.QuizTitle));
    }

    [Fact]
    public async Task GetMyCourseGrades_IncludesActiveCohortCourse_ExcludesDroppedAndOthers()
    {
        await using var db = CreateContext();
        var studentId = Guid.NewGuid();
        var (cohortCourse, _, _) = BuildCourse(db, "Frontend");
        var (droppedCourse, _, _) = BuildCourse(db, "Data");
        BuildCourse(db, "Unrelated");
        var active = new Cohort { Name = "FE-1", CourseId = cohortCourse.Id, TeacherId = Guid.NewGuid() };
        var dropped = new Cohort { Name = "DA-1", CourseId = droppedCourse.Id, TeacherId = Guid.NewGuid() };
        db.Cohorts.AddRange(active, dropped);
        db.CohortEnrollments.AddRange(
            new CohortEnrollment { Cohort = active, StudentId = studentId, Status = CohortEnrollmentStatus.Enrolled },
            new CohortEnrollment { Cohort = dropped, StudentId = studentId, Status = CohortEnrollmentStatus.Dropped });
        await db.SaveChangesAsync();

        var result = await new StudentCourseGradeService(db).GetMyCourseGradesAsync(studentId);

        var grade = Assert.Single(result.Value);
        Assert.Equal("Frontend", grade.CourseTitle);
        Assert.Equal(0.0, grade.ProgressPercentage);
        Assert.Null(grade.AverageQuizScore);
    }

    [Fact]
    public async Task GetMyCourseGrades_NoEnrollments_ReturnsEmpty()
    {
        await using var db = CreateContext();
        var result = await new StudentCourseGradeService(db).GetMyCourseGradesAsync(Guid.NewGuid());
        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value);
    }
}
