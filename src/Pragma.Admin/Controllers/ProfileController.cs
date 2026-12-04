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

        var currentRefreshToken = User.FindFirst("RefreshToken")?.Value;
        var request = new AdminChangePasswordRequest(
            model.CurrentPassword!,
            model.NewPassword!,
            model.ConfirmNewPassword!,
            currentRefreshToken);

        var pwResult = await _apiClient.ChangeMyPasswordAsync(request, ct);
        if (!pwResult.Success)
        {
            ModelState.AddModelError(string.Empty, pwResult.ErrorMessage ?? "Şifrə dəyişdirilə bilmədi. Cari şifrəni yoxlayın.");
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

        // Cari Admin sessiyasını yeni AccessToken + RefreshToken ilə yenilə (çıxış olmasın)
        if (!string.IsNullOrWhiteSpace(pwResult.AccessToken) && User.Identity is ClaimsIdentity existingIdentity)
        {
            var claims = existingIdentity.Claims
                .Where(c => c.Type != "AccessToken" && c.Type != "RefreshToken")
                .ToList();
            claims.Add(new Claim("AccessToken", pwResult.AccessToken));
            if (!string.IsNullOrWhiteSpace(pwResult.RefreshToken))
            {
                claims.Add(new Claim("RefreshToken", pwResult.RefreshToken));
            }
            var newPrincipal = new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                newPrincipal,
                new AuthenticationProperties
                {
                    IsPersistent = true,
                    ExpiresUtc = pwResult.ExpiresUtc.HasValue
                        ? new DateTimeOffset(pwResult.ExpiresUtc.Value)
                        : DateTimeOffset.UtcNow.AddMinutes(pwResult.ExpiresInMinutes ?? 120)
                });
        }

        TempData["Success"] = "Şifrə uğurla dəyişdirildi. Cari sessiyanız aktiv qaldı, digər bütün sessiyalar sonlandırıldı.";
        return RedirectToAction("Index", null, "password");
    }

    // GET /Profile/Avatar
    [HttpGet]
    public async Task<IActionResult> Avatar(CancellationToken ct)
    {
        var profile = await _apiClient.GetMyProfileAsync(ct);
        if (profile == null || string.IsNullOrWhiteSpace(profile.AvatarUrl))
            return NotFound();

        var media = await _apiClient.GetAvatarBytesAsync(profile.AvatarUrl, ct);
        if (media == null || media.Value.Bytes.Length == 0)
            return NotFound();

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Cache-Control"] = "no-store";
        return File(media.Value.Bytes, media.Value.ContentType);
    }

    // POST /Profile/UploadAvatar
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(2 * 1024 * 1024 + 65536)]
    public async Task<IActionResult> UploadAvatar(IFormFile? avatarFile, CancellationToken ct)
    {
        if (avatarFile == null || avatarFile.Length <= 0)
        {
            TempData["Error"] = "Zəhmət olmasa JPG, PNG və ya WebP formatında şəkil seçin.";
            return RedirectToAction("Index");
        }

        if (avatarFile.Length > 2 * 1024 * 1024)
        {
            TempData["Error"] = "Şəkil ölçüsü maksimum 2 MB ola bilər.";
            return RedirectToAction("Index");
        }

        await using var stream = avatarFile.OpenReadStream();
        var (avatarUrl, err) = await _apiClient.UploadMyAvatarAsync(
            stream,
            avatarFile.FileName,
            avatarFile.ContentType,
            ct);

        if (string.IsNullOrWhiteSpace(avatarUrl))
        {
            TempData["Error"] = err ?? "Profil şəkli yüklənə bilmədi.";
            return RedirectToAction("Index");
        }

        TempData["Success"] = "Profil şəkli uğurla yeniləndi.";
        return RedirectToAction("Index");
    }

    // POST /Profile/DeleteAvatar
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteAvatar(CancellationToken ct)
    {
        var (ok, err) = await _apiClient.DeleteMyAvatarAsync(ct);
        if (!ok)
        {
            TempData["Error"] = err ?? "Profil şəkli silinə bilmədi.";
            return RedirectToAction("Index");
        }

        TempData["Success"] = "Profil şəkli silindi.";
        return RedirectToAction("Index");
    }
}
