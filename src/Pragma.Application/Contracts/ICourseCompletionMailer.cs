using Pragma.Domain.Enums;

namespace Pragma.Application.Contracts;

public interface ICourseCompletionMailer
{
    /// <summary>Kurs tamamlandıqda təbrik məktubunu bir dəfə göndərir. SMTP xətası istisna atmır.</summary>
    Task<bool> SendOnceAsync(Guid studentId, Guid courseId, string? certificateCode, CertificateType? certificateType, CancellationToken ct = default);
}
