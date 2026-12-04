using System.ComponentModel.DataAnnotations;
using Pragma.Admin.Services;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Admin;
using Pragma.Application.DTOs.Announcements;
using Pragma.Application.DTOs.Categories;
using Pragma.Application.DTOs.Certificates;
using Pragma.Application.DTOs.Cohorts;
using Pragma.Application.DTOs.Courses;
using Pragma.Application.DTOs.Gamification;
using Pragma.Domain.Enums;

namespace Pragma.Admin.Models;

public class LoginViewModel
{
    [Required(ErrorMessage = "Email daxil edilməlidir")]
    [EmailAddress(ErrorMessage = "Düzgün email formatı daxil edin")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Şifrə daxil edilməlidir")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    public string? ErrorMessage { get; set; }

    public int? LockoutSecondsRemaining { get; set; }
}

public class DashboardViewModel
{
    public int TotalCourses { get; set; }
    public int PublishedCourses { get; set; }
    public int TotalCategories { get; set; }
    public int TotalUsers { get; set; }
    public int TotalStudents { get; set; }
    public int TotalTeachers { get; set; }
    public int TotalInstructors { get; set; }
    public int TotalEnrollments { get; set; }
    public int TotalCompletedCourses { get; set; }
    public decimal AverageScore { get; set; }
    public IReadOnlyList<CourseSummaryDto> RecentCourses { get; set; } = [];
    public IReadOnlyList<LeaderboardEntryDto> TopStudents { get; set; } = [];
}

public class CategoryListViewModel
{
    public IReadOnlyList<CategoryDto> Categories { get; set; } = [];
    public CreateCategoryViewModel NewCategory { get; set; } = new();
}

public class CreateCategoryViewModel
{
    [Required(ErrorMessage = "Kateqoriya adı (AZ) mütləqdir")]
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    public string? NameEn { get; set; }
    public string? DescriptionEn { get; set; }

    public string? NameRu { get; set; }
    public string? DescriptionRu { get; set; }

    public string? IconName { get; set; }
    public int SortOrder { get; set; } = 1;
}

public class CourseListViewModel
{
    public PagedResult<CourseSummaryDto> Courses { get; set; } = new([], 0, 1, 50);
    public IReadOnlyList<CategoryDto> Categories { get; set; } = [];
    public CreateCourseViewModel NewCourse { get; set; } = new();
    public string? Search { get; set; }
}

public class CreateCourseViewModel
{
    [Required(ErrorMessage = "Kurs başlığı (AZ) mütləqdir")]
    public string Title { get; set; } = string.Empty;
    public string? ShortDescription { get; set; }
    public string? Description { get; set; }

    public string? TitleEn { get; set; }
    public string? ShortDescriptionEn { get; set; }
    public string? DescriptionEn { get; set; }

    public string? TitleRu { get; set; }
    public string? ShortDescriptionRu { get; set; }
    public string? DescriptionRu { get; set; }

    public decimal Price { get; set; }
    public bool IsFree { get; set; } = true;
    public CourseLevel Level { get; set; } = CourseLevel.Beginner;

    [Required(ErrorMessage = "Kateqoriya seçilməlidir")]
    public Guid CategoryId { get; set; }

    public string? ThumbnailUrl { get; set; }
}

public class EditCourseViewModel
{
    public Guid Id { get; set; }

    [Required(ErrorMessage = "Kurs başlığı (AZ) mütləqdir.")]
    [MaxLength(200, ErrorMessage = "Kurs başlığı 200 simvoldan çox ola bilməz.")]
    public string Title { get; set; } = string.Empty;

    [MaxLength(500, ErrorMessage = "Qısa təsvir 500 simvoldan çox ola bilməz.")]
    public string? ShortDescription { get; set; }
    public string? Description { get; set; }

    public string? TitleEn { get; set; }
    public string? ShortDescriptionEn { get; set; }
    public string? DescriptionEn { get; set; }

    public string? TitleRu { get; set; }
    public string? ShortDescriptionRu { get; set; }
    public string? DescriptionRu { get; set; }

    [Range(0, double.MaxValue, ErrorMessage = "Qiymət mənfi ola bilməz.")]
    public decimal Price { get; set; }
    public bool IsFree { get; set; }
    public CourseLevel Level { get; set; } = CourseLevel.Beginner;

    [Required(ErrorMessage = "Kateqoriya seçilməlidir.")]
    public Guid CategoryId { get; set; }

    public string? ThumbnailUrl { get; set; }
    public CourseStatus Status { get; set; }
    public DeliveryMode DeliveryMode { get; set; }
    public bool IsPro { get; set; }

    public bool IsPublishedOrHasActiveCohorts { get; set; }
    public string? EditWarningMessage { get; set; }
}

// ==========================================
// KOHORT VİEW MODELLƏRİ
// ==========================================

public class CohortListViewModel
{
    public PagedResult<CohortSummaryDto> Cohorts { get; set; } = new([], 0, 1, 50);
    public IReadOnlyCollection<CourseSummaryDto> Courses { get; set; } = [];
    public Guid? CourseId { get; set; }
    public CohortStatus? Status { get; set; }
}

public class CreateCohortViewModel
{
    [Required(ErrorMessage = "Kohort adı mütləqdir")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Kurs seçilməlidir")]
    public Guid CourseId { get; set; }

    [Required(ErrorMessage = "Müəllim seçilməlidir")]
    public Guid TeacherId { get; set; }

    [Required(ErrorMessage = "Başlama tarixi mütləqdir")]
    [DataType(DataType.Date)]
    public DateTime StartDate { get; set; } = DateTime.UtcNow.Date;

    [DataType(DataType.Date)]
    public DateTime? EndDate { get; set; } = DateTime.UtcNow.AddMonths(3).Date;

    [Range(1, 30, ErrorMessage = "Maksimum qayıb limiti 1 ilə 30 arasında olmalıdır")]
    public int MaxAbsenceLimit { get; set; } = 6;

    [Range(1, 10, ErrorMessage = "Gecikmə/qayıb nisbəti 1 ilə 10 arasında olmalıdır")]
    public int LateToAbsenceRatio { get; set; } = 3;

    [Range(0, 100, ErrorMessage = "Quiz çəkisi 0-100 arasında olmalıdır")]
    public decimal QuizWeight { get; set; } = 30m;

    [Range(0, 100, ErrorMessage = "Mini layihə çəkisi 0-100 arasında olmalıdır")]
    public decimal MiniProjectWeight { get; set; } = 30m;

    [Range(0, 100, ErrorMessage = "Final layihə çəkisi 0-100 arasında olmalıdır")]
    public decimal FinalWeight { get; set; } = 40m;
}

public class CohortDetailViewModel
{
    public CohortDetailDto Cohort { get; set; } = null!;
    public IReadOnlyCollection<CohortStudentDto> Students { get; set; } = [];
    public EnrollStudentViewModel NewEnrollment { get; set; } = new();
    public AdjustGradeViewModel AdjustGrade { get; set; } = new();
}

public class CohortCertificatesViewModel
{
    public CohortDetailDto Cohort { get; set; } = null!;
    public IReadOnlyCollection<CohortStudentEligibilityDto>? Eligibility { get; set; }
    public string? EligibilityError { get; set; }
}

public class EnrollStudentViewModel
{
    [Required(ErrorMessage = "Tələbə ID-si mütləqdir")]
    public Guid StudentId { get; set; }
}

public class AdjustGradeViewModel
{
    public Guid CohortId { get; set; }

    [Required(ErrorMessage = "Qeydiyyat (Enrollment) ID-si mütləqdir")]
    public Guid EnrollmentId { get; set; }

    public decimal? MiniProjectGrade { get; set; }
    public decimal? FinalGrade { get; set; }

    [Required(ErrorMessage = "Düzəliş səbəbi audit üçün mütləq qeyd edilməlidir")]
    [StringLength(500, MinimumLength = 5, ErrorMessage = "Səbəb 5 ilə 500 simvol arasında olmalıdır")]
    public string Reason { get; set; } = string.Empty;
}

// ==========================================
// SERTİFİKAT VİEW MODELLƏRİ
// ==========================================

public class CertificateListViewModel
{
    public PagedResult<CertificateAdminListItemDto> Certificates { get; set; } = new([], 0, 1, 20);
    public string? Search { get; set; }
    public bool? IsRevoked { get; set; }
}

public class RevokeCertificateViewModel
{
    [Required]
    public string CertificateCode { get; set; } = string.Empty;

    [Required(ErrorMessage = "Ləğvetmə səbəbi mütləqdir")]
    [StringLength(500, MinimumLength = 5, ErrorMessage = "Səbəb 5 ilə 500 simvol arasında olmalıdır")]
    public string Reason { get; set; } = string.Empty;
}

// ==========================================
// İSTİFADƏÇİ VƏ AUDİT VİEW MODELLƏRİ
// ==========================================

public class UserListViewModel
{
    public PagedResult<AdminUserListItemDto> Users { get; set; } = new([], 0, 1, 20);
    public string? Search { get; set; }
    public string? Role { get; set; }
    public CreateUserViewModel NewUser { get; set; } = new();
    public CreateStaffUserViewModel NewStaff { get; set; } = new();
}

public class CreateStaffUserViewModel
{
    [Required(ErrorMessage = "Ad və Soyad mütləqdir")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email mütləqdir")]
    [EmailAddress(ErrorMessage = "Düzgün email formatı daxil edin")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Rol seçilməlidir")]
    public string Role { get; set; } = "Teacher";
}

public class UserDetailsViewModel
{
    public required AdminUserDetailDto User { get; set; }
}

public class CreateUserViewModel
{
    [Required(ErrorMessage = "Email mütləqdir")]
    [EmailAddress(ErrorMessage = "Düzgün email formatı daxil edin")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Ad və Soyad mütləqdir")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "İlkin şifrə mütləqdir")]
    [StringLength(100, MinimumLength = 6, ErrorMessage = "Şifrə minimum 6 simvol olmalıdır")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "İlkin rol seçilməlidir")]
    public string Role { get; set; } = "Student";
}

public class EditUserRolesViewModel
{
    public Guid UserId { get; set; }
    public string UserEmail { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public List<string> SelectedRoles { get; set; } = [];
}

public class AuditLogListViewModel
{
    public PagedResult<AuditLogDto> Logs { get; set; } = new([], 0, 1, 20);
    public string? Action { get; set; }
    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }
    public string? User { get; set; }
    public string? DateRangeError { get; set; }
}

public class AnnouncementListViewModel
{
    public PagedResult<AnnouncementDto> Announcements { get; set; } = new([], 0, 1, 20);
    public IReadOnlyCollection<CohortSummaryDto> Cohorts { get; set; } = [];
    public Guid? CohortId { get; set; }
}

public class CreateAnnouncementViewModel
{
    [Required(ErrorMessage = "Elan başlığı mütləq daxil edilməlidir.")]
    [MaxLength(200, ErrorMessage = "Başlıq 200 simvoldan çox ola bilməz.")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "Elan mətni mütləq daxil edilməlidir.")]
    [MaxLength(4000, ErrorMessage = "Mətn 4000 simvoldan çox ola bilməz.")]
    public string Content { get; set; } = string.Empty;

    public string Scope { get; set; } = "Global";
    public Guid? CohortId { get; set; }
    public bool IsPinned { get; set; }
}

public class EditCohortViewModel
{
    public Guid Id { get; set; }

    [Required(ErrorMessage = "Kohort adı mütləq daxil edilməlidir.")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Müəllim mütləq seçilməlidir.")]
    public Guid TeacherId { get; set; }

    [Required(ErrorMessage = "Başlama tarixi mütləq daxil edilməlidir.")]
    public DateTime StartDate { get; set; }

    public DateTime? EndDate { get; set; }

    [Range(1, 1000)]
    public double TotalHours { get; set; } = 80;

    [Range(0, 100)]
    public decimal QuizWeight { get; set; } = 30;

    [Range(0, 100)]
    public decimal MiniProjectWeight { get; set; } = 30;

    [Range(0, 100)]
    public decimal FinalWeight { get; set; } = 40;

    [Range(1, 50)]
    public int MaxAbsenceLimit { get; set; } = 6;

    [Range(1, 10)]
    public int LateToAbsenceRatio { get; set; } = 3;

    public CohortStatus Status { get; set; } = CohortStatus.Upcoming;
}

public class ReinstateStudentViewModel
{
    public Guid CohortId { get; set; }
    public Guid StudentId { get; set; }

    [Required(ErrorMessage = "Bərpa səbəbi mütləq daxil edilməlidir.")]
    public string Reason { get; set; } = string.Empty;
}

public class AdjustAttendanceViewModel
{
    public Guid CohortId { get; set; }
    public Guid StudentId { get; set; }
    public DateOnly Date { get; set; }
    public AttendanceStatus Status { get; set; } = AttendanceStatus.Present;
    public string? Reason { get; set; }
}

public class EditCategoryViewModel
{
    public Guid Id { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? IconName { get; set; }
    public int SortOrder { get; set; }
    public string? NameEn { get; set; }
    public string? DescriptionEn { get; set; }
    public string? NameRu { get; set; }
    public string? DescriptionRu { get; set; }
}

// ==========================================
// PROFİLİM (ACCOUNT) VİEW MODELLƏRİ
// ==========================================

public class AdminProfileViewModel
{
    public AdminAccountProfileDto? Profile { get; set; }
    public AdminUpdateProfileViewModel UpdateProfile { get; set; } = new();
    public AdminChangePasswordViewModel ChangePassword { get; set; } = new();
    public string ActiveTab { get; set; } = "profile";
}

public class AdminUpdateProfileViewModel
{
    [Required(ErrorMessage = "Ad mütləq daxil edilməlidir")]
    [MaxLength(50, ErrorMessage = "Ad 50 simvoldan çox ola bilməz")]
    public string? FirstName { get; set; }

    [Required(ErrorMessage = "Soyad mütləq daxil edilməlidir")]
    [MaxLength(50, ErrorMessage = "Soyad 50 simvoldan çox ola bilməz")]
    public string? LastName { get; set; }

    [MaxLength(30, ErrorMessage = "Telefon nömrəsi 30 simvoldan çox ola bilməz")]
    public string? PhoneNumber { get; set; }

    [MaxLength(500, ErrorMessage = "Bio 500 simvoldan çox ola bilməz")]
    public string? Bio { get; set; }
}

public class AdminChangePasswordViewModel
{
    [Required(ErrorMessage = "Cari şifrə mütləq daxil edilməlidir")]
    [DataType(DataType.Password)]
    public string? CurrentPassword { get; set; }

    [Required(ErrorMessage = PasswordPolicy.MessageRequired)]
    [MinLength(PasswordPolicy.RequiredLength, ErrorMessage = PasswordPolicy.MessageMinLength)]
    [RegularExpression(@"^(?=.*[A-Z])(?=.*[a-z])(?=.*[0-9])(?=.*[^a-zA-Z0-9]).{8,}$",
        ErrorMessage = "Şifrə ən azı 8 simvol, 1 böyük hərf, 1 kiçik hərf, 1 rəqəm və 1 xüsusi simvoldan ibarət olmalıdır.")]
    [DataType(DataType.Password)]
    public string? NewPassword { get; set; }

    [Required(ErrorMessage = "Şifrənin təkrarı mütləq daxil edilməlidir")]
    [Compare(nameof(NewPassword), ErrorMessage = "Təkrar şifrə əsas şifrə ilə eyni olmalıdır")]
    [DataType(DataType.Password)]
    public string? ConfirmNewPassword { get; set; }
}
