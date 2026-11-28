using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pragma.Admin.Models;
using Pragma.Admin.Services;
using Pragma.Domain.Enums;

namespace Pragma.Admin.Controllers;

[Authorize(Roles = UserRoles.Admin)]
public class ProfileController : Controller
{
    private readonly IPragmaApiClient _apiClient;

    public ProfileController(IPragmaApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    // GET /Profile
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var profile = await _apiClient.GetMyProfileAsync(ct);
        if (profile == null)
        {
            TempData["Error"] = "Profil məlumatları alına bilmədi.";
            return RedirectToAction("Index", "Dashboard");
        }

        return View(new AdminProfileViewModel
        {
            Profile = profile,
            UpdateProfile = new AdminUpdateProfileViewModel
            {
                FirstName = profile.FirstName,
                LastName = profile.LastName,
                PhoneNumber = profile.PhoneNumber,
                Bio = profile.Bio
            }
        });
    }

    // POST /Profile/Update
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Update([Bind(Prefix = "UpdateProfile")] AdminUpdateProfileViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            var profile = await _apiClient.GetMyProfileAsync(ct);
            return View("Index", new AdminProfileViewModel
            {
                Profile = profile,
                UpdateProfile = model,
                ActiveTab = "profile"
            });
        }

        var request = new AdminUpdateProfileRequest(
            model.FirstName!,
            model.LastName!,
            model.PhoneNumber,
            model.Bio);

        var updated = await _apiClient.UpdateMyProfileAsync(request, ct);
        if (updated == null)
        {
            ModelState.AddModelError(string.Empty, "Profil yenilənə bilmədi. Zəhmət olmasa yenidən cəhd edin.");
            var profile = await _apiClient.GetMyProfileAsync(ct);
            return View("Index", new AdminProfileViewModel
            {
                Profile = profile,
                UpdateProfile = model,
                ActiveTab = "profile"
            });
        }

        // Cookie claim-dəki ad məlumatını yenilə
        if (User.Identity is ClaimsIdentity existingIdentity)
        {
            var claims = existingIdentity.Claims.Where(c => c.Type != ClaimTypes.Name).ToList();
            claims.Add(new Claim(ClaimTypes.Name, updated.FullName));
            var newPrincipal = new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, newPrincipal);
        }

        TempData["Success"] = "Profil uğurla yeniləndi.";
        return RedirectToAction("Index");
    }

    // POST /Profile/ChangePassword
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword([Bind(Prefix = "ChangePassword")] AdminChangePasswordViewModel model, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(model.CurrentPassword) && model.CurrentPassword == model.NewPassword)
        {
            ModelState.AddModelError("ChangePassword.NewPassword", "Yeni şifrə cari şifrədən fərqli olmalıdır.");
        }

        if (!ModelState.IsValid)
        {
            var profile = await _apiClient.GetMyProfileAsync(ct);
            return View("Index", new AdminProfileViewModel
            {
                Profile = profile,
                UpdateProfile = profile != null
                    ? new AdminUpdateProfileViewModel
                    {
                        FirstName = profile.FirstName,
                        LastName = profile.LastName,
                        PhoneNumber = profile.PhoneNumber,
                        Bio = profile.Bio
                    }
                    : new(),
                ChangePassword = model,
                ActiveTab = "password"
            });
        }

        var request = new AdminChangePasswordRequest(
            model.CurrentPassword!,
            model.NewPassword!,
            model.ConfirmNewPassword!);

        var success = await _apiClient.ChangeMyPasswordAsync(request, ct);
        if (!success)
        {
            ModelState.AddModelError(string.Empty, "Şifrə dəyişdirilə bilmədi. Cari şifrəni yoxlayın.");
            var profile = await _apiClient.GetMyProfileAsync(ct);
            return View("Index", new AdminProfileViewModel
            {
                Profile = profile,
                UpdateProfile = profile != null
                    ? new AdminUpdateProfileViewModel
                    {
                        FirstName = profile.FirstName,
                        LastName = profile.LastName,
                        PhoneNumber = profile.PhoneNumber,
                        Bio = profile.Bio
                    }
                    : new(),
                ChangePassword = model,
                ActiveTab = "password"
            });
        }

        TempData["Success"] = "Şifrə uğurla dəyişdirildi. Bütün aktiv sessiyalar yenilənməlidir.";
        return RedirectToAction("Index", null, "password");
    }
}
