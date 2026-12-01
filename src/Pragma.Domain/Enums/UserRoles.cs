namespace Pragma.Domain.Enums;

/// <summary>
/// Sistemdə mövcud olan əsas istifadəçi rolları.
/// </summary>
public static class UserRoles
{
    public const string Admin = "Admin";
    public const string Moderator = "Moderator";
    public const string Instructor = "Instructor";
    public const string Teacher = "Teacher";
    public const string Student = "Student";

    public static readonly IReadOnlyList<string> All = [Admin, Moderator, Instructor, Teacher, Student];

    /// <summary>
    /// İctimai qeydiyyatda seçilə bilən rollar (boş dəyər Student sayılır). Instructor admin təsdiqinə qədər gözləmədə qalır.
    /// </summary>
    public static bool IsPublicRegistrationRole(string? role) =>
        string.IsNullOrWhiteSpace(role)
        || string.Equals(role, Student, StringComparison.OrdinalIgnoreCase)
        || string.Equals(role, Instructor, StringComparison.OrdinalIgnoreCase);
}
