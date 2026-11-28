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
    public bool IsPro { get; set; } = false;
    public DateTime? ProExpiresAtUtc { get; set; }

    public bool IsProActive => IsPro && (!ProExpiresAtUtc.HasValue || ProExpiresAtUtc.Value > DateTime.UtcNow);

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAtUtc { get; set; }
    public bool IsDeleted { get; set; } = false;

    // P1: Profil genislenme - Ayarlar
    public string? Bio { get; set; }                 // max 500 chars
    public string? PreferredLanguage { get; set; }   // "az" | "en" | "ru"
    public string? ThemePreference { get; set; }     // "light" | "dark" | "system"
    public string? PendingEmail { get; set; }        // max 256 chars, confirmed on email link
    public string? AvatarPath { get; set; }          // server-generated GUID + ext

    public string FullName => $"{FirstName} {LastName}".Trim();
}
