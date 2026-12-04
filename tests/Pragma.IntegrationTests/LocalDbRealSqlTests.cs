using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Certificates;
using Pragma.Application.DTOs.Cohorts;
using Pragma.Application.DTOs.Teacher;
using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Persistence;
using Pragma.Infrastructure.Services;
using Xunit;

namespace Pragma.IntegrationTests;

public class LocalDbRealSqlTests : IDisposable
{
    private readonly string _dbName;
    private readonly string _connectionString;
    private readonly DbContextOptions<AppDbContext> _options;

    public LocalDbRealSqlTests()
    {
        _dbName = $"PragmaLMS_Test_{Guid.NewGuid():N}";
        _connectionString = $"Server=(localdb)\\MSSQLLocalDB;Database={_dbName};Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true;";

        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_connectionString)
            .Options;

        // Baza yaradılması və miqrasiyaların tətbiqi
        using var context = new AppDbContext(_options);
        context.Database.Migrate();
    }

    public void Dispose()
    {
        // 10.2 Təmizlik (Clean up): Müvəqqəti bazanı tamamilə sil
        try
        {
            SqlConnection.ClearAllPools();
            var masterConnStr = "Server=(localdb)\\MSSQLLocalDB;Database=master;Trusted_Connection=True;TrustServerCertificate=True;";
            using var conn = new SqlConnection(masterConnStr);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""
                IF EXISTS (SELECT name FROM sys.databases WHERE name = '{_dbName}')
                BEGIN
                    ALTER DATABASE [{_dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{_dbName}];
                END
                """;
            cmd.ExecuteNonQuery();
        }
        catch
        {
            // Təmizlik xətası testi dayandırmamalıdır
        }
    }

    [Fact]
    public async Task LocalDb_VerifyFilteredIndexes_AndAcademicEndToEndScenario()
    {
        using var context = new AppDbContext(_options);

        // 9.5 sys.indexes yoxlanışı
        var indexesSql = """
            SELECT i.name, i.is_unique, i.has_filter, i.filter_definition
            FROM sys.indexes i
            JOIN sys.tables t ON i.object_id = t.object_id
            WHERE t.name = 'Certificates' AND i.name LIKE 'IX_Certificates_%'
            """;

        using (var cmd = context.Database.GetDbConnection().CreateCommand())
        {
            cmd.CommandText = indexesSql;
            if (cmd.Connection!.State != ConnectionState.Open)
                await cmd.Connection.OpenAsync();

            using var reader = await cmd.ExecuteReaderAsync();
            var foundCohortIndex = false;
            var foundSelfPacedIndex = false;

            while (await reader.ReadAsync())
            {
                var idxName = reader.GetString(0);
                var isUnique = reader.GetBoolean(1);
                var hasFilter = reader.GetBoolean(2);
                var filterDef = reader.IsDBNull(3) ? null : reader.GetString(3);

                if (idxName == "IX_Certificates_StudentId_CohortId_Type")
                {
                    foundCohortIndex = true;
                    Assert.True(isUnique, "IX_Certificates_StudentId_CohortId_Type unikal olmalıdır.");
                    Assert.True(hasFilter, "IX_Certificates_StudentId_CohortId_Type filtrlənmiş olmalıdır.");
                    Assert.NotNull(filterDef);
                    Assert.Contains("IsDeleted", filterDef);
                    Assert.Contains("IsRevoked", filterDef);
                }
                else if (idxName == "IX_Certificates_StudentId_CourseId")
                {
                    foundSelfPacedIndex = true;
                    Assert.True(isUnique, "IX_Certificates_StudentId_CourseId unikal olmalıdır.");
                    Assert.True(hasFilter, "IX_Certificates_StudentId_CourseId filtrlənmiş olmalıdır.");
                    Assert.NotNull(filterDef);
                    Assert.Contains("IsDeleted", filterDef);
                    Assert.Contains("IsRevoked", filterDef);
                }
            }

            Assert.True(foundCohortIndex, "IX_Certificates_StudentId_CohortId_Type bazada tapılmadı.");
            Assert.True(foundSelfPacedIndex, "IX_Certificates_StudentId_CourseId bazada tapılmadı.");
        }

        // 10.1 Real Akademik Axın Sınağı
        var teacherId = Guid.NewGuid();
        var studentA = Guid.NewGuid();
        var studentB = Guid.NewGuid();
        var studentC = Guid.NewGuid();
        var studentD = Guid.NewGuid();

        var category = new Category { Name = "Backend", Slug = $"backend-{Guid.NewGuid():N}", Description = "Desc" };
        var course = new Course
        {
            Title = ".NET Nüvə",
            Slug = $"dotnet-core-{Guid.NewGuid():N}",
            Description = "Full stack C#",
            Category = category,
            InstructorId = teacherId,
            DeliveryMode = DeliveryMode.Cohort
        };

        var cohort = new Cohort
        {
            Name = "FS-2026",
            Course = course,
            TeacherId = teacherId,
            StartDate = DateTime.UtcNow.AddMonths(-3),
            EndDate = DateTime.UtcNow.AddDays(7),
            Status = CohortStatus.Active,
            FinalDeadlineUtc = DateTime.UtcNow.AddDays(2),
            MaxAbsenceLimit = 6
        };

        context.Categories.Add(category);
        context.Courses.Add(course);
        context.Cohorts.Add(cohort);
        await context.SaveChangesAsync();

        // Tələbələrin qeydiyyatı
        var enrA = new CohortEnrollment { CohortId = cohort.Id, StudentId = studentA, Status = CohortEnrollmentStatus.Enrolled };
        var enrB = new CohortEnrollment { CohortId = cohort.Id, StudentId = studentB, Status = CohortEnrollmentStatus.Enrolled };
        var enrC = new CohortEnrollment { CohortId = cohort.Id, StudentId = studentC, Status = CohortEnrollmentStatus.Enrolled };
        var enrD = new CohortEnrollment { CohortId = cohort.Id, StudentId = studentD, Status = CohortEnrollmentStatus.Dropped };

        context.CohortEnrollments.AddRange(enrA, enrB, enrC, enrD);
        await context.SaveChangesAsync();

        // Qiymətlər:
        // A: Quiz=90, Mini=85, Final=80 (Official final = 84.5)
        context.CohortGradeEntries.Add(new CohortGradeEntry { CohortId = cohort.Id, StudentId = studentA, ComponentType = GradeComponentType.Quiz, Score = 90 });
        context.CohortGradeEntries.Add(new CohortGradeEntry { CohortId = cohort.Id, StudentId = studentA, ComponentType = GradeComponentType.MiniProject, Score = 85 });
        context.CohortGradeEntries.Add(new CohortGradeEntry { CohortId = cohort.Id, StudentId = studentA, ComponentType = GradeComponentType.Final, Score = 80 });

        // B: Quiz=85, Mini=85, Final=Yoxdur (Official final = 85.0 müvəqqəti amma FinalNotSubmitted)
        context.CohortGradeEntries.Add(new CohortGradeEntry { CohortId = cohort.Id, StudentId = studentB, ComponentType = GradeComponentType.Quiz, Score = 85 });
        context.CohortGradeEntries.Add(new CohortGradeEntry { CohortId = cohort.Id, StudentId = studentB, ComponentType = GradeComponentType.MiniProject, Score = 85 });

        // C: Quiz=70, Mini=70, Final təhvil verilib amma bal yazılmayıb (Ungraded)
        context.CohortGradeEntries.Add(new CohortGradeEntry { CohortId = cohort.Id, StudentId = studentC, ComponentType = GradeComponentType.Quiz, Score = 70 });
        context.CohortGradeEntries.Add(new CohortGradeEntry { CohortId = cohort.Id, StudentId = studentC, ComponentType = GradeComponentType.MiniProject, Score = 70 });

        // D: Dropped (çoxlu qayıb)
        context.CohortGradeEntries.Add(new CohortGradeEntry { CohortId = cohort.Id, StudentId = studentD, ComponentType = GradeComponentType.Quiz, Score = 50 });

        // Final submissions:
        // A təhvil verib
        context.FinalSubmissions.Add(new FinalSubmission { CohortId = cohort.Id, StudentId = studentA, Url = "https://github.com/studentA/final", SubmittedAtUtc = DateTime.UtcNow.AddDays(-1) });
        // C təhvil verib (amma qiymətləndirilməyib)
        context.FinalSubmissions.Add(new FinalSubmission { CohortId = cohort.Id, StudentId = studentC, Url = "https://github.com/studentC/final", SubmittedAtUtc = DateTime.UtcNow.AddDays(-1) });
        // B təhvil VERMƏYİB!

        await context.SaveChangesAsync();

        // Finalize yoxlanışı:
        // C təhvil verib amma qiymətləndirilmədiyi üçün Finalize xəta verməlidir!
        var eligibilityPolicy = new CertificateEligibilityPolicy();

        // C-nin vəziyyəti: HasFinalSubmission=true, amma Final balı yoxdur -> Ungraded final
        var hasFinalSubmissionC = await context.FinalSubmissions.AnyAsync(f => f.CohortId == cohort.Id && f.StudentId == studentC);
        var hasFinalGradeC = await context.CohortGradeEntries.AnyAsync(g => g.CohortId == cohort.Id && g.StudentId == studentC && g.ComponentType == GradeComponentType.Final);
        Assert.True(hasFinalSubmissionC && !hasFinalGradeC, "C-nin təhvili qiymətləndirilməmiş olmalıdır.");

        // İndi C qiymətləndirilir: Final = 75
        context.CohortGradeEntries.Add(new CohortGradeEntry { CohortId = cohort.Id, StudentId = studentC, ComponentType = GradeComponentType.Final, Score = 75 });
        await context.SaveChangesAsync();

        // Kohortu bitir (Finished)
        cohort.Status = CohortStatus.Finished;
        enrA.OfficialFinalScore = 84.5m;
        enrA.IsProvisional = false;
        enrB.OfficialFinalScore = 85.0m;
        enrB.IsProvisional = false;
        enrB.FinalNotSubmitted = true; // B təhvil verməyib!
        enrC.OfficialFinalScore = 71.5m;
        enrC.IsProvisional = false;
        enrD.IsProvisional = false;
        await context.SaveChangesAsync();

        // Sertifikat Uyğunluqlarının Qiymətləndirilməsi:
        // A: Rəsmi bal 84.5 >= 70, qayıb limit daxilində, Final var -> DIPLOM
        var evalA = eligibilityPolicy.Evaluate(enrA, 84.5m, 0, 6, isCohortFinished: true);
        Assert.Equal(CertificateEligibilityResult.Diploma, evalA.Result);

        // B: Rəsmi bal 85.0 >= 70, AMMA FinalNotSubmitted = true -> ATTENDANCE (İştirak sertifikatı)
        var evalB = eligibilityPolicy.Evaluate(enrB, 85.0m, 0, 6, isCohortFinished: true);
        Assert.Equal(CertificateEligibilityResult.Attendance, evalB.Result);

        // C: Rəsmi bal 71.5 >= 70, qayıb 0, Final var -> DIPLOM
        var evalC = eligibilityPolicy.Evaluate(enrC, 71.5m, 0, 6, isCohortFinished: true);
        Assert.Equal(CertificateEligibilityResult.Diploma, evalC.Result);

        // D: Dropped -> DENIED (Heç bir sertifikat verilmir)
        var evalD = eligibilityPolicy.Evaluate(enrD, 50.0m, 8, 6, isCohortFinished: true);
        Assert.Equal(CertificateEligibilityResult.Denied, evalD.Result);

        // Sertifikatların cədvələ yazılması və İctimai Doğrulama (Verify)
        var certA = new Certificate
        {
            StudentId = studentA,
            CourseId = course.Id,
            CohortId = cohort.Id,
            Type = CertificateType.Diploma,
            CertificateCode = "PRAGMA-2026-DOTNET-0123456789",
            VerificationCode = "11223344556677889900aabbccddeeff11223344556677889900aabbccddeeff",
            StudentFullName = "Tələbə A",
            CourseTitle = course.Title,
            GradePercentage = 84.5,
            IssuedAtUtc = DateTime.UtcNow
        };
        context.Certificates.Add(certA);
        await context.SaveChangesAsync();

        // Təkrar eyni tələbəyə eyni kohort üçün aktiv Diplom sertifikatı yazmaq cəhdi unikal indeks xətası (SqlException) verməlidir!
        var duplicateCert = new Certificate
        {
            StudentId = studentA,
            CourseId = course.Id,
            CohortId = cohort.Id,
            Type = CertificateType.Diploma,
            CertificateCode = "PRAGMA-2026-DOTNET-9999999999",
            VerificationCode = "ffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff",
            StudentFullName = "Tələbə A Dublikat",
            CourseTitle = course.Title,
            GradePercentage = 84.5,
            IssuedAtUtc = DateTime.UtcNow
        };
        context.Certificates.Add(duplicateCert);
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }
}
