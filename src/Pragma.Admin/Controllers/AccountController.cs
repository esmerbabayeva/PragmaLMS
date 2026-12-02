using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pragma.Admin.Models;
using Pragma.Admin.Services;
using Pragma.Domain.Enums;

namespace Pragma.Admin.Controllers;

[AllowAnonymous]
public class AccountController : Controller
{
    private readonly IPragmaApiClient _apiClient;

    public AccountController(IPragmaApiClient apiClient)
    {
        _apiClient = apiClient;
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

        var outcome = await _apiClient.LoginDetailedAsync(model.Email!, model.Password!, HttpContext.RequestAborted);
        var authResult = outcome.Auth;
        if (authResult == null)
        {
            model.Password = string.Empty;
            model.ErrorMessage = DescribeLoginFailure(outcome);
            model.LockoutSecondsRemaining = outcome.IsLockedOut ? outcome.RetryAfterSeconds : null;
            return View(model);
        }

        // Təhlükəsizlik: Admin Panelinə YALNIZ Admin rolu daxil ola bilər
        if (!authResult.User.Roles.Contains(UserRoles.Admin))
        {
            model.ErrorMessage = "Bu panelə daxil olmaq üçün yalnız Admin hüququnuz olmalıdır.";
            return View(model);
        }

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

    public static string DescribeLoginFailure(ApiLoginOutcome outcome)
    {
        if (outcome.IsApiUnreachable)
            return ApiUnavailability.Message;
        if (outcome.IsLockedOut)
            return $"3 dəfə yanlış şifrə daxil edildi. Giriş {outcome.RetryAfterSeconds} saniyəlik kilidləndi.";
        if (outcome.StatusCode == StatusCodes.Status401Unauthorized && outcome.RemainingAttempts.HasValue)
            return $"Email və ya şifrə yanlışdır. (Qalan cəhd sayı: {outcome.RemainingAttempts})";
        if (outcome.StatusCode == StatusCodes.Status403Forbidden && !string.IsNullOrWhiteSpace(outcome.Message))
            return outcome.Message!;
        return "Email və ya şifrə yanlışdır.";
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
