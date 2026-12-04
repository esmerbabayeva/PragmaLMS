using Microsoft.AspNetCore.Identity;

namespace Pragma.Infrastructure.Identity;

/// <summary>
/// Sistem istifadəçisi üçün ASP.NET Identity modeli (Guid açarlı).
/// </summary>
public class ApplicationUser : IdentityUser<Guid>
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? ProfilePictureUrl { get; set; }
    public string? AvatarUrl
    {
        get => ProfilePictureUrl;
        set => ProfilePictureUrl = value;
    }

    public bool IsActive { get; set; } = true;

    // Legacy persisted flag retained only for schema compatibility; active Pro status is computed from ProExpiresAtUtc.
    public bool IsPro { get; set; } = false;
    public DateTime? ProExpiresAtUtc { get; set; }
    public bool AutoRenew { get; set; } = false;

    public bool IsProActive => IsProActiveAt(DateTime.UtcNow);

    public bool IsProActiveAt(DateTime utcNow) =>
        ProExpiresAtUtc.HasValue && ProExpiresAtUtc.Value > utcNow;

    public DateTime ExtendPro(int days, DateTime nowUtc, bool enableAutoRenew = true)
    {
        var start = ProExpiresAtUtc.HasValue && ProExpiresAtUtc.Value > nowUtc ? ProExpiresAtUtc.Value : nowUtc;
        ProExpiresAtUtc = start.AddDays(days);
        if (enableAutoRenew) AutoRenew = true;
        UpdatedAtUtc = nowUtc;
        return ProExpiresAtUtc.Value;
    }

    public DateTime ExtendProMonths(int months, DateTime nowUtc, bool enableAutoRenew = true)
    {
        var start = ProExpiresAtUtc.HasValue && ProExpiresAtUtc.Value > nowUtc ? ProExpiresAtUtc.Value : nowUtc;
        ProExpiresAtUtc = start.AddMonths(months);
        if (enableAutoRenew) AutoRenew = true;
        UpdatedAtUtc = nowUtc;
        return ProExpiresAtUtc.Value;
    }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAtUtc { get; set; }
    public bool IsDeleted { get; set; } = false;

    // P1: Profil genislenme - Ayarlar
    public string? Bio { get; set; }                 // max 500 chars
    public string? PreferredLanguage { get; set; }   // "az" | "en" | "ru"
    public string? ThemePreference { get; set; } = "system"; // "light" | "dark" | "system"
    public string? PendingEmail { get; set; }        // max 256 chars, confirmed on email link
    public string? AvatarPath { get; set; }          // server-generated GUID + ext

    // P2: Bildiriş, Öyrənmə və Məxfilik üstünlükləri
    public bool NotifyAnnouncements { get; set; } = true;
    public bool NotifyGradesAndReviews { get; set; } = true;
    public int DailyGoalMinutes { get; set; } = 30;
    public bool AutoPlayNextLesson { get; set; } = false;
    public decimal DefaultPlaybackSpeed { get; set; } = 1.0m;
    public bool IsProfilePublic { get; set; } = true;
    public bool ShowProgressOnProfile { get; set; } = true;

    // İctimai qeydiyyatla gələn Instructor admin təsdiqinə qədər kurs yarada bilmir
    public bool IsPendingInstructorApproval { get; set; }

    public string FullName => $"{FirstName} {LastName}".Trim();
}
