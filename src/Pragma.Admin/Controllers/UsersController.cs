using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pragma.Admin.Models;
using Pragma.Admin.Services;
using Pragma.Application.DTOs.Admin;
using Pragma.Domain.Enums;

namespace Pragma.Admin.Controllers;

[Authorize(Roles = UserRoles.Admin)]
public class UsersController : Controller
{
    private readonly IPragmaApiClient _apiClient;

    public UsersController(IPragmaApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? search, string? role, int pageNumber = 1)
    {
        var users = await _apiClient.GetUsersAsync(search, role, pageNumber, 20);

        var vm = new UserListViewModel
        {
            Users = users ?? new([], 0, 1, 20),
            Search = search,
            Role = role,
            NewUser = new CreateUserViewModel(),
            NewStaff = new CreateStaffUserViewModel()
        };

        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id)
    {
        var detail = await _apiClient.GetUserByIdAsync(id);
        if (detail == null)
        {
            TempData["Error"] = "İstifadəçi tapılmadı.";
            return RedirectToAction(nameof(Index));
        }

        return View(new UserDetailsViewModel { User = detail });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateStaff([Bind(Prefix = "NewStaff")] CreateStaffUserViewModel vm)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Müəllim məlumatları düzgün daxil edilməyib.";
            return RedirectToAction(nameof(Index));
        }

        var (result, errorMessage) = await _apiClient.CreateStaffUserAsync(
            new CreateStaffUserDto(vm.FullName, vm.Email, vm.Role));

        if (result == null)
        {
            TempData["Error"] = errorMessage ?? "Müəllim hesabı yaradılarkən xəta baş verdi.";
            return RedirectToAction(nameof(Index));
        }

        TempData["Success"] = $"{result.Role} hesabı ({result.Email}) uğurla yaradıldı.";
        TempData["CreatedStaffEmail"] = result.Email;
        TempData["CreatedStaffRole"] = result.Role;
        TempData["CreatedStaffPassword"] = result.TemporaryPassword;

        return RedirectToAction(nameof(Index), new { role = result.Role });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateUserViewModel vm)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "İstifadəçi məlumatları natamamdır.";
            return RedirectToAction(nameof(Index));
        }

        var dto = new CreateAdminUserDto(
            Email: vm.Email,
            FullName: vm.FullName,
            Password: vm.Password,
            Role: vm.Role
        );

        var id = await _apiClient.CreateUserAsync(dto);
        if (id == null)
        {
            TempData["Error"] = "İstifadəçi yaradılarkən xəta baş verdi (email artıq mövcud ola bilər).";
        }
        else
        {
            TempData["Success"] = "Yeni istifadəçi uğurla yaradıldı.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleLock(Guid id, string? returnTo = null)
    {
        var (ok, errorMessage) = await _apiClient.ToggleUserLockAsync(id);
        if (!ok)
        {
            TempData["Error"] = errorMessage ?? "İstifadəçinin blok vəziyyətini dəyişmək mümkün olmadı (sonuncu Admin və ya öz hesabınız ola bilməz).";
        }
        else
        {
            TempData["Success"] = "İstifadəçinin statusu dəyişdirildi.";
        }

        if (string.Equals(returnTo, "Details", StringComparison.OrdinalIgnoreCase))
            return RedirectToAction(nameof(Details), new { id });

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GrantPro(Guid id, int months = 1, string? returnTo = null)
    {
        var (ok, errorMessage) = await _apiClient.GrantUserProAsync(id, months);
        if (!ok)
            TempData["Error"] = errorMessage ?? "Pro statusu verilə bilmədi.";
        else
            TempData["Success"] = $"İstifadəçiyə {months} aylıq Pro abunəlik verildi.";

        if (string.Equals(returnTo, "Details", StringComparison.OrdinalIgnoreCase))
            return RedirectToAction(nameof(Details), new { id });

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveInstructor(Guid id)
    {
        var (ok, errorMessage) = await _apiClient.ApproveInstructorAsync(id);
        if (!ok)
            TempData["Error"] = errorMessage ?? "Müəllim hesabı təsdiqlənə bilmədi.";
        else
            TempData["Success"] = "Müəllim hesabı təsdiqləndi. İndi kurs yarada bilər.";

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RevokePro(Guid id, string? returnTo = null)
    {
        var (ok, errorMessage) = await _apiClient.RevokeUserProAsync(id);
        if (!ok)
            TempData["Error"] = errorMessage ?? "Pro statusu ləğv edilə bilmədi.";
        else
            TempData["Success"] = "İstifadəçinin Pro abunəliyi ləğv edildi.";

        if (string.Equals(returnTo, "Details", StringComparison.OrdinalIgnoreCase))
            return RedirectToAction(nameof(Details), new { id });

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(Guid id, string newPassword)
    {
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
        {
            TempData["Error"] = "Yeni şifrə minimum 6 simvol olmalıdır.";
            return RedirectToAction(nameof(Index));
        }

        var ok = await _apiClient.ResetUserPasswordAsync(id, newPassword);
        if (!ok)
        {
            TempData["Error"] = "Şifrə sıfırlanarkən xəta baş verdi.";
        }
        else
        {
            TempData["Success"] = "İstifadəçinin şifrəsi uğurla sıfırlandı.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AssignRoles(Guid id, List<string> roles)
    {
        if (roles == null || roles.Count == 0)
        {
            TempData["Error"] = "Ən azı 1 rol seçilməlidir.";
            return RedirectToAction(nameof(Index));
        }

        var ok = await _apiClient.AssignUserRolesAsync(id, roles);
        if (!ok)
        {
            TempData["Error"] = "Rollar təyin edilərkən xəta baş verdi (sonuncu Admin-in hüququ alına bilməz).";
        }
        else
        {
            TempData["Success"] = "İstifadəçi rolları uğurla yeniləndi.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var ok = await _apiClient.DeleteUserAsync(id);
        if (!ok)
        {
            TempData["Error"] = "İstifadəçi silinərkən xəta baş verdi (sonuncu Admin və ya öz hesabınız silinə bilməz).";
        }
        else
        {
            TempData["Success"] = "İstifadəçi uğurla silindi.";
        }

        return RedirectToAction(nameof(Index));
    }
}
