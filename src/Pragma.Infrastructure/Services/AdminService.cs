using System.Security.Cryptography;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Admin;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Persistence;

namespace Pragma.Infrastructure.Services;

public class AdminService : IAdminService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly AppDbContext _context;
    private readonly IAuditLogService _auditLogService;
    private readonly ITokenService? _tokenService;
    private readonly IAcademicGradeService? _academicGradeService;

    public AdminService(
        UserManager<ApplicationUser> userManager,
        RoleManager<ApplicationRole> roleManager,
        AppDbContext context,
        IAuditLogService auditLogService,
        ITokenService? tokenService = null,
        IAcademicGradeService? academicGradeService = null)
    {
        _academicGradeService = academicGradeService;
        _userManager = userManager;
        _roleManager = roleManager;
        _context = context;
        _auditLogService = auditLogService;
        _tokenService = tokenService;
    }

    public async Task<PagedResult<AdminUserListItemDto>> GetUsersAsync(
        string? search = null,
        string? role = null,
        int pageNumber = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        pageNumber = Math.Max(1, pageNumber);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _userManager.Users
            .AsNoTracking()
            .Where(u => !u.IsDeleted);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            query = query.Where(u =>
                (u.Email != null && u.Email.ToLower().Contains(s)) ||
                u.FirstName.ToLower().Contains(s) ||
                u.LastName.ToLower().Contains(s));
        }

        if (!string.IsNullOrWhiteSpace(role))
        {
            var normalizedRole = role.Trim().ToUpperInvariant();
            var roleId = await _context.Roles
                .AsNoTracking()
                .Where(r => r.NormalizedName == normalizedRole)
                .Select(r => (Guid?)r.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (!roleId.HasValue)
            {
                return new PagedResult<AdminUserListItemDto>([], 0, pageNumber, pageSize);
            }

            var userIdsInRole = _context.UserRoles
                .AsNoTracking()
                .Where(ur => ur.RoleId == roleId.Value)
                .Select(ur => ur.UserId);

            query = query.Where(u => userIdsInRole.Contains(u.Id));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var users = await query
            .OrderByDescending(u => u.CreatedAtUtc)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        if (users.Count == 0)
        {
            return new PagedResult<AdminUserListItemDto>([], totalCount, pageNumber, pageSize);
        }

        var pageUserIds = users.Select(u => u.Id).ToList();

        var userRoleRows = await (
            from ur in _context.UserRoles.AsNoTracking()
            join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where pageUserIds.Contains(ur.UserId) && r.Name != null
            select new { ur.UserId, RoleName = r.Name! }
        ).ToListAsync(cancellationToken);

        var rolesByUser = userRoleRows
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(x => x.RoleName).ToList());

        var cohortRows = await _context.Cohorts
            .AsNoTracking()
            .Where(c => !c.IsDeleted && pageUserIds.Contains(c.TeacherId))
            .Select(c => new { c.TeacherId, c.Id, c.CourseId })
            .ToListAsync(cancellationToken);

        var authoredCourseRows = await _context.Courses
            .AsNoTracking()
            .Where(c => !c.IsDeleted && pageUserIds.Contains(c.InstructorId))
            .Select(c => new { c.InstructorId, c.Id })
            .ToListAsync(cancellationToken);

        var cohortsByUser = cohortRows
            .GroupBy(x => x.TeacherId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var authoredByUser = authoredCourseRows
            .GroupBy(x => x.InstructorId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Id).ToList());

        var now = DateTimeOffset.UtcNow;
        var list = users.Select(u =>
        {
            var isLocked = !u.IsActive || (u.LockoutEnd.HasValue && u.LockoutEnd.Value > now);
            var userCohorts = cohortsByUser.TryGetValue(u.Id, out var cList) ? cList : [];
            var authoredIds = authoredByUser.TryGetValue(u.Id, out var aList) ? aList : [];
            var distinctCourseCount = authoredIds
                .Concat(userCohorts.Select(x => x.CourseId))
                .Distinct()
                .Count();

            return new AdminUserListItemDto(
                Id: u.Id,
                Email: u.Email ?? string.Empty,
                FullName: $"{u.FirstName} {u.LastName}".Trim(),
                Roles: rolesByUser.TryGetValue(u.Id, out var rList) ? rList : [],
                IsLockedOut: isLocked,
                CreatedAtUtc: u.CreatedAtUtc,
                IsActive: u.IsActive && !isLocked,
                IsPro: u.IsProActive,
                ProExpiresAtUtc: u.ProExpiresAtUtc,
                CohortCount: userCohorts.Count,
                CourseCount: distinctCourseCount,
                IsPendingInstructorApproval: u.IsPendingInstructorApproval
            );
        }).ToList();

        return new PagedResult<AdminUserListItemDto>(list, totalCount, pageNumber, pageSize);
    }

    public async Task<Result<AdminUserDetailDto>> GetUserByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == id && !u.IsDeleted, cancellationToken);

        if (user == null)
        {
            return Result<AdminUserDetailDto>.Failure(Error.NotFound("Admin.UserNotFound", "İstifadəçi tapılmadı."));
        }

        var roles = await (
            from ur in _context.UserRoles.AsNoTracking()
            join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where ur.UserId == id && r.Name != null
            select r.Name!
        ).ToListAsync(cancellationToken);

        var taughtCohorts = await _context.Cohorts
            .AsNoTracking()
            .Include(c => c.Course)
            .Where(c => !c.IsDeleted && c.TeacherId == id)
            .Select(c => new AdminUserCohortItemDto(
                c.Id,
                c.Name,
                c.Course != null ? c.Course.Title : string.Empty,
                c.Status,
                "Teacher",
                null))
            .ToListAsync(cancellationToken);

        var enrolledCohorts = await _context.CohortEnrollments
            .AsNoTracking()
            .Include(ce => ce.Cohort)
            .ThenInclude(c => c!.Course)
            .Where(ce => !ce.IsDeleted && ce.StudentId == id && ce.Cohort != null && !ce.Cohort.IsDeleted)
            .Select(ce => new AdminUserCohortItemDto(
                ce.CohortId,
                ce.Cohort!.Name,
                ce.Cohort.Course != null ? ce.Cohort.Course.Title : string.Empty,
                ce.Cohort.Status,
                "Student",
                ce.Status.ToString()))
            .ToListAsync(cancellationToken);

        var authoredCourses = await _context.Courses
            .AsNoTracking()
            .Where(c => !c.IsDeleted && c.InstructorId == id)
            .Select(c => new AdminUserCourseItemDto(
                c.Id,
                c.Title,
                c.Status,
                "Instructor",
                0m))
            .ToListAsync(cancellationToken);

        var enrolledCourses = await _context.Enrollments
            .AsNoTracking()
            .Include(e => e.Course)
            .Where(e => !e.IsDeleted && e.StudentId == id && e.Course != null && !e.Course.IsDeleted)
            .Select(e => new AdminUserCourseItemDto(
                e.CourseId,
                e.Course!.Title,
                e.Course.Status,
                "Student",
                (decimal)e.ProgressPercentage))
            .ToListAsync(cancellationToken);

        var isLocked = !user.IsActive || (user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow);

        var detail = new AdminUserDetailDto(
            Id: user.Id,
            Email: user.Email ?? string.Empty,
            FirstName: user.FirstName,
            LastName: user.LastName,
            FullName: user.FullName,
            PhoneNumber: user.PhoneNumber,
            Roles: roles,
            IsActive: user.IsActive && !isLocked,
            IsLockedOut: isLocked,
            LockoutEnd: user.LockoutEnd,
            IsPro: user.IsProActive,
            ProExpiresAtUtc: user.ProExpiresAtUtc,
            CreatedAtUtc: user.CreatedAtUtc,
            Cohorts: taughtCohorts.Concat(enrolledCohorts).ToList(),
            Courses: authoredCourses.Concat(enrolledCourses).ToList());

        return Result<AdminUserDetailDto>.Success(detail);
    }

    public async Task<Result<CreateStaffUserResultDto>> CreateStaffUserAsync(
        CreateStaffUserDto dto,
        Guid currentAdminId,
        string currentAdminEmail,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(dto.Email) || string.IsNullOrWhiteSpace(dto.FullName))
        {
            return Result<CreateStaffUserResultDto>.Failure(
                Error.Validation("Admin.InvalidInput", "Ad, soyad və e-poçt mütləq daxil edilməlidir."));
        }

        var role = dto.Role?.Trim() ?? string.Empty;
        if (!string.Equals(role, UserRoles.Teacher, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(role, UserRoles.Instructor, StringComparison.OrdinalIgnoreCase))
        {
            return Result<CreateStaffUserResultDto>.Failure(
                Error.Validation("Admin.InvalidStaffRole", "Yalnız Teacher və ya Instructor hesabı yaradıla bilər."));
        }

        var canonicalRole = string.Equals(role, UserRoles.Teacher, StringComparison.OrdinalIgnoreCase)
            ? UserRoles.Teacher
            : UserRoles.Instructor;

        var cleanEmail = dto.Email.Trim().ToLowerInvariant();
        var existing = await _userManager.FindByEmailAsync(cleanEmail);
        if (existing != null)
        {
            return Result<CreateStaffUserResultDto>.Failure(
                Error.Conflict("Admin.UserExists", "Bu e-poçt ünvanı ilə artıq istifadəçi mövcuddur."));
        }

        if (!await _roleManager.RoleExistsAsync(canonicalRole))
        {
            await _roleManager.CreateAsync(new ApplicationRole(canonicalRole));
        }

        var nameParts = dto.FullName.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var firstName = nameParts.Length > 0 ? nameParts[0] : dto.FullName.Trim();
        var lastName = nameParts.Length > 1 ? nameParts[1] : string.Empty;

        var tempPassword = GenerateStrongTemporaryPassword();

        var user = new ApplicationUser
        {
            UserName = cleanEmail,
            Email = cleanEmail,
            EmailConfirmed = true,
            FirstName = firstName,
            LastName = lastName,
            IsActive = true,
            IsDeleted = false,
            CreatedAtUtc = DateTime.UtcNow
        };

        var createRes = await _userManager.CreateAsync(user, tempPassword);
        if (!createRes.Succeeded)
        {
            var errors = string.Join("; ", createRes.Errors.Select(e => e.Description));
            return Result<CreateStaffUserResultDto>.Failure(Error.Validation("Admin.CreateFailed", errors));
        }

        await _userManager.AddToRoleAsync(user, canonicalRole);

        await _auditLogService.LogAsync(
            currentAdminId,
            currentAdminEmail,
            "StaffUserCreated",
            "User",
            user.Id.ToString(),
            $"Created staff user {user.Email} with role '{canonicalRole}'",
            cancellationToken: cancellationToken);

        return Result<CreateStaffUserResultDto>.Success(new CreateStaffUserResultDto(
            Id: user.Id,
            Email: user.Email!,
            FullName: user.FullName,
            Role: canonicalRole,
            TemporaryPassword: tempPassword));
    }

    public async Task<Result> GrantProAsync(
        Guid id,
        int months,
        Guid currentAdminId,
        string currentAdminEmail,
        CancellationToken cancellationToken = default)
    {
        if (months < 1 || months > 120)
        {
            return Result.Failure(Error.Validation("Admin.InvalidProMonths", "Müddət 1 ilə 120 ay arasında olmalıdır."));
        }

        var user = await _userManager.FindByIdAsync(id.ToString());
        if (user == null || user.IsDeleted)
        {
            return Result.Failure(Error.NotFound("Admin.UserNotFound", "İstifadəçi tapılmadı."));
        }

        var now = DateTime.UtcNow;
        var baseDate = (user.IsPro && user.ProExpiresAtUtc.HasValue && user.ProExpiresAtUtc.Value > now)
            ? user.ProExpiresAtUtc.Value
            : now;

        user.IsPro = true;
        user.ProExpiresAtUtc = baseDate.AddMonths(months);
        user.UpdatedAtUtc = now;

        var res = await _userManager.UpdateAsync(user);
        if (!res.Succeeded)
        {
            return Result.Failure(Error.Failure("Admin.ProGrantFailed", "Pro statusu yenilənə bilmədi."));
        }

        await _auditLogService.LogAsync(
            currentAdminId,
            currentAdminEmail,
            "UserProGranted",
            "User",
            user.Id.ToString(),
            $"Granted Pro for {months} month(s) to {user.Email}. Expires: {user.ProExpiresAtUtc:yyyy-MM-dd HH:mm} UTC",
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    public async Task<Result> ApproveInstructorAsync(
        Guid id,
        Guid currentAdminId,
        string currentAdminEmail,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(id.ToString());
        if (user == null || user.IsDeleted)
        {
            return Result.Failure(Error.NotFound("Admin.UserNotFound", "İstifadəçi tapılmadı."));
        }

        if (!user.IsPendingInstructorApproval)
        {
            return Result.Failure(Error.Conflict("Admin.InstructorNotPending", "Bu istifadəçi təsdiq gözləyən müəllim deyil."));
        }

        user.IsPendingInstructorApproval = false;
        user.UpdatedAtUtc = DateTime.UtcNow;
        var res = await _userManager.UpdateAsync(user);
        if (!res.Succeeded)
        {
            return Result.Failure(Error.Failure("Admin.InstructorApproveFailed", "Müəllim təsdiqi yadda saxlanmadı."));
        }

        await _auditLogService.LogAsync(
            currentAdminId,
            currentAdminEmail,
            "InstructorApproved",
            "User",
            user.Id.ToString(),
            $"Approved instructor account {user.Email}.",
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    public async Task<Result> RevokeProAsync(
        Guid id,
        Guid currentAdminId,
        string currentAdminEmail,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(id.ToString());
        if (user == null || user.IsDeleted)
        {
            return Result.Failure(Error.NotFound("Admin.UserNotFound", "İstifadəçi tapılmadı."));
        }

        user.IsPro = false;
        user.ProExpiresAtUtc = null;
        user.UpdatedAtUtc = DateTime.UtcNow;

        var res = await _userManager.UpdateAsync(user);
        if (!res.Succeeded)
        {
            return Result.Failure(Error.Failure("Admin.ProRevokeFailed", "Pro statusu ləğv edilə bilmədi."));
        }

        await _auditLogService.LogAsync(
            currentAdminId,
            currentAdminEmail,
            "UserProRevoked",
            "User",
            user.Id.ToString(),
            $"Revoked Pro status from {user.Email}",
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    private static string GenerateStrongTemporaryPassword()
    {
        const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        const string lower = "abcdefghijkmnopqrstuvwxyz";
        const string digits = "23456789";
        const string special = "!@#$%^&*_-+=";
        const string all = upper + lower + digits + special;

        var chars = new char[14];
        chars[0] = upper[RandomNumberGenerator.GetInt32(upper.Length)];
        chars[1] = lower[RandomNumberGenerator.GetInt32(lower.Length)];
        chars[2] = digits[RandomNumberGenerator.GetInt32(digits.Length)];
        chars[3] = special[RandomNumberGenerator.GetInt32(special.Length)];

        for (var i = 4; i < chars.Length; i++)
        {
            chars[i] = all[RandomNumberGenerator.GetInt32(all.Length)];
        }

        for (var i = chars.Length - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return new string(chars);
    }

    public async Task<Result<Guid>> CreateUserAsync(
        CreateAdminUserDto dto,
        Guid currentAdminId,
        string currentAdminEmail,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(dto.Email) || string.IsNullOrWhiteSpace(dto.Password))
        {
            return Result<Guid>.Failure(Error.Validation("Admin.InvalidInput", "Email və şifrə tələb olunur."));
        }

        var existing = await _userManager.FindByEmailAsync(dto.Email.Trim());
        if (existing != null)
        {
            return Result<Guid>.Failure(Error.Conflict("Admin.UserExists", "Bu e-poçt ünvanı ilə artıq istifadəçi mövcuddur."));
        }

        var targetRole = string.IsNullOrWhiteSpace(dto.Role) ? UserRoles.Student : dto.Role.Trim();
        if (!await _roleManager.RoleExistsAsync(targetRole))
        {
            return Result<Guid>.Failure(Error.NotFound("Admin.RoleNotFound", $"'{targetRole}' rolu sistemdə mövcud deyil."));
        }

        var nameParts = dto.FullName.Trim().Split(' ', 2);
        var firstName = nameParts.Length > 0 ? nameParts[0] : dto.FullName.Trim();
        var lastName = nameParts.Length > 1 ? nameParts[1] : string.Empty;

        var user = new ApplicationUser
        {
            UserName = dto.Email.Trim(),
            Email = dto.Email.Trim(),
            EmailConfirmed = true,
            FirstName = firstName,
            LastName = lastName,
            CreatedAtUtc = DateTime.UtcNow
        };

        var result = await _userManager.CreateAsync(user, dto.Password);
        if (!result.Succeeded)
        {
            var errors = string.Join("; ", result.Errors.Select(e => e.Description));
            return Result<Guid>.Failure(Error.Validation("Admin.CreateFailed", errors));
        }

        await _userManager.AddToRoleAsync(user, targetRole);

        await _auditLogService.LogAsync(
            currentAdminId,
            currentAdminEmail,
            "UserCreated",
            "User",
            user.Id.ToString(),
            $"Created user {user.Email} with role '{targetRole}'",
            cancellationToken: cancellationToken);

        return Result<Guid>.Success(user.Id);
    }

    public async Task<Result> UpdateUserAsync(
        Guid id,
        UpdateAdminUserDto dto,
        Guid currentAdminId,
        string currentAdminEmail,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(id.ToString());
        if (user == null)
        {
            return Result.Failure(Error.NotFound("Admin.UserNotFound", "İstifadəçi tapılmadı."));
        }

        var nameParts = dto.FullName.Trim().Split(' ', 2);
        user.FirstName = nameParts.Length > 0 ? nameParts[0] : dto.FullName.Trim();
        user.LastName = nameParts.Length > 1 ? nameParts[1] : string.Empty;

        if (!string.IsNullOrWhiteSpace(dto.Email) && !dto.Email.Equals(user.Email, StringComparison.OrdinalIgnoreCase))
        {
            var existing = await _userManager.FindByEmailAsync(dto.Email.Trim());
            if (existing != null && existing.Id != user.Id)
            {
                return Result.Failure(Error.Conflict("Admin.EmailConflict", "Bu e-poçt ünvanı artıq başqa istifadəçi tərəfindən istifadə olunur."));
            }
            user.Email = dto.Email.Trim();
            user.UserName = dto.Email.Trim();
        }

        await _userManager.UpdateAsync(user);

        await _auditLogService.LogAsync(
            currentAdminId,
            currentAdminEmail,
            "UserUpdated",
            "User",
            user.Id.ToString(),
            $"Updated user info for {user.Email}",
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    public async Task<Result> DeleteUserAsync(
        Guid id,
        Guid currentAdminId,
        string currentAdminEmail,
        CancellationToken cancellationToken = default)
    {
        if (id == currentAdminId)
        {
            return Result.Failure(Error.Forbidden("Admin.SelfDelete", "Admin öz hesabını silə bilməz."));
        }

        var user = await _userManager.FindByIdAsync(id.ToString());
        if (user == null || user.IsDeleted)
        {
            return Result.Failure(Error.NotFound("Admin.UserNotFound", "İstifadəçi tapılmadı."));
        }

        // Sonuncu aktiv admin yoxlanışı
        var isAdmin = await _userManager.IsInRoleAsync(user, UserRoles.Admin);
        if (isAdmin)
        {
            var adminUsers = await _userManager.GetUsersInRoleAsync(UserRoles.Admin);
            var activeAdmins = adminUsers.Where(u => !u.LockoutEnd.HasValue || u.LockoutEnd <= DateTimeOffset.UtcNow).ToList();
            if (activeAdmins.Count <= 1 && activeAdmins.Any(u => u.Id == id))
            {
                return Result.Failure(Error.Forbidden("Admin.LastAdmin", "Sistemdə ən azı bir aktiv Admin qalmalıdır; sonuncu Admin silinə bilməz."));
            }
        }

        var userEmail = user.Email;
        user.IsDeleted = true;
        user.IsActive = false;
        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            return Result.Failure(Error.Validation("Admin.DeleteFailed", "İstifadəçi silinə bilmədi."));
        }

        await _userManager.UpdateSecurityStampAsync(user);
        if (_tokenService != null)
        {
            await _tokenService.RevokeAllUserTokensAsync(user.Id, cancellationToken);
        }

        await _auditLogService.LogAsync(
            currentAdminId,
            currentAdminEmail,
            "UserDeleted",
            "User",
            id.ToString(),
            $"Deleted user {userEmail}",
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    public async Task<Result<bool>> ToggleUserLockAsync(
        Guid id,
        Guid currentAdminId,
        string currentAdminEmail,
        CancellationToken cancellationToken = default)
    {
        if (id == currentAdminId)
        {
            return Result<bool>.Failure(Error.Forbidden("Admin.SelfLock", "Admin öz hesabını bloklaya bilməz."));
        }

        var user = await _userManager.FindByIdAsync(id.ToString());
        if (user == null)
        {
            return Result<bool>.Failure(Error.NotFound("Admin.UserNotFound", "İstifadəçi tapılmadı."));
        }

        var isCurrentlyLocked = !user.IsActive || (user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow);
        bool willBeLocked = !isCurrentlyLocked;

        // Əgər bloklanacaqsa və admindirsə, sonuncu aktiv admin olub-olmadığını yoxla
        if (willBeLocked && await _userManager.IsInRoleAsync(user, UserRoles.Admin))
        {
            var adminUsers = await _userManager.GetUsersInRoleAsync(UserRoles.Admin);
            var activeAdmins = adminUsers.Where(u => !u.IsDeleted && u.IsActive && (!u.LockoutEnd.HasValue || u.LockoutEnd <= DateTimeOffset.UtcNow)).ToList();
            if (activeAdmins.Count <= 1 && activeAdmins.Any(u => u.Id == id))
            {
                return Result<bool>.Failure(Error.Forbidden("Admin.LastAdmin", "Sistemdə ən azı bir aktiv Admin qalmalıdır; sonuncu Admin bloklana bilməz."));
            }
        }

        if (willBeLocked)
        {
            user.LockoutEnd = DateTimeOffset.UtcNow.AddYears(100);
            user.IsActive = false;
            await _userManager.UpdateSecurityStampAsync(user);
        }
        else
        {
            user.LockoutEnd = null;
            user.IsActive = true;
        }

        user.UpdatedAtUtc = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);

        if (willBeLocked && _tokenService != null)
        {
            await _tokenService.RevokeAllUserTokensAsync(user.Id, cancellationToken);
        }

        await _auditLogService.LogAsync(
            currentAdminId,
            currentAdminEmail,
            willBeLocked ? "UserBlocked" : "UserUnblocked",
            "User",
            user.Id.ToString(),
            $"User {user.Email} status changed to: {(willBeLocked ? "Blocked" : "Active")}",
            cancellationToken: cancellationToken);

        return Result<bool>.Success(willBeLocked);
    }

    public async Task<Result> ResetUserPasswordAsync(
        Guid id,
        ResetUserPasswordDto dto,
        Guid currentAdminId,
        string currentAdminEmail,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(dto.NewPassword))
        {
            return Result.Failure(Error.Validation("Admin.InvalidPassword", "Yeni şifrə boş ola bilməz."));
        }

        var user = await _userManager.FindByIdAsync(id.ToString());
        if (user == null || user.IsDeleted)
        {
            return Result.Failure(Error.NotFound("Admin.UserNotFound", "İstifadəçi tapılmadı."));
        }

        var resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
        var resetResult = await _userManager.ResetPasswordAsync(user, resetToken, dto.NewPassword);
        if (!resetResult.Succeeded)
        {
            var err = string.Join("; ", resetResult.Errors.Select(e => e.Description));
            return Result.Failure(Error.Validation("Admin.ResetPasswordFailed", err));
        }

        if (_tokenService != null)
        {
            await _tokenService.RevokeAllUserTokensAsync(user.Id, cancellationToken);
        }

        await _auditLogService.LogAsync(
            currentAdminId,
            currentAdminEmail,
            "PasswordReset",
            "User",
            user.Id.ToString(),
            $"Password reset performed for user {user.Email}",
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    public async Task<Result> AssignUserRolesAsync(
        Guid id,
        ChangeUserRolesDto dto,
        Guid currentAdminId,
        string currentAdminEmail,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(id.ToString());
        if (user == null)
        {
            return Result.Failure(Error.NotFound("Admin.UserNotFound", "İstifadəçi tapılmadı."));
        }

        var currentRoles = await _userManager.GetRolesAsync(user);

        // Admin öz Admin rolunu ala bilməz
        if (id == currentAdminId && !dto.Roles.Contains(UserRoles.Admin, StringComparer.OrdinalIgnoreCase))
        {
            return Result.Failure(Error.Forbidden("Admin.SelfDemote", "Admin öz Admin rolunu ala bilməz."));
        }

        // Sonuncu Admin-in rolunu almaq qadağandır
        if (currentRoles.Contains(UserRoles.Admin) && !dto.Roles.Contains(UserRoles.Admin, StringComparer.OrdinalIgnoreCase))
        {
            var adminUsers = await _userManager.GetUsersInRoleAsync(UserRoles.Admin);
            var activeAdmins = adminUsers.Where(u => !u.LockoutEnd.HasValue || u.LockoutEnd <= DateTimeOffset.UtcNow).ToList();
            if (activeAdmins.Count <= 1 && activeAdmins.Any(u => u.Id == id))
            {
                return Result.Failure(Error.Forbidden("Admin.LastAdmin", "Sistemdə ən azı bir aktiv Admin qalmalıdır; sonuncu Admin rolu alına bilməz."));
            }
        }

        // Rolların mövcudluğunu yoxla
        foreach (var r in dto.Roles)
        {
            if (!await _roleManager.RoleExistsAsync(r))
            {
                return Result.Failure(Error.NotFound("Admin.RoleNotFound", $"'{r}' rolu sistemdə mövcud deyil."));
            }
        }

        var removeResult = await _userManager.RemoveFromRolesAsync(user, currentRoles);
        if (!removeResult.Succeeded)
        {
            return Result.Failure(Error.Validation("Admin.RoleUpdateFailed", "Rollar yenilənə bilmədi."));
        }

        var addResult = await _userManager.AddToRolesAsync(user, dto.Roles);
        if (!addResult.Succeeded)
        {
            await _userManager.AddToRolesAsync(user, currentRoles);
            return Result.Failure(Error.Validation("Admin.RoleUpdateFailed", "Rollar yenilənə bilmədi."));
        }

        await _userManager.UpdateSecurityStampAsync(user);
        if (_tokenService != null)
        {
            await _tokenService.RevokeAllUserTokensAsync(user.Id, cancellationToken);
        }

        await _auditLogService.LogAsync(
            currentAdminId,
            currentAdminEmail,
            "UserRolesChanged",
            "User",
            user.Id.ToString(),
            $"Old roles: [{string.Join(", ", currentRoles)}], New roles: [{string.Join(", ", dto.Roles)}]",
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    public async Task<Result> AdjustStudentGradeAsync(
        AdjustGradeDto dto,
        Guid currentAdminId,
        string currentAdminEmail,
        CancellationToken cancellationToken = default)
    {
        if (dto.AbsentCount.HasValue || dto.LateCount.HasValue)
        {
            return Result.Failure(Error.Validation(
                "Attendance.UseAttendanceEndpoint",
                "Davamiyyət say ilə düzəldilmir. Dərs günü üzrə /api/cohorts/{id}/attendance endpoint-indən istifadə edin."));
        }

        if (!dto.MiniProjectGrade.HasValue && !dto.FinalGrade.HasValue)
        {
            return Result.Failure(Error.Validation("Grade.NothingToAdjust", "Düzəliş üçün Mini layihə və ya Final balı göndərilməlidir."));
        }

        if (_academicGradeService == null)
        {
            return Result.Failure(Error.Failure("Grade.ServiceUnavailable", "Qiymət servisi əlçatan deyil."));
        }

        var target = await ResolveCohortEnrollmentAsync(dto.EnrollmentId, cancellationToken);
        if (target == null)
        {
            return Result.Failure(Error.NotFound("Enrollment.NotFound", "Tələbənin bu qeydiyyata uyğun kohortu tapılmadı."));
        }

        var oldScores = await _context.CohortGradeEntries
            .AsNoTracking()
            .Where(g => g.CohortId == target.CohortId && g.StudentId == target.StudentId && !g.IsDeleted)
            .ToDictionaryAsync(g => g.ComponentType, g => (decimal?)g.Score, cancellationToken);

        var notes = $"[Admin düzəlişi]: {dto.Reason}";
        var components = new (GradeComponentType Type, decimal? Score)[]
        {
            (GradeComponentType.MiniProject, dto.MiniProjectGrade),
            (GradeComponentType.Final, dto.FinalGrade)
        };

        foreach (var (type, score) in components.Where(c => c.Score.HasValue))
        {
            var result = await _academicGradeService.SubmitComponentGradeAsync(
                target.CohortId, target.StudentId, type, score!.Value, currentAdminId, isAdmin: true, notes, cancellationToken);
            if (result.IsFailure)
            {
                return Result.Failure(result.Error);
            }
        }

        await _auditLogService.LogAsync(
            currentAdminId,
            currentAdminEmail,
            "GradeAdjusted",
            "CohortEnrollment",
            target.Id.ToString(),
            $"Student: {target.StudentId}, Cohort: {target.CohortId}. " +
            $"Old: (Mini: {oldScores.GetValueOrDefault(GradeComponentType.MiniProject)}, Final: {oldScores.GetValueOrDefault(GradeComponentType.Final)}) -> " +
            $"New: (Mini: {dto.MiniProjectGrade?.ToString() ?? "-"}, Final: {dto.FinalGrade?.ToString() ?? "-"}). " +
            $"Reason: {dto.Reason}",
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    private async Task<CohortEnrollment?> ResolveCohortEnrollmentAsync(Guid enrollmentId, CancellationToken cancellationToken)
    {
        var cohortEnrollment = await _context.CohortEnrollments
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == enrollmentId, cancellationToken);
        if (cohortEnrollment != null)
        {
            return cohortEnrollment;
        }

        var courseEnrollment = await _context.Enrollments
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == enrollmentId, cancellationToken);
        if (courseEnrollment == null)
        {
            return null;
        }

        return await _context.CohortEnrollments
            .AsNoTracking()
            .Where(e => e.StudentId == courseEnrollment.StudentId
                        && e.Cohort != null && e.Cohort.CourseId == courseEnrollment.CourseId)
            .OrderBy(e => e.Status == CohortEnrollmentStatus.Enrolled ? 0 : 1)
            .ThenByDescending(e => e.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<SystemStatisticsDto> GetSystemStatisticsAsync(CancellationToken cancellationToken = default)
    {
        var totalUsers = await _userManager.Users.CountAsync(cancellationToken);
        var totalStudents = (await _userManager.GetUsersInRoleAsync(UserRoles.Student)).Count;
        var totalInstructors = (await _userManager.GetUsersInRoleAsync(UserRoles.Instructor)).Count;
        var totalTeachers = (await _userManager.GetUsersInRoleAsync(UserRoles.Teacher)).Count;

        var totalCourses = await _context.Courses.CountAsync(cancellationToken);
        var publishedCourses = await _context.Courses.CountAsync(c => c.Status == CourseStatus.Published, cancellationToken);
        var totalCategories = await _context.Categories.CountAsync(cancellationToken);
        var totalEnrollments = await _context.Enrollments.CountAsync(cancellationToken);
        var totalCompletedCourses = await _context.Enrollments.CountAsync(e => e.ProgressPercentage >= 100, cancellationToken);
        var totalQuizzes = await _context.Quizzes.CountAsync(cancellationToken);

        var quizAverages = await _context.QuizAttempts
            .Where(a => a.Status == QuizAttemptStatus.Completed)
            .Select(a => (double)a.ScorePercentage)
            .ToListAsync(cancellationToken);

        var avgScore = quizAverages.Count > 0 ? (decimal)Math.Round(quizAverages.Average(), 1) : 0m;

        return new SystemStatisticsDto(
            totalUsers,
            totalStudents,
            totalInstructors,
            totalTeachers,
            totalCourses,
            publishedCourses,
            totalCategories,
            totalEnrollments,
            totalCompletedCourses,
            totalQuizzes,
            avgScore
        );
    }

    public async Task<byte[]> ExportSystemReportExcelAsync(CancellationToken cancellationToken = default)
    {
        var stats = await GetSystemStatisticsAsync(cancellationToken);
        var courses = await _context.Courses
            .AsNoTracking()
            .Include(c => c.Category)
            .Include(c => c.Enrollments)
            .OrderByDescending(c => c.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        using var workbook = new XLWorkbook();

        // Sheet 1: Xülasə Göstəricilər
        var wsSummary = workbook.Worksheets.Add("Sistem Xülasəsi");
        wsSummary.Cell(1, 1).Value = "PRAGMA LMS — SİSTEM HESABATI VƏ ANALİTİK GÖSTƏRİCİLƏR";
        wsSummary.Cell(1, 1).Style.Font.Bold = true;
        wsSummary.Cell(1, 1).Style.Font.FontSize = 14;
        wsSummary.Cell(1, 1).Style.Font.FontColor = XLColor.White;
        wsSummary.Range(1, 1, 1, 3).Merge().Style.Fill.BackgroundColor = XLColor.FromArgb(17, 24, 39);

        wsSummary.Cell(2, 1).Value = $"Generasiya tarixi: {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC";
        wsSummary.Cell(2, 1).Style.Font.Italic = true;

        var row = 4;
        void AddMetric(string label, object val)
        {
            wsSummary.Cell(row, 1).Value = label;
            wsSummary.Cell(row, 1).Style.Font.Bold = true;
            wsSummary.Cell(row, 2).Value = val.ToString();
            wsSummary.Cell(row, 2).Style.Font.FontColor = XLColor.FromArgb(30, 64, 175);
            row++;
        }

        AddMetric("Cəmi İstifadəçilər", stats.TotalUsers);
        AddMetric("Tələbələr", stats.TotalStudents);
        AddMetric("Instructor-lar", stats.TotalInstructors);
        AddMetric("Müəllimlər (Teacher)", stats.TotalTeachers);
        AddMetric("Cəmi Kurslar", stats.TotalCourses);
        AddMetric("Dərc Edilmiş Kurslar", stats.PublishedCourses);
        AddMetric("Fəal Kateqoriyalar", stats.TotalCategories);
        AddMetric("Cəmi Kurs Qeydiyyatları (Enrollments)", stats.TotalEnrollments);
        AddMetric("Kursu Tamamlayanlar (100%)", stats.TotalCompletedCourses);
        AddMetric("Yaradılmış Kvizlər", stats.TotalQuizzes);
        AddMetric("Orta Kviz Nəticəsi (%)", $"{stats.AverageScore}%");

        wsSummary.Columns().AdjustToContents();

        // Sheet 2: Kurslar və Qeydiyyatlar
        var wsCourses = workbook.Worksheets.Add("Kurslar Analitikası");
        wsCourses.Cell(1, 1).Value = "Kurs Adı";
        wsCourses.Cell(1, 2).Value = "Kateqoriya";
        wsCourses.Cell(1, 3).Value = "Qiymət";
        wsCourses.Cell(1, 4).Value = "Status";
        wsCourses.Cell(1, 5).Value = "Tələbə Sayı";
        wsCourses.Cell(1, 6).Value = "Yaradılma Tarixi";

        var headerRange = wsCourses.Range(1, 1, 1, 6);
        headerRange.Style.Font.Bold = true;
        headerRange.Style.Fill.BackgroundColor = XLColor.FromArgb(79, 70, 229);
        headerRange.Style.Font.FontColor = XLColor.White;

        int cRow = 2;
        foreach (var c in courses)
        {
            wsCourses.Cell(cRow, 1).Value = c.Title;
            wsCourses.Cell(cRow, 2).Value = c.Category?.Name ?? "-";
            wsCourses.Cell(cRow, 3).Value = c.IsFree ? "Pulsuz" : $"{c.Price} AZN";
            wsCourses.Cell(cRow, 4).Value = c.Status.ToString();
            wsCourses.Cell(cRow, 5).Value = c.Enrollments.Count;
            wsCourses.Cell(cRow, 6).Value = c.CreatedAtUtc.ToString("yyyy-MM-dd");
            cRow++;
        }

        wsCourses.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
