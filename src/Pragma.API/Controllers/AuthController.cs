using Asp.Versioning;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Pragma.API.Middlewares;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Auth;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;

namespace Pragma.API.Controllers;

[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/auth")]
[Route("api/auth")]
[ApiController]
public class AuthController : BaseApiController
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly IGoogleAuthService _googleAuthService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IAuthService _authService;
    private readonly ITokenService _tokenService;
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;
    private readonly IValidator<RegisterRequestDto> _registerValidator;
    private readonly IValidator<LoginRequestDto> _loginValidator;
    private readonly PasswordAttemptGuard _passwordGuard;

    public AuthController(
        UserManager<ApplicationUser> userManager,
        RoleManager<ApplicationRole> roleManager,
        IGoogleAuthService googleAuthService,
        ICurrentUserService currentUserService,
        IAuthService authService,
        ITokenService tokenService,
        IConfiguration configuration,
        IWebHostEnvironment environment,
        IValidator<RegisterRequestDto> registerValidator,
        IValidator<LoginRequestDto> loginValidator,
        PasswordAttemptGuard passwordGuard)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _googleAuthService = googleAuthService;
        _currentUserService = currentUserService;
        _authService = authService;
        _tokenService = tokenService;
        _configuration = configuration;
        _environment = environment;
        _registerValidator = registerValidator;
        _loginValidator = loginValidator;
        _passwordGuard = passwordGuard;
    }

    [EnableRateLimiting("auth")]
    [HttpPost("register")]
    public async Task<ActionResult<AuthResponseDto>> Register([FromBody] RegisterRequestDto request)
    {
        var validationResult = await _registerValidator.ValidateAsync(request);
        if (!validationResult.IsValid)
        {
            var problemDetails = new ValidationProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Validation Error",
                Detail = "Daxil edilən məlumatlarda uyğunsuzluq var.",
                Instance = HttpContext.Request.Path
            };

            foreach (var failure in validationResult.Errors)
            {
                var fieldName = failure.PropertyName;
                var formattedError = string.IsNullOrWhiteSpace(failure.ErrorCode) || failure.ErrorCode == failure.ErrorMessage
                    ? failure.ErrorMessage
                    : $"{failure.ErrorCode}: {failure.ErrorMessage}";

                if (problemDetails.Errors.TryGetValue(fieldName, out var existing))
                {
                    problemDetails.Errors[fieldName] = existing.Append(formattedError).ToArray();
                }
                else
                {
                    problemDetails.Errors[fieldName] = new[] { formattedError };
                }
            }

            problemDetails.Extensions["traceId"] = HttpContext.TraceIdentifier;
            return BadRequest(problemDetails);
        }

        // Təhlükəsizlik qaydası: İctimai qeydiyyat yalnız Student və ya (admin təsdiqi gözləyən) Instructor yaradır.
        // Teacher, Admin və digər rollar göndərilərsə 400 Bad Request qaytarılır.
        if (!UserRoles.IsPublicRegistrationRole(request.Role))
        {
            var problemDetails = new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["Role"] = new[] { $"{PasswordPolicy.CodeInvalidRole}: İctimai qeydiyyat yalnız 'Student' və ya 'Instructor' rolunu qəbul edir." }
            })
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Auth.InvalidRole",
                Detail = "İctimai qeydiyyat yalnız 'Student' və ya 'Instructor' rolunu qəbul edir.",
                Instance = HttpContext.Request.Path
            };
            problemDetails.Extensions["traceId"] = HttpContext.TraceIdentifier;
            return BadRequest(problemDetails);
        }

        var existingUser = await _userManager.FindByEmailAsync(request.Email);
        if (existingUser != null)
        {
            var problemDetails = new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["Email"] = new[] { $"{PasswordPolicy.CodeEmailExists}: Bu email ünvanı ilə artıq qeydiyyatdan keçilib." }
            })
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Auth.EmailExists",
                Detail = "Bu email ünvanı ilə artıq qeydiyyatdan keçilib.",
                Instance = HttpContext.Request.Path
            };
            problemDetails.Extensions["traceId"] = HttpContext.TraceIdentifier;
            return BadRequest(problemDetails);
        }

        var user = new ApplicationUser
        {
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            Email = request.Email.Trim().ToLowerInvariant(),
            UserName = request.Email.Trim().ToLowerInvariant(),
            EmailConfirmed = false,
            IsActive = true
        };

        var isInstructor = string.Equals(request.Role, UserRoles.Instructor, StringComparison.OrdinalIgnoreCase);
        user.IsPendingInstructorApproval = isInstructor;

        var createResult = await _userManager.CreateAsync(user, request.Password);
        if (!createResult.Succeeded)
        {
            var problemDetails = new ValidationProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Auth.CreationFailed",
                Detail = "İstifadəçi yaradılarkən xəta baş verdi.",
                Instance = HttpContext.Request.Path
            };

            foreach (var err in createResult.Errors)
            {
                var key = err.Code.Contains("Password", StringComparison.OrdinalIgnoreCase) ? "Password"
                    : err.Code.Contains("Email", StringComparison.OrdinalIgnoreCase) ? "Email"
                    : err.Code.Contains("UserName", StringComparison.OrdinalIgnoreCase) ? "Email"
                    : "General";

                if (problemDetails.Errors.TryGetValue(key, out var existing))
                {
                    problemDetails.Errors[key] = existing.Append(err.Description).ToArray();
                }
                else
                {
                    problemDetails.Errors[key] = new[] { err.Description };
                }
            }

            problemDetails.Extensions["traceId"] = HttpContext.TraceIdentifier;
            return BadRequest(problemDetails);
        }

        var role = isInstructor ? UserRoles.Instructor : UserRoles.Student;
        if (!await _roleManager.RoleExistsAsync(role))
        {
            await _roleManager.CreateAsync(new ApplicationRole(role));
        }

        await _userManager.AddToRoleAsync(user, role);

        var roles = new[] { role };
        var passwordExpiryMinutes = int.TryParse(_configuration["Jwt:PasswordLoginExpiryMinutes"], out var pMinutes) && pMinutes > 0
            ? pMinutes
            : (int.TryParse(_configuration["Jwt:ExpiryMinutes"], out var oldM) ? oldM : 60);

        var tokenResult = await _tokenService.GenerateTokensAsync(
            user.Id,
            user.Email!,
            user.FullName,
            roles,
            GetIpAddress(),
            GetUserAgent(),
            customExpiryMinutes: passwordExpiryMinutes,
            cancellationToken: HttpContext.RequestAborted);

        SetRefreshTokenCookie(tokenResult);

        var response = new AuthResponseDto(
            AccessToken: tokenResult.AccessToken,
            ExpiresInMinutes: tokenResult.ExpiresInMinutes,
            User: new UserDto(user.Id, user.Email!, user.FirstName, user.LastName, user.FullName, user.ProfilePictureUrl, roles, user.IsPro && (user.ProExpiresAtUtc == null || user.ProExpiresAtUtc > DateTime.UtcNow), user.IsPendingInstructorApproval),
            ExpiresUtc: tokenResult.ExpiresUtc,
            RefreshTokenExpiresUtc: tokenResult.RefreshTokenExpiresUtc
        );

        return Ok(response);
    }

    [EnableRateLimiting("auth")]
    [HttpPost("login")]
    public async Task<ActionResult<AuthResponseDto>> Login([FromBody] LoginRequestDto request)
    {
        var validationResult = await _loginValidator.ValidateAsync(request);
        if (!validationResult.IsValid)
        {
            var errors = string.Join("; ", validationResult.Errors.Select(e => e.ErrorMessage));
            return HandleResult(Result<AuthResponseDto>.Failure(Error.Validation("Auth.ValidationFailed", errors)));
        }

        var user = await _userManager.FindByEmailAsync(request.Email.Trim().ToLowerInvariant());
        if (user == null || user.IsDeleted)
        {
            return HandleResult(Result<AuthResponseDto>.Failure(Error.Unauthorized("Auth.InvalidCredentials", "Email və ya şifrə yanlışdır.")));
        }

        if (!user.IsActive)
        {
            return HandleResult(Result<AuthResponseDto>.Failure(Error.Forbidden("Auth.Deactivated", "Hesab deaktiv edilib.")));
        }

        var attempt = await _passwordGuard.VerifyAsync(user, request.Password,
            Error.Unauthorized("Auth.InvalidCredentials", "Email və ya şifrə yanlışdır."));
        if (!attempt.Succeeded)
        {
            return HandleResult(Result<AuthResponseDto>.Failure(attempt.Error!));
        }

        var roles = await _userManager.GetRolesAsync(user);
        var passwordExpiryMinutes = int.TryParse(_configuration["Jwt:PasswordLoginExpiryMinutes"], out var loginPMinutes) && loginPMinutes > 0
            ? loginPMinutes
            : (int.TryParse(_configuration["Jwt:ExpiryMinutes"], out var oldLoginM) ? oldLoginM : 60);

        var tokenResult = await _tokenService.GenerateTokensAsync(
            user.Id,
            user.Email!,
            user.FullName,
            roles,
            GetIpAddress(),
            GetUserAgent(),
            customExpiryMinutes: passwordExpiryMinutes,
            cancellationToken: HttpContext.RequestAborted);

        SetRefreshTokenCookie(tokenResult);

        var response = new AuthResponseDto(
            AccessToken: tokenResult.AccessToken,
            ExpiresInMinutes: tokenResult.ExpiresInMinutes,
            User: new UserDto(user.Id, user.Email!, user.FirstName, user.LastName, user.FullName, user.ProfilePictureUrl, roles, user.IsPro && (user.ProExpiresAtUtc == null || user.ProExpiresAtUtc > DateTime.UtcNow), user.IsPendingInstructorApproval),
            ExpiresUtc: tokenResult.ExpiresUtc,
            RefreshTokenExpiresUtc: tokenResult.RefreshTokenExpiresUtc
        );

        return Ok(response);
    }

    [EnableRateLimiting("auth")]
    [HttpPost("google")]
    [HttpPost("google-login")]
    [ProducesResponseType(typeof(AuthResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GoogleLogin(
        [FromBody] GoogleLoginRequestDto request,
        CancellationToken ct)
    {
        var hasAccessToken = !string.IsNullOrWhiteSpace(request.AccessToken);
        if (!hasAccessToken && string.IsNullOrWhiteSpace(request.IdToken))
        {
            return HandleResult(Result<TokenResultDto>.Failure(Error.Validation("Auth.GoogleTokenRequired", "Google IdToken or AccessToken is required.")));
        }

        var result = hasAccessToken
            ? await _authService.GoogleAccessTokenLoginAsync(request.AccessToken!, GetIpAddress(), GetUserAgent(), ct)
            : await _authService.GoogleLoginAsync(request.IdToken!, GetIpAddress(), GetUserAgent(), ct);
        if (result.IsFailure)
        {
            return HandleResult(result);
        }

        SetRefreshTokenCookie(result.Value);
        return Ok(AuthResponseDto.From(result.Value));
    }

    [EnableRateLimiting("auth")]
    [HttpPost("passwordless/request")]
    public async Task<IActionResult> PasswordlessRequest(
        [FromBody] PasswordlessRequestDto dto,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(dto.Email))
        {
            return HandleResult(Result<bool>.Failure(Error.Validation("Auth.EmailRequired", "Email is required.")));
        }

        await _authService.RequestPasswordlessCodeAsync(dto.Email, GetIpAddress(), ct);

        return Accepted(new
        {
            message = "If the email address is valid, a 6-digit verification code has been dispatched."
        });
    }

    [EnableRateLimiting("auth")]
    [HttpPost("passwordless/verify")]
    [ProducesResponseType(typeof(AuthResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> PasswordlessVerify(
        [FromBody] PasswordlessVerifyDto dto,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(dto.Email) || string.IsNullOrWhiteSpace(dto.Code))
        {
            return HandleResult(Result<TokenResultDto>.Failure(Error.Validation("Auth.ParametersRequired", "Email and 6-digit code are required.")));
        }

        var result = await _authService.VerifyPasswordlessCodeAsync(dto.Email, dto.Code, GetIpAddress(), GetUserAgent(), ct);
        if (result.IsFailure)
        {
            return HandleResult(result);
        }

        SetRefreshTokenCookie(result.Value);
        return Ok(AuthResponseDto.From(result.Value));
    }

    [EnableRateLimiting(SessionRateLimitPolicy.Name)]
    [HttpPost("refresh")]
    [ProducesResponseType(typeof(AuthResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> RefreshToken(CancellationToken ct)
    {
        var rawToken = ReadRefreshTokenCookie();
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            return HandleResult(Result<TokenResultDto>.Failure(Error.Unauthorized("Auth.RefreshTokenMissing", "Refresh token is missing.")));
        }

        var result = await _tokenService.RotateRefreshTokenAsync(rawToken, GetIpAddress(), GetUserAgent(), ct);
        if (result.IsFailure)
        {
            ClearRefreshTokenCookie();
            return HandleResult(result);
        }

        SetRefreshTokenCookie(result.Value);
        return Ok(AuthResponseDto.From(result.Value));
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var rawToken = ReadRefreshTokenCookie();
        if (!string.IsNullOrWhiteSpace(rawToken))
        {
            await _tokenService.RevokeRefreshTokenAsync(rawToken, ct);
        }

        ClearRefreshTokenCookie();
        return Ok(new { message = "Logged out successfully." });
    }

    [Authorize]
    [HttpPost("logout-all")]
    public async Task<IActionResult> LogoutAll(CancellationToken ct)
    {
        var currentUserId = _currentUserService.UserId;
        if (currentUserId.HasValue)
        {
            await _tokenService.RevokeAllUserTokensAsync(currentUserId.Value, ct);
        }

        ClearRefreshTokenCookie();
        return Ok(new { message = "All active sessions revoked successfully." });
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> GetCurrentUser(CancellationToken ct)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue)
        {
            return HandleResult(Result<CurrentUserDto>.Failure(Error.Unauthorized("Auth.NotLoggedIn", "User is not logged in.")));
        }

        var result = await _authService.GetCurrentUserAsync(currentUserId.Value, ct);
        return HandleResult(result);
    }

    private void SetRefreshTokenCookie(TokenResultDto tokens)
    {
        var cookieOptions = new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps || _environment.IsProduction(),
            SameSite = SameSiteMode.Strict,
            Expires = tokens.RefreshTokenExpiresUtc ?? tokens.ExpiresUtc,
            Path = "/"
        };
        Response.Cookies.Append("pragma_rt", tokens.RefreshToken, cookieOptions);
    }

    private string? ReadRefreshTokenCookie() =>
        Request.Cookies.TryGetValue("pragma_rt", out var rawToken) ? rawToken : null;

    private void ClearRefreshTokenCookie()
    {
        var cookieOptions = new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps || _environment.IsProduction(),
            SameSite = SameSiteMode.Strict,
            Path = "/"
        };
        Response.Cookies.Delete("pragma_rt", cookieOptions);
    }

    private string? GetIpAddress() => HttpContext.Connection.RemoteIpAddress?.ToString();

    private string? GetUserAgent() => Request.Headers.UserAgent.ToString();
}
