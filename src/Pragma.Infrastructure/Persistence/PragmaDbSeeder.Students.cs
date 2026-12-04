using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pragma.Domain.Enums;
using Pragma.Domain.Entities;
using Pragma.Infrastructure.Identity;

namespace Pragma.Infrastructure.Persistence;

public static partial class PragmaDbSeeder
{
    public const string DemoStudentEmail = "aytac@pragma.edu.az";
    public const string DemoStudentFullName = "Aytac Fətəliyeva";
    public const string DemoDiplomaVerificationCode = "diploma-aytac-2026-verified";

    private const string LegacyDiplomaVerificationCode = "diploma-esmer-2026-verified";

    private static readonly (string OldEmail, string NewEmail)[] LegacyStudentEmails =
    [
        ("student@pragma.edu.az", DemoStudentEmail),
        ("live.student@pragma.edu.az", LiveDemoStudentEmail)
    ];

    private sealed record SeedEnrollment(Func<Course[], Course> Pick, double Progress, bool Completed);

    private sealed record SeedStudent(
        string Email, string FirstName, string LastName, int Streak, int Xp,
        SeedEnrollment[] Enrollments, Func<Course[], Course> ReviewCourse, int Rating, string Review);

    private static readonly SeedStudent[] RosterStudents =
    [
        new("rustem@pragma.edu.az", "Rüstəm", "Babayev", 3, 90,
            [new(c => c[0], 60.0, false), new(c => c[2], 30.0, false)],
            c => c[0], 5, "Onion qatlarının ayrılması ilk dəfə bu kursda tam aydın oldu."),
        new("sabina@pragma.edu.az", "Sabina", "Salmanova", 9, 260,
            [new(c => c[1], 100.0, true), new(c => c[2], 50.0, false)],
            c => c[1], 5, "Alpine.js ilə kiçik, amma tam işlək interfeys qurmağı öyrəndim."),
        new("xumar@pragma.edu.az", "Xumar", "Osmanova", 2, 60,
            [new(c => c[1], 70.0, false), new(c => c[0], 20.0, false)],
            c => c[1], 4, "Tailwind dark mode bölməsi çox faydalı idi, daha çox praktika olsa yaxşı olar."),
        new("fuad@pragma.edu.az", "Fuad", "Ələkbərli", 4, 120,
            [new(c => c[2], 100.0, true), new(c => c[0], 40.0, false)],
            c => c[2], 5, "Prompt injection mövzusu real layihədə lazım olan şeyləri göstərdi.")
    ];

    private static async Task RenameLegacyStudentAccountsAsync(UserManager<ApplicationUser> userManager)
    {
        foreach (var (oldEmail, newEmail) in LegacyStudentEmails)
        {
            var user = await userManager.FindByEmailAsync(oldEmail);
            if (user == null || await userManager.FindByEmailAsync(newEmail) != null)
                continue;

            user.Email = newEmail;
            user.UserName = newEmail;
            await userManager.UpdateAsync(user);
        }
    }

    private static async Task SyncDemoStudentCertificatesAsync(AppDbContext context, Guid studentId)
    {
        var certificates = await context.Certificates
            .Where(c => c.StudentId == studentId && (c.StudentFullName != DemoStudentFullName || c.VerificationCode == LegacyDiplomaVerificationCode))
            .ToListAsync();

        foreach (var certificate in certificates)
        {
            certificate.StudentFullName = DemoStudentFullName;
            if (certificate.VerificationCode == LegacyDiplomaVerificationCode)
                certificate.VerificationCode = DemoDiplomaVerificationCode;
        }

        if (certificates.Count > 0)
            await context.SaveChangesAsync();
    }

    private static async Task SeedRosterStudentsAsync(
        AppDbContext context,
        UserManager<ApplicationUser> userManager,
        string password,
        Course[] courses,
        ILogger logger)
    {
        var reviews = new List<(Guid CourseId, Guid StudentId, int Rating, string Comment)>();
        foreach (var seed in RosterStudents)
        {
            var student = await EnsureUserAsync(userManager, seed.Email, password, seed.FirstName, seed.LastName, UserRoles.Student, logger);
            if (string.IsNullOrEmpty(student.SecurityStamp))
                continue;

            foreach (var enrollment in seed.Enrollments)
                await EnsureEnrollmentAsync(context, enrollment.Pick(courses).Id, student.Id, enrollment.Progress, enrollment.Completed);

            await EnsureUserStreakAsync(context, student.Id, streak: seed.Streak, longest: seed.Streak, xp: seed.Xp);
            await EnsureUserBadgeAsync(context, student.Id, "FIRST_LESSON", "İlk Addım", "İlk dərsi uğurla tamamladınız", "rocket-launch");
            reviews.Add((seed.ReviewCourse(courses).Id, student.Id, seed.Rating, seed.Review));
        }

        await context.SaveChangesAsync();
        await SeedReviewsAsync(context, reviews);
    }
}
