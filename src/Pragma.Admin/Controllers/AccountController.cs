using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Pragma.Admin.Models;
using Pragma.Admin.Services;
using Pragma.Domain.Enums;

namespace Pragma.Admin.Controllers;

[AllowAnonymous]
public class AccountController : Controller
{
    private readonly IPragmaApiClient _apiClient;
    private readonly IMemoryCache _memoryCache;

    public AccountController(IPragmaApiClient apiClient, IMemoryCache memoryCache)
    {
        _apiClient = apiClient;
        _memoryCache = memoryCache;
    }

    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true && User.IsInRole(UserRoles.Admin))
            return RedirectToAction("Index", "Dashboard");

        ViewData["ReturnUrl"] = returnUrl;
        return View(new LoginViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
    {
        if (!ModelState.IsValid)
            return View(model);

        var emailKey = (model.Email ?? string.Empty).Trim().ToLowerInvariant();
        var lockKey = $"admin_lock_{emailKey}";
        if (_memoryCache.TryGetValue(lockKey, out DateTimeOffset lockoutEnd) && lockoutEnd > DateTimeOffset.UtcNow)
        {
            var remainingMinutes = Math.Ceiling((lockoutEnd - DateTimeOffset.UtcNow).TotalMinutes);
            model.ErrorMessage = $"Çox sayda uğursuz cəhd edildi. Hesab müvəqqəti kilidlənib ({remainingMinutes} dəqiqə sonra yenidən cəhd edin).";
            return View(model);
        }

        var authResult = await _apiClient.LoginAsync(model.Email!, model.Password!);
        if (authResult == null)
        {
            var failKey = $"admin_fails_{emailKey}";
            var fails = _memoryCache.GetOrCreate(failKey, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15);
                return 0;
            });
            fails++;
            _memoryCache.Set(failKey, fails, TimeSpan.FromMinutes(15));

            if (fails >= 5)
            {
                _memoryCache.Set(lockKey, DateTimeOffset.UtcNow.AddMinutes(15), TimeSpan.FromMinutes(15));
                model.ErrorMessage = "5 dəfə yanlış şifrə daxil edildi. Təhlükəsizlik məqsədilə giriş 15 dəqiqə müddətinə kilidləndi.";
            }
            else
            {
                model.ErrorMessage = $"Email və ya şifrə yanlışdır. (Qalan cəhd sayı: {5 - fails})";
            }
            return View(model);
        }

        // Təhlükəsizlik: Admin Panelinə YALNIZ Admin rolu daxil ola bilər
        if (!authResult.User.Roles.Contains(UserRoles.Admin))
        {
            model.ErrorMessage = "Bu panelə daxil olmaq üçün yalnız Admin hüququnuz olmalıdır.";
            return View(model);
        }

        // Uğurlu giriş zamanı sayğacları təmizlə
        var cleanFailKey = $"admin_fails_{emailKey}";
        _memoryCache.Remove(cleanFailKey);
        _memoryCache.Remove(lockKey);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, authResult.User.Id.ToString()),
            new(ClaimTypes.Name, authResult.User.FullName),
            new(ClaimTypes.Email, authResult.User.Email),
            new("AccessToken", authResult.AccessToken),
            new("RefreshToken", authResult.RefreshToken ?? string.Empty)
        };

        foreach (var role in authResult.User.Roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(identity);

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            new AuthenticationProperties
            {
                IsPersistent = true,
                ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(authResult.ExpiresInMinutes)
            });

        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            return Redirect(returnUrl);

        return RedirectToAction("Index", "Dashboard");
    }

    [HttpGet]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Login");
    }

    [HttpPost]
    [ActionName("Logout")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> LogoutPost()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Login");
    }
}
