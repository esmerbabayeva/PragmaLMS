using Microsoft.EntityFrameworkCore;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Domain.Entities;

namespace Pragma.Application.Services;

internal static class CohortHostAccess
{
    public static async Task<bool> CanHostAsync(
        IAppDbContext context,
        IUserLookupService? userLookup,
        Cohort cohort,
        Guid userId,
        bool isInstructor,
        CancellationToken ct)
    {
        if (cohort.TeacherId == userId) return true;
        if (!isInstructor) return false;

        var courseInstructorId = cohort.Course?.InstructorId ?? await context.Courses
            .AsNoTracking()
            .Where(c => c.Id == cohort.CourseId)
            .Select(c => (Guid?)c.InstructorId)
            .FirstOrDefaultAsync(ct);

        return courseInstructorId == userId && !await IsPendingAsync(userLookup, userId, ct);
    }

    public static Error PendingInstructorError() =>
        Error.Forbidden("InstructorPendingApproval", "Instructor hesabınız hələ admin tərəfindən təsdiqlənməyib.");

    public static async Task<bool> IsPendingAsync(IUserLookupService? userLookup, Guid userId, CancellationToken ct) =>
        userLookup != null && await userLookup.IsPendingInstructorAsync(userId, ct);
}
