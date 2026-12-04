using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Certificates;
using Pragma.Application.DTOs.Notifications;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;

namespace Pragma.Application.Services;

public class CertificateService : ICertificateService
{
    private readonly IAppDbContext _context;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUserLookupService _userLookup;
    private readonly ICertificateGenerator _certificateGenerator;
    private readonly ICertificateEligibilityPolicy _eligibilityPolicy;
    private readonly ICourseCompletionMailer? _completionMailer;
    private readonly IAuditLogService _auditLog;
    private readonly INotificationService? _notificationService;
    private readonly ICertificatePublicSettings? _publicSettings;
    private readonly ILessonGatingService? _gating;

    public CertificateService(
        IAppDbContext context,
        ICurrentUserService currentUserService,
        IUserLookupService userLookup,
        ICertificateGenerator certificateGenerator,
        ICertificateEligibilityPolicy eligibilityPolicy,
        IAuditLogService auditLog,
        INotificationService? notificationService = null,
        ICertificatePublicSettings? publicSettings = null,
        ILessonGatingService? gating = null,
        ICourseCompletionMailer? completionMailer = null)
    {
        _gating = gating;
        _completionMailer = completionMailer;
        _context = context;
        _currentUserService = currentUserService;
        _userLookup = userLookup;
        _certificateGenerator = certificateGenerator;
        _eligibilityPolicy = eligibilityPolicy;
        _auditLog = auditLog;
        _notificationService = notificationService;
        _publicSettings = publicSettings;
    }

    private string? GetPublicBaseUrl()
    {
        return _publicSettings?.GetPublicBaseUrl() ?? "https://pragma.edu.az";
    }

    private static string GenerateRandomHex(int byteCount)
    {
        var bytes = new byte[byteCount];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToHexString(bytes).ToUpperInvariant();
    }

    private static string MaskFullName(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName)) return string.Empty;
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var maskedParts = parts.Select(p =>
        {
            if (p.Length <= 1) return p;
            int maskLength = Math.Max(p.Length - 1, 3);
            return p[0] + new string('*', maskLength);
        });
        return string.Join(" ", maskedParts);
    }

    public async Task<Result<CertificateDto>> GenerateCertificateAsync(Guid courseId, CancellationToken cancellationToken = default)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue)
            return Result<CertificateDto>.Failure(Error.Unauthorized("İstifadəçi autentifikasiyadan keçməyib."));

        return await GenerateCertificateForStudentAsync(courseId, currentUserId.Value, cancellationToken);
    }

    public async Task<Result<CertificateDto>> GenerateCertificateForStudentAsync(Guid courseId, Guid studentGuid, CancellationToken cancellationToken = default)
    {
        Guid? studentId = studentGuid;

        var course = await _context.Courses
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == courseId && !c.IsDeleted, cancellationToken);

        if (course == null)
            return Result<CertificateDto>.Failure(Error.NotFound("Kurs tapılmadı."));

        var instructorInfo = await _userLookup.GetUserByIdAsync(course.InstructorId, cancellationToken);
        var instructorName = instructorInfo?.FullName ?? "Rəşad Əliyev";

        var enrollment = await _context.Enrollments
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.CourseId == courseId && e.StudentId == studentId.Value && !e.IsDeleted, cancellationToken);

        if (enrollment == null)
            return Result<CertificateDto>.Failure(Error.Forbidden("Bu kursa qeydiyyatınız yoxdur."));

        CohortEnrollment? cohortEnr = null;
        var certType = CertificateType.Diploma;
        double gradePercentage = enrollment.ProgressPercentage;

        if (course.DeliveryMode == DeliveryMode.Cohort)
        {
            cohortEnr = await _context.CohortEnrollments
                .Include(ce => ce.Cohort)
                    .ThenInclude(c => c!.AttendanceRecords)
                .AsNoTracking()
                .FirstOrDefaultAsync(ce => ce.StudentId == studentId.Value && ce.Cohort != null && ce.Cohort.CourseId == courseId && !ce.IsDeleted, cancellationToken);

            if (cohortEnr != null)
            {
                if (cohortEnr.Cohort == null || !cohortEnr.OfficialFinalScore.HasValue)
                {
                    return Result<CertificateDto>.Failure(Error.Conflict("Certificate.NotFinalized", "Kohort qiymətləndirməsi hələ yekunlaşdırılmayıb (Finalize olunmayıb)."));
                }

                var records = cohortEnr.Cohort.AttendanceRecords.Where(r => r.StudentId == studentId.Value && !r.IsDeleted).ToList();
                var absents = records.Count(r => r.Status == AttendanceStatus.Absent);
                var lates = records.Count(r => r.Status == AttendanceStatus.Late);
                var ratio = cohortEnr.Cohort.LateToAbsenceRatio > 0 ? cohortEnr.Cohort.LateToAbsenceRatio : 3;
                var effectiveAbsences = absents + (lates / ratio);

                var isCohortFinished = cohortEnr.Cohort.Status == CohortStatus.Finished;
                var eval = _eligibilityPolicy.Evaluate(cohortEnr, cohortEnr.OfficialFinalScore.Value, effectiveAbsences, cohortEnr.Cohort.MaxAbsenceLimit, isCohortFinished);

                if (eval.Result == CertificateEligibilityResult.Denied)
                {
                    return Result<CertificateDto>.Failure(Error.Conflict("Certificate.NotEligible", eval.Reason));
                }

                if (eval.Result == CertificateEligibilityResult.Pending)
                {
                    return Result<CertificateDto>.Failure(Error.Conflict("Certificate.Pending", eval.Reason));
                }

                certType = eval.Result == CertificateEligibilityResult.Diploma ? CertificateType.Diploma : CertificateType.Attendance;
                gradePercentage = (double)eval.OfficialGrade;

                // Təkrar verilmə qorunması: mövcud aktiv sertifikat yoxlanılır
                var existingCohortCert = await _context.Certificates
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.CohortId == cohortEnr.CohortId && c.StudentId == studentId.Value && c.Type == certType && !c.IsDeleted && !c.IsRevoked, cancellationToken);

                if (existingCohortCert != null)
                {
                    var baseU = GetPublicBaseUrl() ?? "https://pragma.edu.az";
                    return Result<CertificateDto>.Success(MapToDto(existingCohortCert, instructorName, baseU));
                }
            }
        }
        else
        {
            var gate = _gating == null ? null : await _gating.GetCourseStateAsync(courseId, studentId.Value, cancellationToken);
            var selfPaced = _eligibilityPolicy.EvaluateSelfPaced(
                enrollment.ProgressPercentage,
                enrollment.IsCompleted,
                gate?.PassedQuizIds.Count ?? 0,
                gate?.TotalQuizzes ?? 0);
            if (selfPaced.Result != CertificateEligibilityResult.Diploma)
                return Result<CertificateDto>.Failure(Error.Validation(selfPaced.ErrorCode!, selfPaced.Reason));

            var existingSelfPacedCert = await _context.Certificates
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.CourseId == courseId && c.StudentId == studentId.Value && c.CohortId == null && !c.IsDeleted && !c.IsRevoked, cancellationToken);

            if (existingSelfPacedCert != null)
            {
                var baseU = GetPublicBaseUrl() ?? "https://pragma.edu.az";
                return Result<CertificateDto>.Success(MapToDto(existingSelfPacedCert, instructorName, baseU));
            }
        }

        var baseUrl = GetPublicBaseUrl();
        if (baseUrl == null)
        {
            return Result<CertificateDto>.Failure(Error.Conflict("Certificates.ConfigurationMissing", "PublicBaseUrl konfiqurasiya olunmayıb."));
        }

        var studentInfo = await _userLookup.GetUserByIdAsync(studentId.Value, cancellationToken);
        var fullName = studentInfo?.FullName ?? "Məzun";

        var slugPart = course.Slug.Length >= 4 ? course.Slug[..4].ToUpperInvariant() : "LMS";
        var prefix = certType == CertificateType.Diploma ? "PRAGMA-DIP" : "PRAGMA-ATT";

        Certificate? cert = null;
        int maxRetries = 5;

        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            var randomHex10 = GenerateRandomHex(5); // 10 hex characters
            var verifySecret32 = GenerateRandomHex(16); // 32 hex characters

            var certCode = course.DeliveryMode == DeliveryMode.Cohort
                ? $"{prefix}-{DateTime.UtcNow.Year}-{randomHex10}"
                : $"PRAGMA-{DateTime.UtcNow.Year}-{slugPart}-{randomHex10}";

            cert = new Certificate
            {
                StudentId = studentId.Value,
                CourseId = courseId,
                CohortId = cohortEnr?.CohortId,
                Type = certType,
                CertificateCode = certCode,
                VerificationCode = verifySecret32,
                StudentFullName = fullName,
                CourseTitle = course.Title,
                GradePercentage = gradePercentage,
                IssuedAtUtc = DateTime.UtcNow
            };

            try
            {
                _context.Certificates.Add(cert);
                await _context.SaveChangesAsync(cancellationToken);
                break;
            }
            catch (DbUpdateException) when (attempt < maxRetries)
            {
                _context.Certificates.Remove(cert);
            }
        }

        if (cert == null || cert.Id == Guid.Empty)
        {
            return Result<CertificateDto>.Failure(Error.Conflict("Certificate.Collision", "Sertifikat kodu generasiyası zamanı toqquşma baş verdi."));
        }

        if (_notificationService != null)
        {
            await _notificationService.CreateNotificationAsync(new CreateNotificationDto(
                UserId: studentId.Value,
                Title: "Təbriklər! Sertifikatınız Hazırdır",
                Message: $"{course.Title} kursunu tamamladınız. Sertifikatınızı yükləyə və doğrulaya bilərsiniz.",
                Type: NotificationType.CertificateReady,
                TargetUrl: $"/verify/{cert.CertificateCode}"
            ), cancellationToken);
        }

        if (_completionMailer != null)
            await _completionMailer.SendOnceAsync(studentId.Value, courseId, cert.CertificateCode, cert.Type, cancellationToken);

        return Result<CertificateDto>.Success(MapToDto(cert, instructorName, baseUrl));
    }

    public async Task<Result<CertificateFileResult>> DownloadCertificatePdfAsync(Guid courseId, CancellationToken cancellationToken = default)
    {
        var studentId = _currentUserService.UserId;
        if (!studentId.HasValue)
            return Result<CertificateFileResult>.Failure(Error.Unauthorized("İstifadəçi autentifikasiyadan keçməyib."));

        var baseUrl = GetPublicBaseUrl();
        if (baseUrl == null)
        {
            return Result<CertificateFileResult>.Failure(Error.Conflict("Certificates.ConfigurationMissing", "PublicBaseUrl konfiqurasiya olunmayıb."));
        }

        var cert = await _context.Certificates
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.CourseId == courseId && c.StudentId == studentId.Value && !c.IsDeleted && !c.IsRevoked, cancellationToken);

        if (cert == null)
        {
            var genResult = await GenerateCertificateAsync(courseId, cancellationToken);
            if (genResult.IsFailure)
                return Result<CertificateFileResult>.Failure(genResult.Error);

            cert = await _context.Certificates
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == genResult.Value.Id, cancellationToken);
        }

        if (cert == null)
            return Result<CertificateFileResult>.Failure(Error.NotFound("Sertifikat tapılmadı."));

        if (cert.IsRevoked)
        {
            return Result<CertificateFileResult>.Failure(Error.Conflict("Certificate.Revoked", "Bu sertifikat ləğv edilmişdir və yüklənə bilməz."));
        }

        var course = await _context.Courses
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == courseId, cancellationToken);

        var instructorInfo = course != null ? await _userLookup.GetUserByIdAsync(course.InstructorId, cancellationToken) : null;
        var instructorName = instructorInfo?.FullName ?? "Pragma Tədris Rəhbərliyi";

        var renderModel = new CertificateRenderModel(
            cert.CertificateCode,
            cert.StudentFullName,
            cert.CourseTitle,
            instructorName,
            cert.IssuedAtUtc,
            $"{baseUrl}/verify/{cert.VerificationCode}",
            cert.Type,
            cert.GradePercentage
        );

        var pdfBytes = _certificateGenerator.GeneratePdf(renderModel);
        var fileName = $"Pragma_Certificate_{cert.CertificateCode}.pdf";

        return Result<CertificateFileResult>.Success(new CertificateFileResult(
            pdfBytes,
            "application/pdf",
            fileName
        ));
    }

    public async Task<Result<CertificateFileResult>> DownloadCertificateByIdPdfAsync(Guid certificateId, CancellationToken cancellationToken = default)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue)
            return Result<CertificateFileResult>.Failure(Error.Unauthorized("İstifadəçi autentifikasiyadan keçməyib."));

        var baseUrl = GetPublicBaseUrl();
        if (baseUrl == null)
        {
            return Result<CertificateFileResult>.Failure(Error.Conflict("Certificates.ConfigurationMissing", "PublicBaseUrl konfiqurasiya olunmayıb."));
        }

        var cert = await _context.Certificates
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == certificateId && !c.IsDeleted, cancellationToken);

        if (cert == null)
            return Result<CertificateFileResult>.Failure(Error.NotFound("Certificate.NotFound", "Sertifikat tapılmadı."));

        var isAdmin = _currentUserService.IsInRole("Admin");
        if (!isAdmin && cert.StudentId != currentUserId.Value)
        {
            return Result<CertificateFileResult>.Failure(Error.Forbidden("Certificate.Forbidden", "Bu sertifikatı yükləmək hüququnuz yoxdur."));
        }

        if (cert.IsRevoked)
        {
            return Result<CertificateFileResult>.Failure(Error.Conflict("Certificate.Revoked", "Bu sertifikat ləğv edilmişdir və yüklənə bilməz."));
        }

        var course = await _context.Courses
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == cert.CourseId, cancellationToken);

        var instructorInfo = course != null ? await _userLookup.GetUserByIdAsync(course.InstructorId, cancellationToken) : null;
        var instructorName = instructorInfo?.FullName ?? "Pragma Tədris Rəhbərliyi";

        var renderModel = new CertificateRenderModel(
            cert.CertificateCode,
            cert.StudentFullName,
            cert.CourseTitle,
            instructorName,
            cert.IssuedAtUtc,
            $"{baseUrl}/verify/{cert.VerificationCode}",
            cert.Type,
            cert.GradePercentage
        );

        var pdfBytes = _certificateGenerator.GeneratePdf(renderModel);
        var fileName = $"Pragma_Certificate_{cert.CertificateCode}.pdf";

        return Result<CertificateFileResult>.Success(new CertificateFileResult(
            pdfBytes,
            "application/pdf",
            fileName
        ));
    }

    public async Task<Result<CertificateVerificationDto>> VerifyCertificateAsync(string certificateCode, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(certificateCode))
        {
            return Result<CertificateVerificationDto>.Success(new CertificateVerificationDto(
                IsValid: false,
                IsRevoked: false,
                RevokedReason: null,
                RevokedAtUtc: null,
                Type: null,
                CertificateCode: null,
                VerificationCode: null,
                StudentFullName: null,
                CourseTitle: null,
                GradePercentage: null,
                IssuedAtUtc: null,
                Message: "Doğrulama kodu daxil edilməyib."
            ));
        }

        var queryCode = certificateCode.Trim();

        var cert = await _context.Certificates
            .AsNoTracking()
            .FirstOrDefaultAsync(c =>
                (c.CertificateCode == queryCode || c.VerificationCode == queryCode) && !c.IsDeleted,
                cancellationToken);

        if (cert == null)
        {
            return Result<CertificateVerificationDto>.Success(new CertificateVerificationDto(
                IsValid: false,
                IsRevoked: false,
                RevokedReason: null,
                RevokedAtUtc: null,
                Type: null,
                CertificateCode: queryCode,
                VerificationCode: null,
                StudentFullName: null,
                CourseTitle: null,
                GradePercentage: null,
                IssuedAtUtc: null,
                Message: "Bu koda uyğun rəsmi Pragma sertifikatı tapılmadı."
            ));
        }

        bool showGrade = _publicSettings?.ShowGrade ?? false;
        bool showFullName = _publicSettings?.ShowFullName ?? true;

        string studentName = showFullName ? cert.StudentFullName : MaskFullName(cert.StudentFullName);
        double? grade = showGrade ? cert.GradePercentage : null;

        if (cert.IsRevoked)
        {
            return Result<CertificateVerificationDto>.Success(new CertificateVerificationDto(
                IsValid: false,
                IsRevoked: true,
                RevokedReason: cert.RevokedReason ?? "Sertifikat rəhbərlik tərəfindən ləğv edilmişdir.",
                RevokedAtUtc: cert.RevokedAtUtc,
                Type: cert.Type,
                CertificateCode: cert.CertificateCode,
                VerificationCode: null,
                StudentFullName: studentName,
                CourseTitle: cert.CourseTitle,
                GradePercentage: grade,
                IssuedAtUtc: cert.IssuedAtUtc,
                Message: $"DİQQƏT: Bu sertifikat ləğv edilmişdir ({cert.RevokedReason}) və hüquqi qüvvəyə malik deyil."
            ));
        }

        var typeTitle = cert.Type == CertificateType.Diploma ? "Diplom" : "Dərsdə İştirak Sertifikatı";

        return Result<CertificateVerificationDto>.Success(new CertificateVerificationDto(
            IsValid: true,
            IsRevoked: false,
            RevokedReason: null,
            RevokedAtUtc: null,
            Type: cert.Type,
            CertificateCode: cert.CertificateCode,
            VerificationCode: null,
            StudentFullName: studentName,
            CourseTitle: cert.CourseTitle,
            GradePercentage: grade,
            IssuedAtUtc: cert.IssuedAtUtc,
            Message: $"Rəsmi Pragma LMS {typeTitle} təsdiq edildi. Məzun: {studentName}, Kurs: {cert.CourseTitle}."
        ));
    }

    public async Task<Result<IReadOnlyCollection<CohortStudentEligibilityDto>>> GetCohortCertificateEligibilityAsync(
        Guid cohortId,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken cancellationToken = default)
    {
        var cohort = await _context.Cohorts
            .Include(c => c.Course)
            .Include(c => c.Enrollments)
            .Include(c => c.AttendanceRecords)
            .FirstOrDefaultAsync(c => c.Id == cohortId && !c.IsDeleted, cancellationToken);

        if (cohort == null)
        {
            return Result<IReadOnlyCollection<CohortStudentEligibilityDto>>.Failure(Error.NotFound("Cohort.NotFound", "Kohort tapılmadı."));
        }

        if (!isAdmin && cohort.TeacherId != currentUserId && cohort.Course?.InstructorId != currentUserId)
        {
            return Result<IReadOnlyCollection<CohortStudentEligibilityDto>>.Failure(Error.Forbidden("Cohort.Forbidden", "Bu kohortun sertifikat uyğunluğuna baxmaq səlahiyyətiniz yoxdur."));
        }

        var enrollments = cohort.Enrollments.Where(e => !e.IsDeleted).ToList();
        var studentIds = enrollments.Select(e => e.StudentId).Distinct().ToList();
        var userDict = await _userLookup.GetUsersByIdsAsync(studentIds, cancellationToken);

        var finalSubs = await _context.FinalSubmissions
            .AsNoTracking()
            .Where(s => s.CohortId == cohortId && !s.IsDeleted)
            .ToListAsync(cancellationToken);
        var subDict = finalSubs.ToDictionary(s => s.StudentId);

        var result = new List<CohortStudentEligibilityDto>();
        var isFinished = cohort.Status == CohortStatus.Finished;

        foreach (var enr in enrollments)
        {
            var user = userDict.TryGetValue(enr.StudentId, out var u) ? u : null;
            var fullName = user?.FullName ?? "Tələbə";
            var email = user?.Email ?? "";

            var records = cohort.AttendanceRecords.Where(r => r.StudentId == enr.StudentId && !r.IsDeleted).ToList();
            var absents = records.Count(r => r.Status == AttendanceStatus.Absent);
            var lates = records.Count(r => r.Status == AttendanceStatus.Late);
            var ratio = cohort.LateToAbsenceRatio > 0 ? cohort.LateToAbsenceRatio : 3;
            var effectiveAbsences = absents + (lates / ratio);

            var score = enr.OfficialFinalScore ?? 0m;
            var eval = _eligibilityPolicy.Evaluate(enr, score, effectiveAbsences, cohort.MaxAbsenceLimit, isFinished);

            CertificateType? recommendedType = eval.Result switch
            {
                CertificateEligibilityResult.Diploma => CertificateType.Diploma,
                CertificateEligibilityResult.Attendance => CertificateType.Attendance,
                _ => null
            };

            var sub = subDict.TryGetValue(enr.StudentId, out var s) ? s : null;

            result.Add(new CohortStudentEligibilityDto(
                StudentId: enr.StudentId,
                FullName: fullName,
                Email: email,
                Status: enr.Status.ToString(),
                OfficialScore: eval.OfficialGrade,
                IsProvisional: enr.IsProvisional,
                EffectiveAbsences: effectiveAbsences,
                FinalNotSubmitted: enr.FinalNotSubmitted,
                FinalSubmissionUrl: sub?.Url,
                FinalSubmittedAtUtc: sub?.SubmittedAtUtc,
                RecommendedType: recommendedType,
                Reason: eval.Reason
            ));
        }

        return Result<IReadOnlyCollection<CohortStudentEligibilityDto>>.Success(result);
    }

    public async Task<Result<int>> IssueCohortCertificatesAsync(
        Guid cohortId,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken cancellationToken = default)
    {
        var cohort = await _context.Cohorts
            .Include(c => c.Course)
            .Include(c => c.Enrollments)
            .Include(c => c.AttendanceRecords)
            .FirstOrDefaultAsync(c => c.Id == cohortId && !c.IsDeleted, cancellationToken);

        if (cohort == null)
        {
            return Result<int>.Failure(Error.NotFound("Cohort.NotFound", "Kohort tapılmadı."));
        }

        if (!isAdmin && cohort.Course?.InstructorId != currentUserId)
        {
            return Result<int>.Failure(Error.Forbidden("Cohort.Forbidden", "Sertifikatları təqdim etmək səlahiyyətiniz yoxdur."));
        }

        var baseUrl = GetPublicBaseUrl();
        if (baseUrl == null)
        {
            return Result<int>.Failure(Error.Conflict("Certificates.ConfigurationMissing", "PublicBaseUrl konfiqurasiya olunmayıb."));
        }

        var enrollments = cohort.Enrollments.Where(e => !e.IsDeleted).ToList();
        var studentIds = enrollments.Select(e => e.StudentId).Distinct().ToList();
        var userDict = await _userLookup.GetUsersByIdsAsync(studentIds, cancellationToken);

        var existingCerts = await _context.Certificates
            .Where(c => c.CohortId == cohortId && !c.IsDeleted && !c.IsRevoked)
            .ToListAsync(cancellationToken);

        var certDict = existingCerts.ToDictionary(c => c.StudentId);
        int issuedCount = 0;
        var issuedCertificates = new List<(Guid StudentId, string Code, CertificateType Type)>();
        var isFinished = cohort.Status == CohortStatus.Finished;

        foreach (var enr in enrollments)
        {
            if (certDict.ContainsKey(enr.StudentId)) continue; // Artıq aktiv sertifikatı var

            var records = cohort.AttendanceRecords.Where(r => r.StudentId == enr.StudentId && !r.IsDeleted).ToList();
            var absents = records.Count(r => r.Status == AttendanceStatus.Absent);
            var lates = records.Count(r => r.Status == AttendanceStatus.Late);
            var ratio = cohort.LateToAbsenceRatio > 0 ? cohort.LateToAbsenceRatio : 3;
            var effectiveAbsences = absents + (lates / ratio);

            var score = enr.OfficialFinalScore ?? 0m;
            var eval = _eligibilityPolicy.Evaluate(enr, score, effectiveAbsences, cohort.MaxAbsenceLimit, isFinished);

            if (eval.Result == CertificateEligibilityResult.Diploma || eval.Result == CertificateEligibilityResult.Attendance)
            {
                var certType = eval.Result == CertificateEligibilityResult.Diploma ? CertificateType.Diploma : CertificateType.Attendance;
                var studentName = userDict.TryGetValue(enr.StudentId, out var s) ? s.FullName : "Məzun";
                var prefix = certType == CertificateType.Diploma ? "PRAGMA-DIP" : "PRAGMA-ATT";

                var randomHex10 = GenerateRandomHex(5); // 10 hex characters
                var verifySecret32 = GenerateRandomHex(16); // 32 hex characters
                var certCode = $"{prefix}-{DateTime.UtcNow.Year}-{randomHex10}";

                var certificate = new Certificate
                {
                    StudentId = enr.StudentId,
                    CourseId = cohort.CourseId,
                    CohortId = cohortId,
                    Type = certType,
                    CertificateCode = certCode,
                    VerificationCode = verifySecret32,
                    StudentFullName = studentName,
                    CourseTitle = cohort.Course?.Title ?? cohort.Name,
                    GradePercentage = (double)eval.OfficialGrade,
                    IssuedAtUtc = DateTime.UtcNow
                };

                _context.Certificates.Add(certificate);
                issuedCount++;
                issuedCertificates.Add((enr.StudentId, certCode, certType));
            }
        }

        await _context.SaveChangesAsync(cancellationToken);

        if (_notificationService != null && issuedCertificates.Count > 0)
        {
            var notifDtos = issuedCertificates.Select(item =>
            {
                var docType = item.Type == CertificateType.Diploma ? "Diplomunuz" : "İştirak Sertifikatınız";
                return new CreateNotificationDto(
                    UserId: item.StudentId,
                    Title: $"Təbriklər! {docType} Hazırdır",
                    Message: $"{cohort.Name} qrupu üzrə {docType.ToLowerInvariant()} tərtib edildi. Doğrulama kodu: {item.Code}.",
                    Type: NotificationType.CertificateReady,
                    TargetUrl: $"/verify/{item.Code}"
                );
            }).ToList();

            await _notificationService.CreateNotificationsAsync(notifDtos, cancellationToken);
        }

        if (_completionMailer != null)
        {
            foreach (var item in issuedCertificates)
                await _completionMailer.SendOnceAsync(item.StudentId, cohort.CourseId, item.Code, item.Type, cancellationToken);
        }

        return Result<int>.Success(issuedCount);
    }

    public async Task<Result<bool>> RevokeCertificateAsync(
        string code,
        string reason,
        Guid adminUserId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result<bool>.Failure(Error.Validation("Certificate.RevokeReasonRequired", "Sertifikatın ləğv edilmə səbəbi qeyd olunmalıdır."));
        }

        var cert = await _context.Certificates
            .FirstOrDefaultAsync(c => (c.CertificateCode == code || c.VerificationCode == code) && !c.IsDeleted, cancellationToken);

        if (cert == null)
        {
            return Result<bool>.Failure(Error.NotFound("Certificate.NotFound", "Sertifikat tapılmadı."));
        }

        cert.IsRevoked = true;
        cert.RevokedReason = reason.Trim();
        cert.RevokedAtUtc = DateTime.UtcNow;

        await _auditLog.LogAsync(
            userId: adminUserId,
            userEmail: "Admin",
            action: "CertificateRevoked",
            entityName: nameof(Certificate),
            entityId: cert.Id.ToString(),
            details: $"Sertifikat ({cert.CertificateCode}) ləğv edildi. Səbəb: {reason.Trim()}",
            cancellationToken: cancellationToken
        );

        await _context.SaveChangesAsync(cancellationToken);
        return Result<bool>.Success(true);
    }

    public async Task<PagedResult<CertificateAdminListItemDto>> GetCertificatesAsync(
        string? search = null,
        bool? isRevoked = null,
        int pageNumber = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var effectivePageNumber = Math.Max(1, pageNumber);
        var effectivePageSize = Math.Clamp(pageSize, 1, 100);

        var query = _context.Certificates
            .AsNoTracking()
            .Include(c => c.Cohort)
            .Where(c => !c.IsDeleted);

        if (isRevoked.HasValue)
        {
            query = query.Where(c => c.IsRevoked == isRevoked.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            query = query.Where(c =>
                c.CertificateCode.Contains(s) ||
                c.StudentFullName.Contains(s) ||
                c.CourseTitle.Contains(s));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var rawItems = await query
            .OrderByDescending(c => c.IssuedAtUtc)
            .Skip((effectivePageNumber - 1) * effectivePageSize)
            .Take(effectivePageSize)
            .Select(c => new
            {
                c.Id,
                c.StudentId,
                c.CertificateCode,
                c.StudentFullName,
                c.CourseTitle,
                CohortName = c.Cohort != null ? c.Cohort.Name : null,
                c.Type,
                c.IssuedAtUtc,
                c.IsRevoked,
                c.RevokedReason,
                c.RevokedAtUtc
            })
            .ToListAsync(cancellationToken);

        var studentIds = rawItems.Select(x => x.StudentId).Distinct().ToList();
        var userDict = await _userLookup.GetUsersByIdsAsync(studentIds, cancellationToken);

        var items = rawItems.Select(c => new CertificateAdminListItemDto(
            c.Id,
            c.CertificateCode,
            c.StudentFullName,
            userDict.TryGetValue(c.StudentId, out var u) ? u.Email : string.Empty,
            c.CourseTitle,
            c.CohortName,
            c.Type,
            c.IssuedAtUtc,
            c.IsRevoked,
            c.RevokedReason,
            c.RevokedAtUtc
        )).ToList();

        return new PagedResult<CertificateAdminListItemDto>(items, totalCount, effectivePageNumber, effectivePageSize);
    }

    private static CertificateDto MapToDto(Certificate cert, string instructorName, string publicBaseUrl)
    {
        return new CertificateDto(
            cert.Id,
            cert.CourseId,
            cert.CohortId,
            cert.Type,
            cert.CertificateCode,
            cert.VerificationCode,
            cert.StudentFullName,
            cert.CourseTitle,
            instructorName,
            cert.GradePercentage,
            cert.IssuedAtUtc,
            $"{publicBaseUrl}/verify/{cert.VerificationCode}",
            cert.IsRevoked,
            cert.RevokedReason
        );
    }
}
