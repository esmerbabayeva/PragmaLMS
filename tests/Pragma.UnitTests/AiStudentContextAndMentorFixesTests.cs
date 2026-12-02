using Microsoft.EntityFrameworkCore;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.AiMentor;
using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class AiStudentContextAndMentorFixesTests
{
    private static AppDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static Mock<IUserLookupService> Lookup()
    {
        var lookup = new Mock<IUserLookupService>();
        lookup.Setup(l => l.GetUserByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync((Guid id, CancellationToken _) => new UserBasicInfoDto(id, "Aysel Məmmədova", "a@test.az"));
        lookup.Setup(l => l.GetUsersByIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync(new Dictionary<Guid, UserBasicInfoDto>());
        return lookup;
    }

    private static async Task<(Guid StudentId, Guid CohortId)> SeedCohortAsync(AppDbContext db)
    {
        var studentId = Guid.NewGuid();
        var category = new Category { Name = "Backend", Slug = "be-" + Guid.NewGuid().ToString("N")[..6] };
        var course = new Course { Title = "C# Backend", Slug = "cs-" + Guid.NewGuid().ToString("N")[..6], Category = category, InstructorId = Guid.NewGuid(), DeliveryMode = DeliveryMode.Cohort };
        var cohort = new Cohort { Name = "BE-101", Course = course, TeacherId = Guid.NewGuid(), Status = CohortStatus.Active, StartDate = DateTime.UtcNow.AddDays(-30), MaxAbsenceLimit = 6, LateToAbsenceRatio = 3 };
        db.Cohorts.Add(cohort);
        db.CohortEnrollments.Add(new CohortEnrollment { Cohort = cohort, StudentId = studentId });
        db.CohortSchedules.Add(new CohortSchedule { Cohort = cohort, DayOfWeek = DayOfWeek.Monday, StartTime = new TimeSpan(19, 0, 0), EndTime = new TimeSpan(21, 0, 0) });
        var day = new DateOnly(2026, 11, 2);
        db.AttendanceRecords.AddRange(
            new AttendanceRecord { Cohort = cohort, StudentId = studentId, Date = day, Status = AttendanceStatus.Absent },
            new AttendanceRecord { Cohort = cohort, StudentId = studentId, Date = day.AddDays(1), Status = AttendanceStatus.Late },
            new AttendanceRecord { Cohort = cohort, StudentId = studentId, Date = day.AddDays(2), Status = AttendanceStatus.Late },
            new AttendanceRecord { Cohort = cohort, StudentId = studentId, Date = day.AddDays(3), Status = AttendanceStatus.Late },
            new AttendanceRecord { Cohort = cohort, StudentId = studentId, Date = day.AddDays(4), Status = AttendanceStatus.Excused },
            new AttendanceRecord { Cohort = cohort, StudentId = Guid.NewGuid(), Date = day, Status = AttendanceStatus.Absent });
        db.CohortGradeEntries.Add(new CohortGradeEntry { Cohort = cohort, StudentId = studentId, ComponentType = GradeComponentType.MiniProject, Score = 80m });
        db.LiveSessions.Add(new LiveSession { Cohort = cohort, Title = "Canlı", ScheduledStartUtc = DateTime.UtcNow.AddHours(2) });
        await db.SaveChangesAsync();
        return (studentId, cohort.Id);
    }

    [Fact]
    public async Task ContextBuilder_CollectsCohortScheduleAbsencesAndScores()
    {
        await using var db = CreateDb();
        var (studentId, _) = await SeedCohortAsync(db);
        var builder = new AiStudentContextBuilder(db, new AcademicGradeService(db, Lookup().Object), Lookup().Object);

        var ctx = await builder.BuildAsync(studentId);

        var c = Assert.Single(ctx.Cohorts);
        Assert.Equal("BE-101", c.CohortName);
        Assert.Equal("C# Backend", c.CourseTitle);
        Assert.Equal(1, c.AbsentCount);
        Assert.Equal(3, c.LateCount);
        Assert.Equal(1, c.ExcusedCount);
        Assert.Equal(2, c.EffectiveAbsences);
        Assert.Equal(6, c.MaxAbsenceLimit);
        Assert.Equal(80m, c.MiniProjectScore);
        Assert.True(c.IsProvisional);
        Assert.NotNull(c.NextLiveSessionUtc);
        Assert.Single(c.Schedule);

        var text = ctx.ToPromptText();
        Assert.Contains("Aysel Məmmədova", text);
        Assert.Contains("qayıb 2/6", text);
        Assert.Contains("Monday 19:00–21:00", text);
        Assert.Contains("Mini layihə 80.0", text);
        Assert.Contains("müvəqqəti", text);
    }

    [Fact]
    public async Task ContextBuilder_StudentWithoutCohort_ReturnsEmpty()
    {
        await using var db = CreateDb();
        await SeedCohortAsync(db);
        var builder = new AiStudentContextBuilder(db, new AcademicGradeService(db, Lookup().Object), Lookup().Object);

        var ctx = await builder.BuildAsync(Guid.NewGuid());

        Assert.True(ctx.IsEmpty);
        Assert.Equal("Tələbənin aktiv qrupu yoxdur.", ctx.ToPromptText());
    }

    [Theory]
    [InlineData("hi", true)]
    [InlineData("hello there", true)]
    [InlineData("salam", true)]
    [InlineData("which grade do i have", false)]
    [InlineData("this is about history", false)]
    [InlineData("how is the final grade calculated?", false)]
    public void ContainsGreeting_UsesWordBoundaryForShortEnglishWords(string question, bool expected)
    {
        Assert.Equal(expected, AiMentorService.ContainsGreeting(question));
    }

    [Fact]
    public async Task GlobalQuestion_AboutAbsences_IncludesStudentRealData()
    {
        await using var db = CreateDb();
        var (studentId, _) = await SeedCohortAsync(db);
        var user = new Mock<ICurrentUserService>();
        user.Setup(u => u.UserId).Returns(studentId);
        var builder = new AiStudentContextBuilder(db, new AcademicGradeService(db, Lookup().Object), Lookup().Object);
        var service = new AiMentorService(db, user.Object, new Mock<ICourseAccessService>().Object, new AiSettings { Provider = "Fallback" }, contextBuilder: builder);

        var result = await service.AskGlobalQuestionAsync("Which absence limit do I have? qayıb");

        Assert.True(result.IsSuccess);
        Assert.Contains("Qayıb = Absent + floor(Late / 3)", result.Value.Answer);
        Assert.Contains("BE-101", result.Value.Answer);
        Assert.Contains("qayıb 2/6", result.Value.Answer);
    }

    [Fact]
    public void GlobalSystemPrompt_ContainsRulesAndStudentData()
    {
        var ctx = new AiStudentContext("T", [new AiCohortSnapshot("G1", "K", CohortStatus.Active, CohortEnrollmentStatus.Enrolled, [], 1, 0, 0, 1, 6, 3, 30m, 30m, 40m, 90m, null, null, 90m, true, null)]);

        var prompt = AiMentorService.BuildGlobalSystemPrompt(ctx);

        Assert.Contains("floor(Late / LateToAbsenceRatio)", prompt);
        Assert.Contains("30/30/40", prompt);
        Assert.Contains("≥ 70.0", prompt);
        Assert.Contains("Qrup: G1", prompt);
    }

    [Fact]
    public void GeminiUrl_UsesConfiguredModel_AndTextExtractionIsTolerant()
    {
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent", AiMentorService.BuildGeminiUrl(AiSettings.DefaultGeminiModel));
        Assert.Equal("cavab", AiMentorService.ExtractGeminiText("""{"candidates":[{"content":{"parts":[{"text":"cavab"}]}}]}"""));
        Assert.Null(AiMentorService.ExtractGeminiText("""{"promptFeedback":{"blockReason":"SAFETY"}}"""));
        Assert.Null(AiMentorService.ExtractGeminiText("""{"candidates":[]}"""));
    }
}
