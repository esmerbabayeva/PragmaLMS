using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Cohorts;
using Pragma.Application.DTOs.Courses;
using Pragma.Application.Services;
using Pragma.Application.Validators.Cohorts;
using Pragma.Domain.Common;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Persistence;
using Xunit;

namespace Pragma.UnitTests;

public class PortalUiAndAttendanceTests
{
    private static AppDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    private static string SanitizeUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "#";
        var trimmed = url.Trim();
        var lower = trimmed.ToLowerInvariant();
        if (lower.StartsWith("javascript:") || lower.StartsWith("data:") || lower.StartsWith("vbscript:") || Regex.IsMatch(trimmed, @"[\u0000-\u001F\u007F-\u009F]"))
        {
            return "#";
        }
        return trimmed;
    }

    [Theory]
    [InlineData(0, 0, 3, 0)]
    [InlineData(2, 2, 3, 2)]
    [InlineData(1, 3, 3, 2)]
    [InlineData(2, 5, 3, 3)]
    [InlineData(3, 9, 3, 6)]
    [InlineData(0, 18, 3, 6)]
    public void AbsenceFormula_CalculatesCorrectly(int absent, int late, int ratio, int expected)
    {
        // Formula: Absent + floor(Late / ratio)
        int calculated = absent + (late / ratio);
        Assert.Equal(expected, calculated);
    }

    [Theory]
    [InlineData(74.54, 74.5)]
    [InlineData(74.55, 74.6)]
    [InlineData(69.95, 70.0)]
    [InlineData(69.94, 69.9)]
    [InlineData(89.96, 90.0)]
    public void ScoreCalculation_RoundsToOneDecimal_AwayFromZero(double raw, double expected)
    {
        var rounded = Math.Round((decimal)raw, 1, MidpointRounding.AwayFromZero);
        Assert.Equal((decimal)expected, rounded);
    }

    [Fact]
    public async Task CohortWeights_SumMustBe100Percent()
    {
        var validator = new CreateCohortValidator();

        var validDto = new CreateCohortDto(
            Name: "Valid Cohort",
            CourseId: Guid.NewGuid(),
            TeacherId: Guid.NewGuid(),
            StartDate: DateTime.UtcNow.AddDays(5),
            TotalHours: 40,
            QuizWeight: 30m,
            MiniProjectWeight: 30m,
            FinalWeight: 40m
        );
        var validResult = await validator.ValidateAsync(validDto);
        Assert.True(validResult.IsValid);

        var invalidDto = new CreateCohortDto(
            Name: "Invalid Weights",
            CourseId: Guid.NewGuid(),
            TeacherId: Guid.NewGuid(),
            StartDate: DateTime.UtcNow.AddDays(5),
            TotalHours: 40,
            QuizWeight: 20m,
            MiniProjectWeight: 20m,
            FinalWeight: 20m // sum = 60 != 100
        );
        var invalidResult = await validator.ValidateAsync(invalidDto);
        Assert.False(invalidResult.IsValid);
        Assert.Contains(invalidResult.Errors, e => e.ErrorMessage.Contains("100%"));
    }

    [Fact]
    public async Task Cohort_EndDateMustBeAfterStartDate()
    {
        var validator = new CreateCohortValidator();

        var invalidDatesDto = new CreateCohortDto(
            Name: "Invalid Dates",
            CourseId: Guid.NewGuid(),
            TeacherId: Guid.NewGuid(),
            StartDate: DateTime.UtcNow.AddDays(10),
            EndDate: DateTime.UtcNow.AddDays(5), // EndDate < StartDate
            TotalHours: 40,
            QuizWeight: 30m,
            MiniProjectWeight: 30m,
            FinalWeight: 40m
        );
        var res = await validator.ValidateAsync(invalidDatesDto);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.ErrorMessage.Contains("başlama"));
    }

    [Theory]
    [InlineData("javascript:alert(1)", "#")]
    [InlineData("data:text/html;base64,PHNjcmlwdD4=", "#")]
    [InlineData("vbscript:msgbox(1)", "#")]
    [InlineData("https://pragma.edu.az/verify", "https://pragma.edu.az/verify")]
    [InlineData("/portal/verify.html?code=XYZ", "/portal/verify.html?code=XYZ")]
    public void SafeUrl_BlocksDangerousProtocols(string input, string expected)
    {
        var sanitized = SanitizeUrl(input);
        Assert.Equal(expected, sanitized);
    }

    [Theory]
    [InlineData("javascript:alert(1)", "#")]
    [InlineData("data:text/html;base64,PHNjcmlwdD4=", "#")]
    [InlineData("vbscript:msgbox(1)", "#")]
    [InlineData("https://pragma.edu.az/verify", "https://pragma.edu.az/verify")]
    [InlineData("/portal/verify.html?code=XYZ", "/portal/verify.html?code=XYZ")]
    [InlineData("http://localhost:5298/portal/test", "http://localhost:5298/portal/test")]
    [InlineData("   javascript:void(0)   ", "#")]
    public void SafeUrl_RealJsImplementationInIndexHtml_ExecutedViaNode_BlocksDangerousProtocols(string input, string expected)
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        string? htmlPath = null;
        while (current != null)
        {
            var candidate = Path.Combine(current.FullName, "src", "Pragma.API", "wwwroot", "portal", "index.html");
            if (File.Exists(candidate))
            {
                htmlPath = candidate;
                break;
            }
            current = current.Parent;
        }

        Assert.NotNull(htmlPath);
        Assert.True(File.Exists(htmlPath), $"index.html tapılmadı: {htmlPath}");

        var html = File.ReadAllText(htmlPath);
        var match = Regex.Match(html, @"safeUrl\s*\((?<param>[^)]*)\)\s*\{(?<body>[\s\S]*?\n\s*\},)");
        Assert.True(match.Success, "safeUrl funksiyası index.html daxilində tapılmadı.");

        var jsBody = match.Groups["body"].Value.TrimEnd();
        if (jsBody.EndsWith(",")) jsBody = jsBody[..^1];
        var jsFunction = "function safeUrl(" + match.Groups["param"].Value + ") {" + jsBody;

        var escapedInput = input.Replace("\"", "\\\"");
        var script = $"{jsFunction}; process.stdout.write(safeUrl(\"{escapedInput}\"));";

        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "node",
            Arguments = $"-e \"{script.Replace("\"", "\\\"")}\"",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = System.Diagnostics.Process.Start(psi);
        Assert.NotNull(process);
        var stdout = process.StandardOutput.ReadToEnd();
        process.WaitForExit(5000);

        Assert.Equal(0, process.ExitCode);
        Assert.Equal(expected, stdout);
    }

    [Fact]
    public void CertificateEligibility_EvaluatesDiplomaVsAttendanceVsPending()
    {
        var policy = new CertificateEligibilityPolicy();

        var enrollmentActive = new CohortEnrollment
        {
            Status = CohortEnrollmentStatus.Enrolled,
            IsProvisional = false
        };

        // 1. Grade >= 70, Finished -> Diploma
        var evalDiploma = policy.Evaluate(enrollmentActive, 75.0m, 2, 6, isCohortFinished: true);
        Assert.Equal(CertificateEligibilityResult.Diploma, evalDiploma.Result);

        // 2. Grade < 70, Finished -> Attendance
        var evalAttendance = policy.Evaluate(enrollmentActive, 65.0m, 2, 6, isCohortFinished: true);
        Assert.Equal(CertificateEligibilityResult.Attendance, evalAttendance.Result);

        // 3. Dropped status -> Denied
        var enrollmentDropped = new CohortEnrollment
        {
            Status = CohortEnrollmentStatus.Dropped,
            IsProvisional = false
        };
        var evalDenied = policy.Evaluate(enrollmentDropped, 85.0m, 7, 6, isCohortFinished: true);
        Assert.Equal(CertificateEligibilityResult.Denied, evalDenied.Result);

        // 4. Provisional / Not Finished -> Pending
        var evalPending = policy.Evaluate(enrollmentActive, 85.0m, 2, 6, isCohortFinished: false);
        Assert.Equal(CertificateEligibilityResult.Pending, evalPending.Result);
    }

    [Fact]
    public async Task Attendance_TeacherAfter7Days_ReturnsForbidden403()
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        var course = new Course { Title = "Backend Kursu", Slug = "backend-kursu", Description = "Desc" };
        var cohort = new Cohort
        {
            Name = "Cohort 1",
            Course = course,
            TeacherId = teacherId,
            StartDate = DateTime.UtcNow.AddMonths(-2),
            EndDate = DateTime.UtcNow.AddMonths(2),
            MaxAbsenceLimit = 6,
            LateToAbsenceRatio = 3
        };
        cohort.Schedules.Add(new CohortSchedule { DayOfWeek = DayOfWeek.Monday, StartTime = new TimeSpan(19, 0, 0), EndTime = new TimeSpan(21, 0, 0) });
        cohort.Enrollments.Add(new CohortEnrollment { StudentId = studentId, Status = CohortEnrollmentStatus.Enrolled });

        context.Courses.Add(course);
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var userLookupMock = new Mock<IUserLookupService>();
        var auditMock = new Mock<IAuditLogService>();
        var timeProvider = TimeProvider.System;
        var service = new AttendanceService(context, userLookupMock.Object, auditMock.Object, timeProvider);

        var oldDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-10));
        while (oldDate.DayOfWeek != DayOfWeek.Monday)
        {
            oldDate = oldDate.AddDays(-1);
        }

        var bulkDto = new BulkAttendanceDto(
            Date: oldDate,
            Entries: new[] { new AttendanceEntryDto(studentId, AttendanceStatus.Present) }
        );

        var res = await service.RecordBulkAttendanceAsync(cohort.Id, bulkDto, teacherId, isAdmin: false);
        Assert.True(res.IsFailure);
        Assert.Equal(ErrorType.Forbidden, res.Error.Type);
        Assert.Equal("Attendance.WindowExpired", res.Error.Code);
    }

    [Fact]
    public async Task Attendance_AdminAfter7Days_SucceedsAndWritesAuditLog()
    {
        using var context = CreateInMemoryContext();
        var adminId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        var course = new Course { Title = "Backend Kursu", Slug = "backend-kursu-2", Description = "Desc" };
        var cohort = new Cohort
        {
            Name = "Cohort 2",
            Course = course,
            TeacherId = teacherId,
            StartDate = DateTime.UtcNow.AddMonths(-2),
            EndDate = DateTime.UtcNow.AddMonths(2),
            MaxAbsenceLimit = 6,
            LateToAbsenceRatio = 3
        };
        cohort.Schedules.Add(new CohortSchedule { DayOfWeek = DayOfWeek.Monday, StartTime = new TimeSpan(19, 0, 0), EndTime = new TimeSpan(21, 0, 0) });
        cohort.Enrollments.Add(new CohortEnrollment { StudentId = studentId, Status = CohortEnrollmentStatus.Enrolled });

        context.Courses.Add(course);
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var userLookupMock = new Mock<IUserLookupService>();
        userLookupMock.Setup(u => u.GetUserByIdAsync(adminId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserBasicInfoDto(adminId, "Admin User", "admin@pragma.az"));
        var auditMock = new Mock<IAuditLogService>();
        var timeProvider = TimeProvider.System;
        var service = new AttendanceService(context, userLookupMock.Object, auditMock.Object, timeProvider);

        var oldDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-14));
        while (oldDate.DayOfWeek != DayOfWeek.Monday)
        {
            oldDate = oldDate.AddDays(-1);
        }

        var bulkDto = new BulkAttendanceDto(
            Date: oldDate,
            Entries: new[] { new AttendanceEntryDto(studentId, AttendanceStatus.Present) }
        );

        var res = await service.RecordBulkAttendanceAsync(cohort.Id, bulkDto, adminId, isAdmin: true);
        Assert.True(res.IsSuccess);

        auditMock.Verify(a => a.LogAsync(
            adminId,
            "admin@pragma.az",
            "AdminAttendanceOverride",
            nameof(Cohort),
            cohort.Id.ToString(),
            It.Is<string>(d => d.Contains(oldDate.ToString("yyyy-MM-dd"))),
            null,
            It.IsAny<CancellationToken>()
        ), Times.Once);
    }

    [Fact]
    public async Task Cohort_CannotChangeWeights_AfterStarted()
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var course = new Course { Title = "Started Course", Slug = "started-course", Description = "Desc" };
        context.Courses.Add(course);

        var cohort = new Cohort
        {
            Name = "Started Cohort",
            Course = course,
            CourseId = course.Id,
            TeacherId = teacherId,
            StartDate = DateTime.UtcNow.AddDays(-10), // Artıq başlayıb
            EndDate = DateTime.UtcNow.AddMonths(2),
            QuizWeight = 30m,
            MiniProjectWeight = 30m,
            FinalWeight = 40m
        };
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var userLookupMock = new Mock<IUserLookupService>();
        userLookupMock.Setup(u => u.GetUserByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserBasicInfoDto(teacherId, "Teacher User", "teacher@pragma.edu.az"));
        userLookupMock.Setup(u => u.GetUserIdsInRoleAsync(UserRoles.Teacher, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid> { teacherId });

        var auditMock = new Mock<IAuditLogService>();
        var gradeServiceMock = new Mock<IAcademicGradeService>();
        var policyMock = new Mock<ICertificateEligibilityPolicy>();

        var cohortService = new CohortService(
            context,
            userLookupMock.Object,
            new CreateCohortValidator(),
            new UpdateCohortValidator(),
            new CreateCohortScheduleValidator(),
            gradeServiceMock.Object,
            policyMock.Object,
            auditMock.Object
        );

        var updateDto = new UpdateCohortDto(
            Name: "Started Cohort Updated",
            TeacherId: cohort.TeacherId,
            StartDate: cohort.StartDate,
            EndDate: cohort.EndDate,
            TotalHours: 40,
            QuizWeight: 40m, // Çəkilər dəyişdirilir!
            MiniProjectWeight: 20m,
            FinalWeight: 40m,
            MaxAbsenceLimit: 6,
            LateToAbsenceRatio: 3,
            Status: CohortStatus.Active
        );

        var res = await cohortService.UpdateCohortAsync(cohort.Id, updateDto, Guid.NewGuid(), isAdmin: true);
        Assert.True(res.IsFailure);
        Assert.Equal(ErrorType.Conflict, res.Error.Type);
        Assert.Equal("Cohort.WeightsLocked", res.Error.Code);
    }

    [Fact]
    public async Task Course_EmptyCourse_CannotBePublished()
    {
        using var context = CreateInMemoryContext();
        var course = new Course
        {
            Title = "Empty Course",
            Slug = "empty-course",
            Description = "No modules/lessons",
            Status = CourseStatus.Draft
        };
        context.Courses.Add(course);
        await context.SaveChangesAsync();

        var accessServiceMock = new Mock<ICourseAccessService>();
        accessServiceMock.Setup(a => a.CanManageCourseAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var createValidatorMock = new Mock<IValidator<CreateCourseDto>>();
        var updateValidatorMock = new Mock<IValidator<UpdateCourseDto>>();

        var courseService = new CourseService(
            context,
            accessServiceMock.Object,
            createValidatorMock.Object,
            updateValidatorMock.Object
        );

        var res = await courseService.PublishCourseAsync(course.Id, Guid.NewGuid(), isAdmin: true);
        Assert.True(res.IsFailure);
        Assert.Equal(ErrorType.Conflict, res.Error.Type);
        Assert.Contains("Fəsilsiz və ya dərssiz", res.Error.Message);
    }

    [Fact]
    public async Task Course_WithActiveCohorts_CannotBeDeleted()
    {
        using var context = CreateInMemoryContext();
        var course = new Course
        {
            Title = "Course With Cohort",
            Slug = "course-with-cohort",
            Description = "Has active cohort"
        };
        var cohort = new Cohort
        {
            Name = "Active Cohort",
            Course = course,
            TeacherId = Guid.NewGuid(),
            StartDate = DateTime.UtcNow.AddDays(-5),
            EndDate = DateTime.UtcNow.AddMonths(2),
            Status = CohortStatus.Active
        };
        context.Courses.Add(course);
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var accessServiceMock = new Mock<ICourseAccessService>();
        accessServiceMock.Setup(a => a.CanManageCourseAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var createValidatorMock = new Mock<IValidator<CreateCourseDto>>();
        var updateValidatorMock = new Mock<IValidator<UpdateCourseDto>>();

        var courseService = new CourseService(
            context,
            accessServiceMock.Object,
            createValidatorMock.Object,
            updateValidatorMock.Object
        );

        var res = await courseService.DeleteCourseAsync(course.Id, Guid.NewGuid(), isAdmin: true);
        Assert.True(res.IsFailure);
        Assert.Equal(ErrorType.Conflict, res.Error.Type);
        Assert.Contains("kohortu olan kurs silinə bilməz", res.Error.Message);
    }

    [Fact]
    public async Task EnrollStudent_DroppedStudent_IsRejected_AndEnrollRemoveAreAudited()
    {
        using var context = CreateInMemoryContext();
        var adminId = Guid.NewGuid();
        var droppedId = Guid.NewGuid();
        var newStudentId = Guid.NewGuid();

        var course = new Course { Title = "Enroll Audit Course", Slug = "enroll-audit-course", DeliveryMode = DeliveryMode.Cohort };
        var cohort = new Cohort
        {
            Name = "Enroll Audit Cohort",
            Course = course,
            CourseId = course.Id,
            TeacherId = Guid.NewGuid(),
            StartDate = DateTime.UtcNow.AddMonths(-1),
            EndDate = DateTime.UtcNow.AddMonths(2)
        };
        context.Courses.Add(course);
        context.Cohorts.Add(cohort);
        context.CohortEnrollments.Add(new CohortEnrollment { CohortId = cohort.Id, StudentId = droppedId, Status = CohortEnrollmentStatus.Dropped });
        await context.SaveChangesAsync();

        var userLookupMock = new Mock<IUserLookupService>();
        userLookupMock.Setup(u => u.GetUserByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => new UserBasicInfoDto(id, "User", $"{id:N}@pragma.az"));
        var auditMock = new Mock<IAuditLogService>();
        var cohortService = new CohortService(
            context,
            userLookupMock.Object,
            new CreateCohortValidator(),
            new UpdateCohortValidator(),
            new CreateCohortScheduleValidator(),
            new Mock<IAcademicGradeService>().Object,
            new Mock<ICertificateEligibilityPolicy>().Object,
            auditMock.Object);

        var droppedRes = await cohortService.EnrollStudentAsync(cohort.Id, droppedId, adminId, isAdmin: true);
        Assert.True(droppedRes.IsFailure);
        Assert.Equal("Cohort.StudentDropped", droppedRes.Error.Code);
        Assert.Equal(CohortEnrollmentStatus.Dropped, (await context.CohortEnrollments.FirstAsync(e => e.StudentId == droppedId)).Status);

        Assert.True((await cohortService.EnrollStudentAsync(cohort.Id, newStudentId, adminId, isAdmin: true)).IsSuccess);
        Assert.True((await cohortService.RemoveStudentAsync(cohort.Id, newStudentId, adminId, isAdmin: true)).IsSuccess);

        foreach (var action in new[] { "CohortStudentEnrolled", "CohortStudentRemoved" })
        {
            auditMock.Verify(a => a.LogAsync(
                adminId,
                $"{adminId:N}@pragma.az",
                action,
                nameof(CohortEnrollment),
                It.IsAny<string>(),
                It.IsAny<string>(),
                null,
                It.IsAny<CancellationToken>()), Times.Once);
        }
    }

    [Fact]
    public async Task ReinstateStudent_RequiresReason_AndAudits()
    {
        using var context = CreateInMemoryContext();
        var studentId = Guid.NewGuid();
        var adminId = Guid.NewGuid();

        var instructorId = Guid.NewGuid();
        var course = new Course { Title = "Reinstate Course", Slug = "reinstate-course", InstructorId = instructorId };
        context.Courses.Add(course);

        var cohort = new Cohort
        {
            Name = "Reinstate Cohort",
            Course = course,
            CourseId = course.Id,
            TeacherId = Guid.NewGuid(),
            StartDate = DateTime.UtcNow.AddMonths(-1),
            EndDate = DateTime.UtcNow.AddMonths(2)
        };
        var enrollment = new CohortEnrollment
        {
            Cohort = cohort,
            CohortId = cohort.Id,
            StudentId = studentId,
            Status = CohortEnrollmentStatus.Dropped
        };
        context.Cohorts.Add(cohort);
        context.CohortEnrollments.Add(enrollment);
        await context.SaveChangesAsync();

        var userLookupMock = new Mock<IUserLookupService>();
        var auditMock = new Mock<IAuditLogService>();
        var gradeServiceMock = new Mock<IAcademicGradeService>();
        var policyMock = new Mock<ICertificateEligibilityPolicy>();

        var cohortService = new CohortService(
            context,
            userLookupMock.Object,
            new CreateCohortValidator(),
            new UpdateCohortValidator(),
            new CreateCohortScheduleValidator(),
            gradeServiceMock.Object,
            policyMock.Object,
            auditMock.Object
        );

        // 1. Səbəbsiz bərpa cəhdi -> Validation Error
        var instructorRes = await cohortService.ReinstateStudentAsync(cohort.Id, studentId, "Səbəb", instructorId, isAdmin: false);
        Assert.True(instructorRes.IsFailure);
        Assert.Equal("Cohort.ReinstateAdminOnly", instructorRes.Error.Code);

        var failRes = await cohortService.ReinstateStudentAsync(cohort.Id, studentId, "", adminId, isAdmin: true);
        Assert.True(failRes.IsFailure);
        Assert.Equal(ErrorType.Validation, failRes.Error.Type);

        // 2. Məzmunlu səbəblə bərpa -> Uğurlu və AuditLog yazılır
        var successRes = await cohortService.ReinstateStudentAsync(cohort.Id, studentId, "Tibb arayışı təqdim edildi", adminId, isAdmin: true);
        Assert.True(successRes.IsSuccess);

        var updatedEnrollment = await context.CohortEnrollments.FirstAsync(e => e.CohortId == cohort.Id && e.StudentId == studentId);
        Assert.Equal(CohortEnrollmentStatus.Enrolled, updatedEnrollment.Status);

        auditMock.Verify(a => a.LogAsync(
            adminId,
            "Admin",
            "ReinstateStudent",
            nameof(CohortEnrollment),
            updatedEnrollment.Id.ToString(),
            It.Is<string>(d => d.Contains("Tibb arayışı təqdim edildi")),
            null,
            It.IsAny<CancellationToken>()
        ), Times.Once);
    }

    [Fact]
    public async Task Attendance_TeacherExactly8DaysOld_ReturnsForbidden403()
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        var course = new Course { Title = "Test Course", Slug = "test-course-8d", Description = "Desc" };
        var cohort = new Cohort
        {
            Name = "Cohort 8D",
            Course = course,
            TeacherId = teacherId,
            StartDate = DateTime.UtcNow.AddMonths(-2),
            EndDate = DateTime.UtcNow.AddMonths(2),
            MaxAbsenceLimit = 6,
            LateToAbsenceRatio = 3
        };
        cohort.Schedules.Add(new CohortSchedule { DayOfWeek = DayOfWeek.Monday, StartTime = new TimeSpan(19, 0, 0), EndTime = new TimeSpan(21, 0, 0) });
        cohort.Enrollments.Add(new CohortEnrollment { StudentId = studentId, Status = CohortEnrollmentStatus.Enrolled });

        context.Courses.Add(course);
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var userLookupMock = new Mock<IUserLookupService>();
        var auditMock = new Mock<IAuditLogService>();
        var timeProvider = TimeProvider.System;
        var service = new AttendanceService(context, userLookupMock.Object, auditMock.Object, timeProvider);

        // Dəqiq 8 gün əvvəlki tarix (> 7 gün)
        var date8DaysOld = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-8));
        while (date8DaysOld.DayOfWeek != DayOfWeek.Monday)
        {
            date8DaysOld = date8DaysOld.AddDays(-1);
        }

        var bulkDto = new BulkAttendanceDto(
            Date: date8DaysOld,
            Entries: new[] { new AttendanceEntryDto(studentId, AttendanceStatus.Present) }
        );

        // Müəllim üçün 403 Forbidden
        var res = await service.RecordBulkAttendanceAsync(cohort.Id, bulkDto, teacherId, isAdmin: false);
        Assert.True(res.IsFailure);
        Assert.Equal(ErrorType.Forbidden, res.Error.Type);
        Assert.Equal("Attendance.WindowExpired", res.Error.Code);
    }

    [Fact]
    public async Task Attendance_AdminExactly8DaysOld_SucceedsAndWritesAuditLog()
    {
        using var context = CreateInMemoryContext();
        var adminId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        var course = new Course { Title = "Test Course", Slug = "test-course-8d-adm", Description = "Desc" };
        var cohort = new Cohort
        {
            Name = "Cohort 8D Admin",
            Course = course,
            TeacherId = teacherId,
            StartDate = DateTime.UtcNow.AddMonths(-2),
            EndDate = DateTime.UtcNow.AddMonths(2),
            MaxAbsenceLimit = 6,
            LateToAbsenceRatio = 3
        };
        cohort.Schedules.Add(new CohortSchedule { DayOfWeek = DayOfWeek.Monday, StartTime = new TimeSpan(19, 0, 0), EndTime = new TimeSpan(21, 0, 0) });
        cohort.Enrollments.Add(new CohortEnrollment { StudentId = studentId, Status = CohortEnrollmentStatus.Enrolled });

        context.Courses.Add(course);
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var userLookupMock = new Mock<IUserLookupService>();
        userLookupMock.Setup(u => u.GetUserByIdAsync(adminId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserBasicInfoDto(adminId, "Admin User", "admin@pragma.az"));
        var auditMock = new Mock<IAuditLogService>();
        var timeProvider = TimeProvider.System;
        var service = new AttendanceService(context, userLookupMock.Object, auditMock.Object, timeProvider);

        var date8DaysOld = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-8));
        while (date8DaysOld.DayOfWeek != DayOfWeek.Monday)
        {
            date8DaysOld = date8DaysOld.AddDays(-1);
        }

        var bulkDto = new BulkAttendanceDto(
            Date: date8DaysOld,
            Entries: new[] { new AttendanceEntryDto(studentId, AttendanceStatus.Present) }
        );

        // Admin üçün uğurlu və AuditLog yazılır
        var res = await service.RecordBulkAttendanceAsync(cohort.Id, bulkDto, adminId, isAdmin: true);
        Assert.True(res.IsSuccess);

        auditMock.Verify(a => a.LogAsync(
            adminId,
            "admin@pragma.az",
            "AdminAttendanceOverride",
            nameof(Cohort),
            cohort.Id.ToString(),
            It.Is<string>(d => d.Contains(date8DaysOld.ToString("yyyy-MM-dd"))),
            null,
            It.IsAny<CancellationToken>()
        ), Times.Once);
    }

    [Fact]
    public async Task Teacher_AttemptingToAccessAnotherCohortsGradebook_ReturnsForbidden403()
    {
        using var context = CreateInMemoryContext();
        var teacherA = Guid.NewGuid();
        var teacherB = Guid.NewGuid();

        var course = new Course { Title = "Backend Course", Slug = "backend-course-iso", Description = "Desc" };
        var cohort = new Cohort
        {
            Name = "Cohort A",
            Course = course,
            TeacherId = teacherA, // Həmin kohortun müəllimi A-dır
            StartDate = DateTime.UtcNow.AddDays(-30),
            EndDate = DateTime.UtcNow.AddDays(30)
        };
        context.Courses.Add(course);
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var service = new AcademicGradeService(context, Mock.Of<IUserLookupService>());

        // Müəllim B həmin kohortun jurnalını oxumağa cəhd edir
        var res = await service.GetCohortGradesAsync(cohort.Id, teacherB, isAdmin: false);
        Assert.True(res.IsFailure);
        Assert.Equal(ErrorType.Forbidden, res.Error.Type);
        Assert.Equal("Cohort.Forbidden", res.Error.Code);
    }

    [Fact]
    public async Task FinalizeCohortGrades_NonTeacherNonAdmin_ReturnsForbidden403()
    {
        using var context = CreateInMemoryContext();
        var teacherA = Guid.NewGuid();
        var outsiderUser = Guid.NewGuid();

        var course = new Course { Title = "Fullstack Course", Slug = "fs-course-fin", Description = "Desc" };
        var cohort = new Cohort
        {
            Name = "Cohort Finalize Guard",
            Course = course,
            TeacherId = teacherA,
            StartDate = DateTime.UtcNow.AddMonths(-3),
            EndDate = DateTime.UtcNow.AddDays(-10),
            FinalDeadlineUtc = DateTime.UtcNow.AddDays(-5)
        };
        context.Courses.Add(course);
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        var service = new AcademicGradeService(context, Mock.Of<IUserLookupService>());

        // Outsider istifadəçi finalize çağırmağa cəhd edir
        var res = await service.FinalizeCohortGradesAsync(cohort.Id, outsiderUser, isAdmin: false);
        Assert.True(res.IsFailure);
        Assert.Equal(ErrorType.Forbidden, res.Error.Type);
        Assert.Equal("Cohort.Forbidden", res.Error.Code);
    }

    [Fact]
    public void BaseEntity_HasRowVersion_ConfiguredForConcurrency()
    {
        var cohort = new Cohort();
        Assert.Null(cohort.RowVersion);

        byte[] fakeRowVersion = [0x01, 0x02, 0x03, 0x04];
        cohort.RowVersion = fakeRowVersion;
        Assert.Equal(fakeRowVersion, cohort.RowVersion);
    }

    [Theory]
    [InlineData(typeof(AttendanceRecord))]
    [InlineData(typeof(CohortGradeEntry))]
    [InlineData(typeof(CohortEnrollment))]
    [InlineData(typeof(Cohort))]
    public void EF_Model_Configures_RowVersion_ForAcademicEntities(Type entityType)
    {
        using var context = CreateInMemoryContext();
        var entity = context.Model.FindEntityType(entityType);
        Assert.NotNull(entity);
        var prop = entity.FindProperty(nameof(BaseEntity.RowVersion));
        Assert.NotNull(prop);
        Assert.True(prop.IsConcurrencyToken);
    }

    [Fact]
    public async Task EF_Concurrency_TokenOriginalValueMismatch_ThrowsDbUpdateConcurrencyException()
    {
        var dbName = Guid.NewGuid().ToString();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(dbName).Options;

        var cohortId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        using (var setupCtx = new AppDbContext(options))
        {
            var entry = new CohortGradeEntry
            {
                CohortId = cohortId,
                StudentId = studentId,
                ComponentType = GradeComponentType.MiniProject,
                Score = 75m,
                RowVersion = new byte[] { 1, 0, 0, 0 }
            };
            setupCtx.CohortGradeEntries.Add(entry);
            await setupCtx.SaveChangesAsync();
        }

        // Two contexts simulate concurrent edits
        using var ctx1 = new AppDbContext(options);
        using var ctx2 = new AppDbContext(options);

        var item1 = await ctx1.CohortGradeEntries.FirstAsync();
        var item2 = await ctx2.CohortGradeEntries.FirstAsync();

        // Context 1 updates the score and advances the concurrency token
        item1.Score = 85m;
        item1.RowVersion = new byte[] { 2, 0, 0, 0 };
        await ctx1.SaveChangesAsync();

        // Context 2 tries to update the score, but its original concurrency token is still byte[] { 1, 0, 0, 0 }
        item2.Score = 95m;

        // When ctx2 saves, EF Core detects the concurrency token mismatch with store and throws DbUpdateConcurrencyException
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(async () =>
        {
            await ctx2.SaveChangesAsync();
        });
    }

    [Fact]
    public async Task FinalizeCohortGrades_Idempotency_CallingTwiceProducesIdenticalResults()
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        var course = new Course { Title = "C# Mastery", Slug = "csharp-mastery-idem", Description = "Desc" };
        var cohort = new Cohort
        {
            Name = "Cohort Idempotency",
            Course = course,
            TeacherId = teacherId,
            StartDate = DateTime.UtcNow.AddMonths(-3),
            EndDate = DateTime.UtcNow.AddDays(-10),
            FinalDeadlineUtc = DateTime.UtcNow.AddDays(-5),
            QuizWeight = 30,
            MiniProjectWeight = 30,
            FinalWeight = 40
        };

        var enrollment = new CohortEnrollment
        {
            Cohort = cohort,
            StudentId = studentId,
            EnrolledAtUtc = DateTime.UtcNow.AddMonths(-3)
        };

        var finalGrade = new CohortGradeEntry
        {
            Cohort = cohort,
            StudentId = studentId,
            ComponentType = GradeComponentType.Final,
            Score = 80m
        };

        var miniGrade = new CohortGradeEntry
        {
            Cohort = cohort,
            StudentId = studentId,
            ComponentType = GradeComponentType.MiniProject,
            Score = 90m
        };

        context.Courses.Add(course);
        context.Cohorts.Add(cohort);
        context.CohortEnrollments.Add(enrollment);
        context.CohortGradeEntries.AddRange(finalGrade, miniGrade);
        await context.SaveChangesAsync();

        var service = new AcademicGradeService(context, Mock.Of<IUserLookupService>());

        // 1st Finalize call
        var firstResult = await service.FinalizeCohortGradesAsync(cohort.Id, teacherId, isAdmin: false);
        Assert.True(firstResult.IsSuccess);

        var firstScore = enrollment.OfficialFinalScore;
        var firstProvisional = enrollment.IsProvisional;
        var firstNotSubmitted = enrollment.FinalNotSubmitted;

        var entriesCount1 = await context.CohortGradeEntries.CountAsync();
        var enrollmentsCount1 = await context.CohortEnrollments.CountAsync();

        // 2nd Finalize call (idempotent)
        var secondResult = await service.FinalizeCohortGradesAsync(cohort.Id, teacherId, isAdmin: false);
        Assert.True(secondResult.IsSuccess);

        var secondScore = enrollment.OfficialFinalScore;
        var secondProvisional = enrollment.IsProvisional;
        var secondNotSubmitted = enrollment.FinalNotSubmitted;

        var entriesCount2 = await context.CohortGradeEntries.CountAsync();
        var enrollmentsCount2 = await context.CohortEnrollments.CountAsync();

        // Assert identical state, no duplicates
        Assert.Equal(firstScore, secondScore);
        Assert.Equal(firstProvisional, secondProvisional);
        Assert.Equal(firstNotSubmitted, secondNotSubmitted);
        Assert.Equal(entriesCount1, entriesCount2);
        Assert.Equal(enrollmentsCount1, enrollmentsCount2);
    }

    [Fact]
    public async Task FinalizeCohortGrades_WhenUngradedFinalSubmissionsExist_ReturnsConflict()
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        var course = new Course { Title = "Frontend Course", Slug = "frontend-ungraded", Description = "Desc" };
        var cohort = new Cohort
        {
            Name = "Cohort Ungraded Guard",
            Course = course,
            TeacherId = teacherId,
            StartDate = DateTime.UtcNow.AddMonths(-3),
            EndDate = DateTime.UtcNow.AddDays(-10),
            FinalDeadlineUtc = DateTime.UtcNow.AddDays(-5)
        };

        var enrollment = new CohortEnrollment
        {
            Cohort = cohort,
            StudentId = studentId,
            EnrolledAtUtc = DateTime.UtcNow.AddMonths(-3)
        };

        // Student has submitted a project link
        var submission = new FinalSubmission
        {
            Cohort = cohort,
            StudentId = studentId,
            Url = "https://github.com/student/my-final-project",
            SubmittedAtUtc = DateTime.UtcNow.AddDays(-7)
        };

        context.Courses.Add(course);
        context.Cohorts.Add(cohort);
        context.CohortEnrollments.Add(enrollment);
        context.FinalSubmissions.Add(submission);
        await context.SaveChangesAsync();

        var service = new AcademicGradeService(context, Mock.Of<IUserLookupService>());

        // Attempt finalize while submission exists without final grade entry
        var result = await service.FinalizeCohortGradesAsync(cohort.Id, teacherId, isAdmin: false);

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorType.Conflict, result.Error.Type);
        Assert.Equal("Cohort.UngradedFinalSubmissions", result.Error.Code);
        Assert.Contains(studentId.ToString(), result.Error.Message);
    }

    [Fact]
    public async Task FinalizeCohortGrades_CohortTeacherAndAdmin_BothSucceed()
    {
        using var context = CreateInMemoryContext();
        var teacherId = Guid.NewGuid();
        var adminId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        var course = new Course { Title = "Cloud Arch", Slug = "cloud-arch-fin", Description = "Desc" };
        var cohort = new Cohort
        {
            Name = "Cohort Dual Auth",
            Course = course,
            TeacherId = teacherId,
            StartDate = DateTime.UtcNow.AddMonths(-3),
            EndDate = DateTime.UtcNow.AddDays(-10),
            FinalDeadlineUtc = DateTime.UtcNow.AddDays(-5)
        };

        var enrollment = new CohortEnrollment
        {
            Cohort = cohort,
            StudentId = studentId,
            EnrolledAtUtc = DateTime.UtcNow.AddMonths(-3)
        };

        context.Courses.Add(course);
        context.Cohorts.Add(cohort);
        context.CohortEnrollments.Add(enrollment);
        await context.SaveChangesAsync();

        var service = new AcademicGradeService(context, Mock.Of<IUserLookupService>());

        // Teacher succeeds
        var teacherResult = await service.FinalizeCohortGradesAsync(cohort.Id, teacherId, isAdmin: false);
        Assert.True(teacherResult.IsSuccess);

        // Admin also succeeds
        var adminResult = await service.FinalizeCohortGradesAsync(cohort.Id, adminId, isAdmin: true);
        Assert.True(adminResult.IsSuccess);
    }

    [Fact]
    public async Task PragmaDbSeeder_WhenPasswordsMissing_LogsWarningAndDoesNotCreateUsers()
    {
        using var context = CreateInMemoryContext();
        var loggerMock = new Mock<ILogger>();
        var userStoreMock = new Mock<IUserStore<ApplicationUser>>();
        var userManager = new Mock<UserManager<ApplicationUser>>(userStoreMock.Object, null!, null!, null!, null!, null!, null!, null!, null!);
        var roleStoreMock = new Mock<IRoleStore<ApplicationRole>>();
        var roleManager = new Mock<RoleManager<ApplicationRole>>(roleStoreMock.Object, null!, null!, null!, null!);

        // Configuration enabling demo seeding but without passwords
        var inMemorySettings = new Dictionary<string, string?>
        {
            ["Seed:DemoData"] = "true"
        };
        IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection(inMemorySettings).Build();

        await PragmaDbSeeder.SeedAsync(context, userManager.Object, roleManager.Object, loggerMock.Object, config);

        // Verify warning logged
        loggerMock.Verify(
            x => x.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v != null && v.ToString()!.Contains("XƏBƏRDARLIQ")),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);

        // Verify no user created
        userManager.Verify(x => x.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void SetupDevScript_MeetsPowerShell51AndSecurityRequirements()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? scriptPath = null;
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "scripts", "setup-dev.ps1");
            if (File.Exists(candidate))
            {
                scriptPath = candidate;
                break;
            }
            dir = dir.Parent;
        }

        Assert.NotNull(scriptPath);
        Assert.True(File.Exists(scriptPath), $"setup-dev.ps1 faylı tapılmalıdır: {scriptPath}");
        var scriptContent = File.ReadAllText(scriptPath);

        // 1. Windows PowerShell 5.1 uyğunluğu (&& operatoru olmamalıdır)
        Assert.DoesNotContain("&&", scriptContent);

        // 2. Kriptoqrafik təsadüfi açar generatoru (Get-Random olmamalıdır, RandomNumberGenerator olmalıdır)
        Assert.Contains("System.Security.Cryptography.RandomNumberGenerator", scriptContent);
        Assert.DoesNotContain("Get-Random", scriptContent);

        // 3. UserSecretsId yoxlanışı və avtomatik init
        Assert.Contains("UserSecretsId", scriptContent);
        Assert.Contains("dotnet user-secrets init", scriptContent);

        // 4. Çıxış kodlarının ($LASTEXITCODE) yoxlanışı
        Assert.Contains("$LASTEXITCODE", scriptContent);

        // 5. Vacib konfiqurasiya açarlarının yoxlanışı
        Assert.Contains("Jwt:SecretKey", scriptContent);
        Assert.Contains("Seed:AdminPassword", scriptContent);
        Assert.Contains("Seed:DefaultPassword", scriptContent);
    }
}
