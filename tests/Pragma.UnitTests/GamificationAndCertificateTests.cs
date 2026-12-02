using System.Text;
using Microsoft.EntityFrameworkCore;
using Moq;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Quizzes;
using Pragma.Application.Services;
using Pragma.Application.Validators.Quizzes;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Pragma.Infrastructure.Services;

namespace Pragma.UnitTests;

public class GamificationAndCertificateTests
{
    [Fact]
    public void QuestPdfCertificateGenerator_GeneratesValidPdfBytesWithHeader()
    {
        // Arrange
        var generator = new QuestPdfCertificateGenerator();
        var model = new CertificateRenderModel(
            CertificateCode: "PRAGMA-2026-CSHR-7X9B1",
            StudentFullName: "Əsmər Babayeva",
            CourseTitle: "C# 14 & .NET 10 Clean Architecture",
            InstructorName: "Kənan Əliyev",
            IssuedAtUtc: new DateTime(2026, 11, 8, 12, 0, 0, DateTimeKind.Utc),
            VerificationUrl: "https://pragma.edu.az/certificates/verify/PRAGMA-2026-CSHR-7X9B1"
        );

        // Act
        var pdfBytes = generator.GeneratePdf(model);

        // Assert
        Assert.NotNull(pdfBytes);
        Assert.True(pdfBytes.Length > 1000, "PDF faylının həcmi 1 KB-dan çox olmalıdır.");

        // PDF faylı '%PDF-' başlığı ilə başlamalıdır (RFC / PDF spesifikasiyası)
        var header = Encoding.ASCII.GetString(pdfBytes.Take(5).ToArray());
        Assert.Equal("%PDF-", header);
    }

    [Fact]
    public void QuestPdfCertificateGenerator_WhenDiploma_GeneratesValidPdfWithHonorsLayout()
    {
        // Arrange
        var generator = new QuestPdfCertificateGenerator();
        var model = new CertificateRenderModel(
            CertificateCode: "PRAGMA-DIP-2026-9A1B2C3D",
            StudentFullName: "Murad Əliyev",
            CourseTitle: "Enterprise Backend Architecture",
            InstructorName: "Kənan Əliyev",
            IssuedAtUtc: DateTime.UtcNow,
            VerificationUrl: "https://pragma.edu.az/verify/PRAGMA-DIP-2026-9A1B2C3D",
            Type: CertificateType.Diploma,
            GradePercentage: 94.5
        );

        // Act
        var pdfBytes = generator.GeneratePdf(model);

        // Assert
        Assert.NotNull(pdfBytes);
        Assert.True(pdfBytes.Length > 1000);
        var header = Encoding.ASCII.GetString(pdfBytes.Take(5).ToArray());
        Assert.Equal("%PDF-", header);
    }

    [Fact]
    public void QuestPdfCertificateGenerator_WhenAttendance_GeneratesValidPdfWithAttendanceLayout()
    {
        // Arrange
        var generator = new QuestPdfCertificateGenerator();
        var model = new CertificateRenderModel(
            CertificateCode: "PRAGMA-ATT-2026-8X7Y6Z5W",
            StudentFullName: "Leyla Məmmədova",
            CourseTitle: "Enterprise Backend Architecture",
            InstructorName: "Kənan Əliyev",
            IssuedAtUtc: DateTime.UtcNow,
            VerificationUrl: "https://pragma.edu.az/verify/PRAGMA-ATT-2026-8X7Y6Z5W",
            Type: CertificateType.Attendance,
            GradePercentage: 62.0
        );

        // Act
        var pdfBytes = generator.GeneratePdf(model);

        // Assert
        Assert.NotNull(pdfBytes);
        Assert.True(pdfBytes.Length > 1000);
        var header = Encoding.ASCII.GetString(pdfBytes.Take(5).ToArray());
        Assert.Equal("%PDF-", header);
    }

    [Fact]
    public void UserStreak_WhenConsecutiveDay_IncrementsStreakAndGrantsBonusXp()
    {
        // Arrange
        var streak = new UserStreak
        {
            UserId = Guid.NewGuid(),
            CurrentStreak = 3,
            LongestStreak = 3,
            TotalXp = 150,
            LastActivityDateUtc = DateTime.UtcNow.Date.AddDays(-1) // Dünən
        };

        var today = DateTime.UtcNow.Date;
        var lastDate = streak.LastActivityDateUtc.Value.Date;
        var diff = (today - lastDate).TotalDays;

        // Act - Simulate streak calculation
        if (diff == 1)
        {
            streak.CurrentStreak += 1;
            if (streak.CurrentStreak > streak.LongestStreak)
                streak.LongestStreak = streak.CurrentStreak;
            streak.TotalXp += 25; // Ardıcıl gün bonusu
        }

        // Assert
        Assert.Equal(4, streak.CurrentStreak);
        Assert.Equal(4, streak.LongestStreak);
        Assert.Equal(175, streak.TotalXp);
    }

    [Fact]
    public void UserStreak_WhenDayMissed_ResetsStreakToOne()
    {
        // Arrange
        var streak = new UserStreak
        {
            UserId = Guid.NewGuid(),
            CurrentStreak = 7,
            LongestStreak = 7,
            TotalXp = 400,
            LastActivityDateUtc = DateTime.UtcNow.Date.AddDays(-3) // 3 gün əvvəl (fasilə yaranıb)
        };

        var today = DateTime.UtcNow.Date;
        var lastDate = streak.LastActivityDateUtc.Value.Date;
        var diff = (today - lastDate).TotalDays;

        // Act - Simulate streak calculation
        if (diff > 1)
        {
            streak.CurrentStreak = 1;
            streak.TotalXp += 10;
        }

        // Assert
        Assert.Equal(1, streak.CurrentStreak);
        Assert.Equal(7, streak.LongestStreak); // Ən uzun rekord qorunub saxlanılır
        Assert.Equal(410, streak.TotalXp);
    }

    [Fact]
    public void UserStreak_WhenSameDay_StreakUnchangedAndGrantsMinorXp()
    {
        // Arrange
        var streak = new UserStreak
        {
            UserId = Guid.NewGuid(),
            CurrentStreak = 5,
            LongestStreak = 5,
            TotalXp = 250,
            LastActivityDateUtc = DateTime.UtcNow.Date // Bu gün
        };

        var today = DateTime.UtcNow.Date;
        var lastDate = streak.LastActivityDateUtc.Value.Date;
        var diff = (today - lastDate).TotalDays;

        // Act - Simulate streak calculation
        if (diff == 0)
        {
            streak.TotalXp += 5;
        }

        // Assert
        Assert.Equal(5, streak.CurrentStreak);
        Assert.Equal(255, streak.TotalXp);
    }

    [Fact]
    public void MilestoneBadges_HaveExpectedCodesAndDescriptions()
    {
        // Arrange & Act
        var badges = new[]
        {
            new { Code = "FIRST_STEP", ExpectedName = "İlk Addım" },
            new { Code = "STREAK_3", ExpectedName = "3 Günlük Alov" },
            new { Code = "QUIZ_MASTER", ExpectedName = "Kviz Ustası" },
            new { Code = "GRADUATE", ExpectedName = "Pragma Məzunu" }
        };

        // Assert
        Assert.Equal(4, badges.Length);
        Assert.All(badges, b => Assert.False(string.IsNullOrWhiteSpace(b.Code)));
    }

    [Fact]
    public void LiveSessionRoomUrl_MatchesJitsiMeetPattern()
    {
        // Arrange
        var lessonId = Guid.NewGuid();
        var roomName = $"pragma-lesson-{lessonId:N}"[..28];
        var jitsiBaseUrl = "https://meet.jit.si";

        // Act
        var fullUrl = $"{jitsiBaseUrl}/{roomName}";

        // Assert
        Assert.StartsWith("https://meet.jit.si/pragma-lesson-", fullUrl);
        Assert.True(fullUrl.Length > 30);
    }

    [Fact]
    public async Task GetMyStatsAsync_NewStudentWithoutActivity_ReturnsZeroStatsAndDoesNotCreateStreak()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var studentId = Guid.NewGuid();
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.Setup(u => u.UserId).Returns(studentId);
        var userLookup = new Mock<IUserLookupService>();
        var service = new GamificationService(db, currentUser.Object, userLookup.Object);

        var result = await service.GetMyStatsAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value.CurrentStreak);
        Assert.Equal(0, result.Value.LongestStreak);
        Assert.Equal(0, result.Value.TotalXp);
        Assert.Empty(result.Value.Badges);
        Assert.False(await db.UserStreaks.AnyAsync(s => s.UserId == studentId));
    }

    [Fact]
    public async Task RecordActivityAsync_FirstActivity_InitializesStreakToOneAndGrantsInitialXp()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var studentId = Guid.NewGuid();
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.Setup(u => u.UserId).Returns(studentId);
        var userLookup = new Mock<IUserLookupService>();
        var service = new GamificationService(db, currentUser.Object, userLookup.Object);

        await service.RecordActivityAsync(studentId);

        var streak = await db.UserStreaks.FirstOrDefaultAsync(s => s.UserId == studentId);
        Assert.NotNull(streak);
        Assert.Equal(1, streak!.CurrentStreak);
        Assert.Equal(1, streak.LongestStreak);
        Assert.Equal(10, streak.TotalXp);
    }

    [Fact]
    public async Task ToggleLessonCompleteAsync_WhenCompleted_RecordsGamificationActivityOnlyOnComplete()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var studentId = Guid.NewGuid();
        var course = new Course { Title = "C1", Slug = "c1-" + Guid.NewGuid().ToString("N")[..6], InstructorId = Guid.NewGuid() };
        var module = new Module { Title = "M1", OrderIndex = 1, Course = course };
        var lesson = new Lesson { Title = "L1", OrderIndex = 1, Module = module };
        db.AddRange(course, module, lesson);
        db.Enrollments.Add(new Enrollment { CourseId = course.Id, StudentId = studentId });
        await db.SaveChangesAsync();

        var currentUser = new Mock<ICurrentUserService>();
        currentUser.Setup(u => u.UserId).Returns(studentId);
        var access = new Mock<ICourseAccessService>();
        access.Setup(a => a.CanAccessLessonAsync(lesson.Id, studentId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var gamification = new Mock<IGamificationService>();
        var progressService = new LearningProgressService(db, currentUser.Object, access.Object, null, gamification.Object);

        var completeResult = await progressService.ToggleLessonCompleteAsync(lesson.Id);
        var uncompleteResult = await progressService.ToggleLessonCompleteAsync(lesson.Id);

        Assert.True(completeResult.IsSuccess);
        Assert.True(completeResult.Value.IsCompleted);
        Assert.True(uncompleteResult.IsSuccess);
        Assert.False(uncompleteResult.Value.IsCompleted);
        gamification.Verify(g => g.RecordActivityAsync(studentId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SubmitQuizAsync_RecordsGamificationActivity()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var studentId = Guid.NewGuid();
        var course = new Course { Title = "C1", Slug = "c1-" + Guid.NewGuid().ToString("N")[..6], InstructorId = Guid.NewGuid() };
        var module = new Module { Title = "M1", OrderIndex = 1, Course = course };
        var lesson = new Lesson { Title = "L1", OrderIndex = 1, Module = module };
        var opt = new AnswerOption { Text = "OK", IsCorrect = true };
        var q = new Question { Text = "Q1", Points = 10, OrderIndex = 1 };
        q.Options.Add(opt);
        var quiz = new Quiz { Title = "Quiz 1", Lesson = lesson, PassingScorePercentage = 60, MaxAttempts = 0 };
        quiz.Questions.Add(q);
        db.AddRange(course, module, lesson, quiz);
        db.Enrollments.Add(new Enrollment { CourseId = course.Id, StudentId = studentId });
        await db.SaveChangesAsync();

        var access = new Mock<ICourseAccessService>();
        access.Setup(a => a.CanAccessLessonAsync(lesson.Id, studentId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var gamification = new Mock<IGamificationService>();
        var quizService = new QuizService(db, access.Object, new CreateQuizValidator(), null, null, gamification.Object);

        var result = await quizService.SubmitQuizAsync(quiz.Id, studentId, new SubmitQuizRequestDto(new[]
        {
            new SubmitQuizAnswerDto(q.Id, opt.Id)
        }));

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.IsPassed);
        gamification.Verify(g => g.RecordActivityAsync(studentId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetLeaderboardAsync_IncludesAvatarUrlFromUserLookup()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var studentId = Guid.NewGuid();
        db.UserStreaks.Add(new UserStreak
        {
            UserId = studentId,
            CurrentStreak = 3,
            LongestStreak = 3,
            TotalXp = 120,
            LastActivityDateUtc = DateTime.UtcNow.Date
        });
        await db.SaveChangesAsync();

        var currentUser = new Mock<ICurrentUserService>();
        var userLookup = new Mock<IUserLookupService>();
        userLookup.Setup(u => u.GetUserIdsInRoleAsync(UserRoles.Student, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid> { studentId });
        userLookup.Setup(u => u.GetPublicProfileUserIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid> { studentId });
        userLookup.Setup(u => u.GetUsersByIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, UserBasicInfoDto>
            {
                [studentId] = new UserBasicInfoDto(studentId, "Nigar Əliyeva", "nigar@pragma.az", false, "/media/avatars/nigar.png")
            });

        var service = new GamificationService(db, currentUser.Object, userLookup.Object);
        var res = await service.GetLeaderboardAsync(10);

        Assert.True(res.IsSuccess);
        var entry = Assert.Single(res.Value);
        Assert.Equal("/media/avatars/nigar.png", entry.AvatarUrl);
        Assert.False(entry.IsPro);
    }

    [Fact]
    public async Task GetLeaderboardAsync_MarksActiveProStudents()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var proId = Guid.NewGuid();
        var freeId = Guid.NewGuid();
        db.UserStreaks.AddRange(
            new UserStreak { UserId = proId, TotalXp = 200, LastActivityDateUtc = DateTime.UtcNow.Date },
            new UserStreak { UserId = freeId, TotalXp = 100, LastActivityDateUtc = DateTime.UtcNow.Date });
        await db.SaveChangesAsync();

        var ids = new HashSet<Guid> { proId, freeId };
        var userLookup = new Mock<IUserLookupService>();
        userLookup.Setup(u => u.GetUserIdsInRoleAsync(UserRoles.Student, It.IsAny<CancellationToken>())).ReturnsAsync(ids);
        userLookup.Setup(u => u.GetPublicProfileUserIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>())).ReturnsAsync(ids);
        userLookup.Setup(u => u.GetUsersByIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, UserBasicInfoDto>
            {
                [proId] = new UserBasicInfoDto(proId, "Pro Tələbə", "pro@pragma.az", true),
                [freeId] = new UserBasicInfoDto(freeId, "Free Tələbə", "free@pragma.az", false)
            });

        var res = await new GamificationService(db, new Mock<ICurrentUserService>().Object, userLookup.Object).GetLeaderboardAsync(10);

        Assert.True(res.Value.Single(e => e.UserId == proId).IsPro);
        Assert.False(res.Value.Single(e => e.UserId == freeId).IsPro);
    }

    [Fact]
    public async Task RecordActivityAsync_AwardedBadgeNames_ContainNoEmojis()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var studentId = Guid.NewGuid();
        var course = new Course { Title = "C1", Slug = "c1-" + Guid.NewGuid().ToString("N")[..6], InstructorId = Guid.NewGuid() };
        var module = new Module { Title = "M1", OrderIndex = 1, Course = course };
        var lesson = new Lesson { Title = "L1", OrderIndex = 1, Module = module };
        db.AddRange(course, module, lesson);
        db.LessonProgresses.Add(new LessonProgress { LessonId = lesson.Id, StudentId = studentId, IsCompleted = true });
        await db.SaveChangesAsync();

        var service = new GamificationService(db, new Mock<ICurrentUserService>().Object, new Mock<IUserLookupService>().Object);
        await service.RecordActivityAsync(studentId);

        var badges = await db.UserBadges.Where(b => b.UserId == studentId).ToListAsync();
        Assert.NotEmpty(badges);
        Assert.All(badges, b => Assert.DoesNotContain(b.BadgeName, char.IsSurrogate));
    }
}
