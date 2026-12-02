using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Pragma.Application.Contracts;
using Pragma.Domain.Enums;

namespace Pragma.Application.Services;

public record CourseCompletionEmail(string Subject, string HtmlBody);

public class CourseCompletionMailer : ICourseCompletionMailer
{
    private const string DefaultBaseUrl = "https://pragma.edu.az";

    private readonly IAppDbContext _context;
    private readonly IUserLookupService _userLookup;
    private readonly IEmailSender _emailSender;
    private readonly ICertificatePublicSettings? _publicSettings;
    private readonly ILogger<CourseCompletionMailer> _logger;

    public CourseCompletionMailer(
        IAppDbContext context,
        IUserLookupService userLookup,
        IEmailSender emailSender,
        ICertificatePublicSettings? publicSettings = null,
        ILogger<CourseCompletionMailer>? logger = null)
    {
        _context = context;
        _userLookup = userLookup;
        _emailSender = emailSender;
        _publicSettings = publicSettings;
        _logger = logger ?? NullLogger<CourseCompletionMailer>.Instance;
    }

    public async Task<bool> SendOnceAsync(Guid studentId, Guid courseId, string? certificateCode, CertificateType? certificateType, CancellationToken ct = default)
    {
        var enrollment = await _context.Enrollments
            .FirstOrDefaultAsync(e => e.StudentId == studentId && e.CourseId == courseId && !e.IsDeleted, ct);
        if (enrollment == null || enrollment.CompletionEmailSentUtc.HasValue)
            return false;

        var course = await _context.Courses.AsNoTracking()
            .Where(c => c.Id == courseId)
            .Select(c => new { c.Title, c.DeliveryMode })
            .FirstOrDefaultAsync(ct);
        var student = await _userLookup.GetUserByIdAsync(studentId, ct);
        if (course == null || student == null || string.IsNullOrWhiteSpace(student.Email))
            return false;

        var baseUrl = (_publicSettings?.GetPublicBaseUrl() ?? DefaultBaseUrl).TrimEnd('/');
        var email = Build(student.PreferredLanguage, student.FullName, course.Title, course.DeliveryMode, certificateType, certificateCode, baseUrl);

        try
        {
            await _emailSender.SendAsync(student.Email, email.Subject, email.HtmlBody, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Course completion email failed for student {StudentId}, course {CourseId}: {ErrorType}", studentId, courseId, ex.GetType().Name);
            return false;
        }

        enrollment.CompletionEmailSentUtc = DateTime.UtcNow;
        enrollment.MarkUpdated();
        await _context.SaveChangesAsync(ct);
        return true;
    }

    public static CourseCompletionEmail Build(string? language, string studentName, string courseTitle, DeliveryMode mode, CertificateType? type, string? certificateCode, string baseUrl)
    {
        var lang = (language ?? "az").Trim().ToLowerInvariant();
        var t = lang switch
        {
            "en" => new Texts("Congratulations! You completed \"{0}\"", "Congratulations, {0}!", "You have successfully completed the course <strong>{0}</strong>.",
                "Document type", "Diploma", "Certificate of attendance", "Course completion certificate", "Verify certificate", "You can download your certificate in Pragma LMS.", "Pragma LMS team"),
            "ru" => new Texts("Поздравляем! Курс «{0}» завершён", "Поздравляем, {0}!", "Вы успешно завершили курс <strong>{0}</strong>.",
                "Тип документа", "Диплом", "Сертификат об участии", "Сертификат о прохождении курса", "Проверить сертификат", "Сертификат можно скачать в Pragma LMS.", "Команда Pragma LMS"),
            _ => new Texts("Təbriklər! «{0}» kursunu tamamladınız", "Təbriklər, {0}!", "<strong>{0}</strong> kursunu uğurla tamamladınız.",
                "Sənəd növü", "Diplom", "Dərsdə iştirak sertifikatı", "Kurs tamamlama sertifikatı", "Sertifikatı doğrula", "Sertifikatınızı Pragma LMS-də yükləyə bilərsiniz.", "Pragma LMS komandası")
        };

        var safeName = WebUtility.HtmlEncode(studentName);
        var safeCourse = WebUtility.HtmlEncode(courseTitle);
        var typeLabel = mode == DeliveryMode.SelfPaced || type == null
            ? t.Completion
            : type == CertificateType.Diploma ? t.Diploma : t.Attendance;

        var certificateBlock = string.IsNullOrWhiteSpace(certificateCode)
            ? $"<p>{t.Download}</p>"
            : $"<p><a href=\"{baseUrl}/verify/{Uri.EscapeDataString(certificateCode)}\">{t.Verify}: {baseUrl}/verify/{WebUtility.HtmlEncode(certificateCode)}</a></p>";

        var body =
            $"<p>{string.Format(t.Greeting, safeName)}</p>" +
            $"<p>{string.Format(t.Completed, safeCourse)}</p>" +
            $"<p>{t.TypeCaption}: <strong>{typeLabel}</strong></p>" +
            certificateBlock +
            $"<p>{t.Signature}</p>";

        return new CourseCompletionEmail(string.Format(t.Subject, courseTitle), body);
    }

    private sealed record Texts(
        string Subject, string Greeting, string Completed, string TypeCaption,
        string Diploma, string Attendance, string Completion, string Verify, string Download, string Signature);
}
