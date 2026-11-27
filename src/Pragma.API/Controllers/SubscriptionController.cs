using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Pragma.Application.Common;
using Pragma.Application.Contracts;

namespace Pragma.API.Controllers;

/// <summary>
/// Tələbə və istifadəçilər üçün Pro abunəlik, status yoxlanışı və abunəliyin idarəsi.
/// </summary>
[Authorize]
[Route("api/subscription")]
public class SubscriptionController : BaseApiController
{
    private readonly ISubscriptionService _subscriptionService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;

    public SubscriptionController(
        ISubscriptionService subscriptionService,
        ICurrentUserService currentUserService,
        IConfiguration configuration,
        IWebHostEnvironment environment)
    {
        _subscriptionService = subscriptionService;
        _currentUserService = currentUserService;
        _configuration = configuration;
        _environment = environment;
    }

    /// <summary>
    /// Cari istifadəçinin Pro abunəlik statusunu, qalan günləri və plan məlumatını qaytarır.
    /// </summary>
    [HttpGet("status")]
    public async Task<ActionResult<SubscriptionStatusDto>> GetStatus(CancellationToken ct)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
            return HandleResult(Result<SubscriptionStatusDto>.Failure(Error.Unauthorized("İstifadəçi təsdiqlənməyib.")));

        var result = await _subscriptionService.GetStatusAsync(userId.Value, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Cari istifadəçini Pro abunəliyə yüksəldir (Server sabit 30 gün təyin edir).
    /// Yalnız Subscription:AllowDemoUpgrade=true olduqda işləyir (Development-də default true, digər mühitlərdə false).
    /// </summary>
    [HttpPost("upgrade")]
    public async Task<ActionResult<SubscriptionStatusDto>> Upgrade(CancellationToken ct)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
            return HandleResult(Result<SubscriptionStatusDto>.Failure(Error.Unauthorized("İstifadəçi təsdiqlənməyib.")));

        // Yalnız Subscription:AllowDemoUpgrade=true olduqda işləyir (Development default true, Production default false)
        var allowDemoConfig = _configuration["Subscription:AllowDemoUpgrade"];
        bool isAllowed = !string.IsNullOrWhiteSpace(allowDemoConfig)
            ? bool.TryParse(allowDemoConfig, out var parsed) && parsed
            : _environment.IsDevelopment();

        if (!isAllowed)
        {
            return HandleResult(Result<SubscriptionStatusDto>.Failure(
                Error.Forbidden("Subscription.DemoUpgradeDisabled", "Demo Pro yüksəldilməsi bu mühitdə söndürülüb.")));
        }

        var result = await _subscriptionService.UpgradeToProAsync(userId.Value, ct);
        return HandleResult(result);
    }

    /// <summary>
    /// Cari istifadəçinin Pro abunəliyini ləğv edir və Free plana qaytarır.
    /// </summary>
    [HttpPost("cancel")]
    public async Task<ActionResult<SubscriptionStatusDto>> Cancel(CancellationToken ct)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
            return HandleResult(Result<SubscriptionStatusDto>.Failure(Error.Unauthorized("İstifadəçi təsdiqlənməyib.")));

        var result = await _subscriptionService.CancelSubscriptionAsync(userId.Value, ct);
        return HandleResult(result);
    }
}
