using System.Text.Json.Serialization;
using Pragma.Domain.Enums;

namespace Pragma.Application.DTOs.Certificates;

public record CertificateDto(
    Guid Id,
    Guid CourseId,
    Guid? CohortId,
    CertificateType Type,
    string CertificateCode,
    string VerificationCode,
    string StudentFullName,
    string CourseTitle,
    string InstructorName,
    double GradePercentage,
    DateTime IssuedAtUtc,
    string VerificationUrl,
    bool IsRevoked = false,
    string? RevokedReason = null
);

public record CertificateVerificationDto(
    bool IsValid,
    bool IsRevoked,
    string? RevokedReason,
    DateTime? RevokedAtUtc,
    CertificateType? Type,
    string? CertificateCode,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? VerificationCode,
    string? StudentFullName,
    string? CourseTitle,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    double? GradePercentage,
    DateTime? IssuedAtUtc,
    string Message
);

public record CohortStudentEligibilityDto(
    Guid StudentId,
    string FullName,
    string Email,
    string Status,
    decimal OfficialScore,
    bool IsProvisional,
    int EffectiveAbsences,
    bool FinalNotSubmitted,
    string? FinalSubmissionUrl,
    DateTime? FinalSubmittedAtUtc,
    CertificateType? RecommendedType,
    string Reason
);

public record RevokeCertificateDto(
    string Reason
);

public record CertificateFileResult(
    byte[] Content,
    string ContentType,
    string FileName
);

public record CertificateAdminListItemDto(
    Guid Id,
    string CertificateCode,
    string StudentName,
    string StudentEmail,
    string CourseTitle,
    string? CohortName,
    CertificateType Type,
    DateTime IssueDate,
    bool IsRevoked,
    string? RevocationReason,
    DateTime? RevocationDate
);
