using Asp.Versioning;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Account;

namespace Pragma.API.Controllers;

/// <summary>
/// Cari istifadəçinin hesab idarəetmə əməliyyatları.
/// Profil yeniləmə, e-poçt dəyişmə, şifrə dəyişmə, üstünlüklər, bütün cihazlardan çıxış.
/// </summary>
[Authorize]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/account")]
[Route("api/account")]
[ApiController]
public class AccountController : BaseApiController
{
    private readonly IAccountService _accountService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IWebHostEnvironment _environment;
    private readonly IValidator<UpdateProfileRequest> _profileValidator;
    private readonly IValidator<ChangeEmailRequest> _emailValidator;
    private readonly IValidator<ConfirmEmailChangeRequest> _confirmEmailValidator;
    private readonly IValidator<ChangePasswordRequest> _passwordValidator;
    private readonly IValidator<UpdatePreferencesRequest> _preferencesValidator;
    private readonly IValidator<SetInitialPasswordRequest>? _setPasswordValidator;

    public AccountController(
        IAccountService accountService,
        ICurrentUserService currentUserService,
        IWebHostEnvironment environment,
        IValidator<UpdateProfileRequest> profileValidator,
        IValidator<ChangeEmailRequest> emailValidator,
        IValidator<ConfirmEmailChangeRequest> confirmEmailValidator,
        IValidator<ChangePasswordRequest> passwordValidator,
        IValidator<UpdatePreferencesRequest> preferencesValidator,
        IValidator<SetInitialPasswordRequest>? setPasswordValidator = null)
    {
        _accountService = accountService;
        _currentUserService = currentUserService;
        _environment = environment;
        _profileValidator = profileValidator;
        _emailValidator = emailValidator;
        _confirmEmailValidator = confirmEmailValidator;
        _passwordValidator = passwordValidator;
        _preferencesValidator = preferencesValidator;
        _setPasswordValidator = setPasswordValidator;
    }

    /// <summary>
    /// Cari istifadəçinin profil məlumatlarını qaytarır.
    /// </summary>
    [HttpGet("me")]
    [ProducesResponseType(typeof(AccountProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AccountProfileDto>> GetMe(CancellationToken ct)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
            return HandleResult(Result<AccountProfileDto>.Failure(
                Error.Unauthorized("Account.Unauthorized", "İstifadəçi təsdiqlənməyib.")));

        var result = await _accountService.GetProfileAsync(userId.Value, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Ad, soyad, telefon, bio yeniləmə. E-poçt və rol dəyişdirilmir (mass-assignment qoruması).
    /// </summary>
    [HttpPut("profile")]
    [ProducesResponseType(typeof(AccountProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AccountProfileDto>> UpdateProfile(
        [FromBody] UpdateProfileRequest request, CancellationToken ct)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
            return HandleResult(Result<AccountProfileDto>.Failure(
                Error.Unauthorized("Account.Unauthorized", "İstifadəçi təsdiqlənməyib.")));

        var validation = await _profileValidator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return BadRequest(ValidationProblem(validation));

        var result = await _accountService.UpdateProfileAsync(userId.Value, request, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// E-poçt ünvanını dəyişdirmək üçün yeni e-poçta təsdiq linki göndərir. Cari parol tələb olunur.
    /// </summary>
    [HttpPut("email")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(EmailChangeInitiatedDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<EmailChangeInitiatedDto>> ChangeEmail(
        [FromBody] ChangeEmailRequest request, CancellationToken ct)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
            return HandleResult(Result<EmailChangeInitiatedDto>.Failure(
                Error.Unauthorized("Account.Unauthorized", "İstifadəçi təsdiqlənməyib.")));

        var validation = await _emailValidator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return BadRequest(ValidationProblem(validation));

        var result = await _accountService.ChangeEmailAsync(userId.Value, request, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Gözləyən e-poçt dəyişikliyi üçün təsdiq linkini yenidən göndərir.
    /// </summary>
    [HttpPost("email/resend")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(EmailChangeInitiatedDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<EmailChangeInitiatedDto>> ResendEmailChange(CancellationToken ct)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
            return HandleResult(Result<EmailChangeInitiatedDto>.Failure(
                Error.Unauthorized("Account.Unauthorized", "İstifadəçi təsdiqlənməyib.")));

        var result = await _accountService.ResendEmailChangeAsync(userId.Value, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Gözləyən e-poçt dəyişikliyini ləğv edir.
    /// </summary>
    [HttpDelete("email/pending")]
    [HttpPost("email/cancel")]
    [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<bool>> CancelEmailChange(CancellationToken ct)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
            return HandleResult(Result<bool>.Failure(
                Error.Unauthorized("Account.Unauthorized", "İstifadəçi təsdiqlənməyib.")));

        var result = await _accountService.CancelEmailChangeAsync(userId.Value, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// E-poçta göndərilən təsdiq linki vasitəsilə e-poçt dəyişikliyini tamamlayır.
    /// UserName/NormalizedEmail uyğunluğu qorunur və bütün refresh token-lər ləğv edilir.
    /// </summary>
    [AllowAnonymous]
    [HttpGet("confirm-email")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ConfirmEmailGet(
        [FromQuery] Guid userId,
        [FromQuery] string newEmail,
        [FromQuery] string token,
        CancellationToken ct)
    {
        var req = new ConfirmEmailChangeRequest(userId, newEmail, token);
        var validation = await _confirmEmailValidator.ValidateAsync(req, ct);
        if (!validation.IsValid)
        {
            if (AcceptsJson())
                return BadRequest(ValidationProblem(validation));

            return Redirect("/portal/index.html?emailConfirmed=0");
        }

        var result = await _accountService.ConfirmEmailChangeAsync(userId, newEmail, token, ct);
        if (AcceptsJson())
            return HandleResult(result);

        return result.IsSuccess
            ? Redirect("/portal/index.html?emailConfirmed=1")
            : Redirect("/portal/index.html?emailConfirmed=0");
    }

    /// <summary>
    /// JSON API vasitəsilə e-poçt dəyişikliyi təsdiqini tamamlayır.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("confirm-email")]
    [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<bool>> ConfirmEmailPost(
        [FromBody] ConfirmEmailChangeRequest request, CancellationToken ct)
    {
        var validation = await _confirmEmailValidator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return BadRequest(ValidationProblem(validation));

        var result = await _accountService.ConfirmEmailChangeAsync(request.UserId, request.NewEmail, request.Token, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Şifrəni dəyişdirir. RegisterRequestValidator ilə eyni siyasət tətbiq edilir.
    /// Cari sessiya qorunur və yeni token cütü qaytarılır; digər bütün sessiyalar ləğv edilir.
    /// </summary>
    [HttpPut("password")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(ChangePasswordResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ChangePasswordResultDto>> ChangePassword(
        [FromBody] ChangePasswordRequest request, CancellationToken ct)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
            return HandleResult(Result<ChangePasswordResultDto>.Failure(
                Error.Unauthorized("Account.Unauthorized", "İstifadəçi təsdiqlənməyib.")));

        var validation = await _passwordValidator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return BadRequest(ValidationProblem(validation));

        var currentRefreshToken = !string.IsNullOrWhiteSpace(request.CurrentRefreshToken)
            ? request.CurrentRefreshToken
            : (Request.Cookies.TryGetValue("pragma_rt", out var cookieRt) ? cookieRt : null);

        var result = await _accountService.ChangePasswordAsync(
            userId.Value,
            request,
            currentRefreshToken,
            HttpContext?.Connection?.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.ToString(),
            ct);

        if (result.IsSuccess && !string.IsNullOrWhiteSpace(result.Value.RefreshToken) && result.Value.ExpiresUtc.HasValue)
        {
            Response.Cookies.Append("pragma_rt", result.Value.RefreshToken, new CookieOptions
            {
                HttpOnly = true,
                Secure = Request.IsHttps || _environment.IsProduction(),
                SameSite = SameSiteMode.Strict,
                Expires = result.Value.ExpiresUtc.Value,
                Path = "/"
            });
        }

        return HandleResult(result);
    }

    /// <summary>
    /// Google və ya şifrəsiz qeydiyyatdan keçmiş hesab üçün ilkin şifrə təyin edir və cari sessiya üçün yeni token cütü qaytarır.
    /// </summary>
    [HttpPost("set-password")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(ChangePasswordResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ChangePasswordResultDto>> SetInitialPassword(
        [FromBody] SetInitialPasswordRequest request, CancellationToken ct)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
            return HandleResult(Result<ChangePasswordResultDto>.Failure(
                Error.Unauthorized("Account.Unauthorized", "İstifadəçi təsdiqlənməyib.")));

        if (_setPasswordValidator != null)
        {
            var validation = await _setPasswordValidator.ValidateAsync(request, ct);
            if (!validation.IsValid)
                return BadRequest(ValidationProblem(validation));
        }

        var currentRefreshToken = !string.IsNullOrWhiteSpace(request.CurrentRefreshToken)
            ? request.CurrentRefreshToken
            : (Request.Cookies.TryGetValue("pragma_rt", out var cookieRt) ? cookieRt : null);

        var result = await _accountService.SetInitialPasswordAsync(
            userId.Value,
            request,
            currentRefreshToken,
            HttpContext?.Connection?.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.ToString(),
            ct);

        if (result.IsSuccess && !string.IsNullOrWhiteSpace(result.Value.RefreshToken) && result.Value.ExpiresUtc.HasValue)
        {
            Response.Cookies.Append("pragma_rt", result.Value.RefreshToken, new CookieOptions
            {
                HttpOnly = true,
                Secure = Request.IsHttps || _environment.IsProduction(),
                SameSite = SameSiteMode.Strict,
                Expires = result.Value.ExpiresUtc.Value,
                Path = "/"
            });
        }

        return HandleResult(result);
    }

    /// <summary>
    /// Cari istifadəçinin üstünlüklərini (dil, tema, bildirişlər, öyrənmə, məxfilik) qaytarır.
    /// </summary>
    [HttpGet("preferences")]
    [ProducesResponseType(typeof(AccountPreferencesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AccountPreferencesDto>> GetPreferences(CancellationToken ct)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
            return HandleResult(Result<AccountPreferencesDto>.Failure(
                Error.Unauthorized("Account.Unauthorized", "İstifadəçi təsdiqlənməyib.")));

        var result = await _accountService.GetPreferencesAsync(userId.Value, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// İnterfeys dili, tema, bildiriş, öyrənmə və məxfilik üstünlüklərini DB-də saxlayır.
    /// </summary>
    [HttpPut("preferences")]
    [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<bool>> UpdatePreferences(
        [FromBody] UpdatePreferencesRequest request, CancellationToken ct)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
            return HandleResult(Result<bool>.Failure(
                Error.Unauthorized("Account.Unauthorized", "İstifadəçi təsdiqlənməyib.")));

        var validation = await _preferencesValidator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return BadRequest(ValidationProblem(validation));

        var result = await _accountService.UpdatePreferencesAsync(userId.Value, request, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Bütün cihazlardan çıxış. Bütün aktiv refresh token-lər ləğv edilir.
    /// </summary>
    [HttpPost("logout-all")]
    [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<bool>> LogoutAll(CancellationToken ct)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
            return HandleResult(Result<bool>.Failure(
                Error.Unauthorized("Account.Unauthorized", "İstifadəçi təsdiqlənməyib.")));

        var result = await _accountService.LogoutAllDevicesAsync(userId.Value, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Bütün digər cihazlardan çıxış. Cari brauzer sessiyası qalır və yeni token cütü qaytarılır.
    /// </summary>
    [HttpPost("logout-other-devices")]
    [ProducesResponseType(typeof(ChangePasswordResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ChangePasswordResultDto>> LogoutOtherDevices(
        [FromBody] LogoutOtherDevicesRequest? request, CancellationToken ct)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
            return HandleResult(Result<ChangePasswordResultDto>.Failure(
                Error.Unauthorized("Account.Unauthorized", "İstifadəçi təsdiqlənməyib.")));

        var currentRefreshToken = !string.IsNullOrWhiteSpace(request?.CurrentRefreshToken)
            ? request.CurrentRefreshToken
            : (Request.Cookies.TryGetValue("pragma_rt", out var cookieRt) ? cookieRt : null);

        var result = await _accountService.LogoutOtherDevicesAsync(
            userId.Value,
            currentRefreshToken,
            HttpContext?.Connection?.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.ToString(),
            ct);

        if (result.IsSuccess && !string.IsNullOrWhiteSpace(result.Value.RefreshToken) && result.Value.ExpiresUtc.HasValue)
        {
            Response.Cookies.Append("pragma_rt", result.Value.RefreshToken, new CookieOptions
            {
                HttpOnly = true,
                Secure = Request.IsHttps || _environment.IsProduction(),
                SameSite = SameSiteMode.Strict,
                Expires = result.Value.ExpiresUtc.Value,
                Path = "/"
            });
        }

        return HandleResult(result);
    }

    /// <summary>
    /// İstifadəçinin ictimai profilini məxfilik üstünlüklərinə uyğun qaytarır.
    /// </summary>
    [AllowAnonymous]
    [HttpGet("users/{id:guid}/public-profile")]
    [ProducesResponseType(typeof(PublicProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PublicProfileDto>> GetPublicProfile(Guid id, CancellationToken ct)
    {
        var result = await _accountService.GetPublicProfileAsync(id, _currentUserService.UserId, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// İstifadəçinin profil şəklini yükləyir və ya yeniləyir (JPG, PNG, WebP, maksimum 2 MB).
    /// </summary>
    [HttpPost("avatar")]
    [EnableRateLimiting("auth")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(2 * 1024 * 1024 + 65536)]
    [RequestFormLimits(MultipartBodyLengthLimit = 2 * 1024 * 1024 + 65536)]
    [ProducesResponseType(typeof(AvatarUpdatedDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    public async Task<ActionResult<AvatarUpdatedDto>> UploadAvatar(IFormFile? file, CancellationToken ct)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
            return HandleResult(Result<AvatarUpdatedDto>.Failure(
                Error.Unauthorized("Account.Unauthorized", "İstifadəçi təsdiqlənməyib.")));

        var uploadedFile = file ?? (Request.HasFormContentType ? Request.Form.Files.FirstOrDefault() : null);
        if (uploadedFile == null || uploadedFile.Length <= 0)
            return HandleResult(Result<AvatarUpdatedDto>.Failure(
                Error.Validation("Avatar.Empty", "Şəkil faylı seçilməyib və ya boşdur.")));

        if (uploadedFile.Length > 2 * 1024 * 1024)
            return HandleResult(Result<AvatarUpdatedDto>.Failure(
                Error.Validation("Avatar.TooLarge", "Şəkil ölçüsü maksimum 2 MB ola bilər.")));

        await using var stream = uploadedFile.OpenReadStream();
        var result = await _accountService.UploadAvatarAsync(userId.Value, stream, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// İstifadəçinin profil şəklini silir.
    /// </summary>
    [HttpDelete("avatar")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<bool>> DeleteAvatar(CancellationToken ct)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
            return HandleResult(Result<bool>.Failure(
                Error.Unauthorized("Account.Unauthorized", "İstifadəçi təsdiqlənməyib.")));

        var result = await _accountService.DeleteAvatarAsync(userId.Value, ct);
        return HandleResult(result);
    }

    private bool AcceptsJson()
    {
        var accept = Request.Headers.Accept.ToString();
        return accept.Contains("application/json", StringComparison.OrdinalIgnoreCase);
    }

    // Validation Problem Details köməkçi metodu
    private ValidationProblemDetails ValidationProblem(FluentValidation.Results.ValidationResult v)
    {
        var pd = new ValidationProblemDetails
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Validation Error",
            Detail = "One or more validation errors occurred.",
            Instance = HttpContext?.Request?.Path
        };
        foreach (var e in v.Errors)
        {
            if (pd.Errors.TryGetValue(e.PropertyName, out var existing))
                pd.Errors[e.PropertyName] = [.. existing, e.ErrorMessage];
            else
                pd.Errors[e.PropertyName] = [e.ErrorMessage];
        }
        pd.Extensions["traceId"] = HttpContext?.TraceIdentifier;
        return pd;
    }
}
