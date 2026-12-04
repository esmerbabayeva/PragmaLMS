using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Pragma.API.Configuration;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.Subscription;

namespace Pragma.API.Controllers;

/// <summary>
/// Pro abunəlik: planlar, sandbox ödəniş (checkout → kart → 3D Secure), ödəniş tarixçəsi, status və ləğv.
/// </summary>
[Authorize]
[Route("api/subscription")]
public class SubscriptionController : BaseApiController
{
    private readonly ISubscriptionService _subscriptionService;
    private readonly IProCheckoutService _checkoutService;
    private readonly IProRenewalService? _renewalService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;

    public SubscriptionController(
        ISubscriptionService subscriptionService,
        IProCheckoutService checkoutService,
        ICurrentUserService currentUserService,
        IConfiguration configuration,
        IWebHostEnvironment environment,
        IProRenewalService? renewalService = null)
    {
        _subscriptionService = subscriptionService;
        _checkoutService = checkoutService;
        _currentUserService = currentUserService;
        _configuration = configuration;
        _environment = environment;
        _renewalService = renewalService;
    }

    /// <summary>
    /// Cari istifadəçinin Pro abunəlik statusunu, qalan günləri və plan məlumatını qaytarır.
    /// </summary>
    [HttpGet("status")]
    [ProducesResponseType(typeof(SubscriptionStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<SubscriptionStatusDto>> GetStatus(CancellationToken ct)
    {
        if (_currentUserService.UserId is not { } userId)
            return Unauthenticated<SubscriptionStatusDto>();

        return HandleResult(await _subscriptionService.GetStatusAsync(userId, ct));
    }

    /// <summary>
    /// Pro planlarını (aylıq 19.90 AZN, illik 179 AZN) qiymət, müddət və qənaət faizi ilə qaytarır.
    /// </summary>
    [AllowAnonymous]
    [HttpGet("plans")]
    [ProducesResponseType(typeof(IReadOnlyList<ProPlanDto>), StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<ProPlanDto>> GetPlans() => Ok(_checkoutService.GetPlans());

    /// <summary>
    /// Seçilmiş plan üçün 30 dəqiqəlik ödəniş sessiyası açır. Pro hələ verilmir.
    /// Nümunə: <c>{ "plan": "yearly" }</c>. Sandbox ödəniş söndürülübsə 403 (Subscription.PaymentsDisabled).
    /// </summary>
    [HttpPost("checkout")]
    [EnableRateLimiting("payments")]
    [ProducesResponseType(typeof(CheckoutDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<CheckoutDto>> CreateCheckout([FromBody] CreateCheckoutRequest request, CancellationToken ct)
    {
        if (_currentUserService.UserId is not { } userId)
            return Unauthenticated<CheckoutDto>();
        if (!SandboxPayments.IsEnabled(_configuration, _environment))
            return PaymentsDisabled();

        return HandleResult(await _checkoutService.CreateCheckoutAsync(userId, request, ct));
    }

    /// <summary>
    /// Ödəniş sessiyasının cari vəziyyətini qaytarır (yalnız sahibi üçün).
    /// </summary>
    [HttpGet("checkout/{paymentId:guid}")]
    [ProducesResponseType(typeof(CheckoutDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CheckoutDto>> GetCheckout(Guid paymentId, CancellationToken ct)
    {
        if (_currentUserService.UserId is not { } userId)
            return Unauthenticated<CheckoutDto>();

        return HandleResult(await _checkoutService.GetCheckoutAsync(userId, paymentId, ct));
    }

    /// <summary>
    /// Test kartı ilə ödəyir. Uğurlu: status Succeeded + qəbz + Pro aktiv. 3DS kartı: status RequiresAction.
    /// Rədd: 402 (declineCode, remainingAttempts). Test kartları: 4242 4242 4242 4242 (uğurlu),
    /// 4000 0000 0000 3220 (3DS, kod 123456), 4000 0000 0000 0002 (rədd), 4000 0000 0000 9995 (vəsait yoxdur).
    /// Kart nömrəsi və CVC saxlanmır və loga yazılmır; yalnız brend və son 4 rəqəm saxlanır.
    /// </summary>
    [HttpPost("checkout/{paymentId:guid}/pay")]
    [EnableRateLimiting("payments")]
    [ProducesResponseType(typeof(CheckoutDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status402PaymentRequired)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<CheckoutDto>> Pay(Guid paymentId, [FromBody] PayWithCardRequest request, CancellationToken ct)
    {
        if (_currentUserService.UserId is not { } userId)
            return Unauthenticated<CheckoutDto>();
        if (!SandboxPayments.IsEnabled(_configuration, _environment))
            return PaymentsDisabled();

        return HandleResult(await _checkoutService.PayAsync(userId, paymentId, request, ct));
    }

    /// <summary>
    /// Bankın 3D Secure (SMS) kodunu təsdiqləyir. Sandbox kodu: 123456. 3 yanlış cəhddən sonra ödəniş rədd olunur.
    /// </summary>
    [HttpPost("checkout/{paymentId:guid}/confirm-3ds")]
    [EnableRateLimiting("payments")]
    [ProducesResponseType(typeof(CheckoutDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status402PaymentRequired)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CheckoutDto>> ConfirmThreeDs(Guid paymentId, [FromBody] ConfirmThreeDsRequest request, CancellationToken ct)
    {
        if (_currentUserService.UserId is not { } userId)
            return Unauthenticated<CheckoutDto>();
        if (!SandboxPayments.IsEnabled(_configuration, _environment))
            return PaymentsDisabled();

        return HandleResult(await _checkoutService.ConfirmThreeDsAsync(userId, paymentId, request, ct));
    }

    /// <summary>
    /// Cari istifadəçinin ödəniş tarixçəsi (uğurlu və rədd edilmiş), ən yenisi birinci. pageSize ≤ 100.
    /// </summary>
    [HttpGet("payments")]
    [ProducesResponseType(typeof(PagedResult<PaymentHistoryItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<PaymentHistoryItemDto>>> GetPayments([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 10, CancellationToken ct = default)
    {
        if (_currentUserService.UserId is not { } userId)
            return Unauthenticated<PagedResult<PaymentHistoryItemDto>>();

        return Ok(await _checkoutService.GetHistoryAsync(userId, new PagedQuery(pageNumber, pageSize), ct));
    }

    /// <summary>
    /// Uğurlu ödənişin PDF qəbzini (AZ/EN, Bakı vaxtı) endirir. Yalnız qəbzin sahibi; rədd edilmiş ödəniş üçün 404.
    /// </summary>
    [HttpGet("payments/{paymentId:guid}/receipt")]
    [Produces("application/pdf")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadReceipt(Guid paymentId, CancellationToken ct)
    {
        if (_currentUserService.UserId is not { } userId)
            return Unauthenticated<ReceiptFileResult>().Result!;

        var result = await _checkoutService.GetReceiptPdfAsync(userId, paymentId, ct);
        if (result.IsFailure)
            return HandleResult(result);

        return File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }

    /// <summary>
    /// Cari istifadəçinin Pro avtomatik yenilənməsini söndürür. Ödənilmiş dövrün sonuna qədər Pro aktiv qalır.
    /// </summary>
    [HttpPost("cancel")]
    [ProducesResponseType(typeof(SubscriptionStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SubscriptionStatusDto>> Cancel(CancellationToken ct)
    {
        if (_currentUserService.UserId is not { } userId)
            return Unauthenticated<SubscriptionStatusDto>();

        return HandleResult(await _subscriptionService.CancelSubscriptionAsync(userId, ct));
    }

    /// <summary>
    /// Ləğv olunmuş, lakin hələ aktiv olan Pro abunəliyi üçün avtomatik yenilənməni ödənişsiz yenidən aktiv edir.
    /// </summary>
    [HttpPost("reactivate")]
    [ProducesResponseType(typeof(SubscriptionStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SubscriptionStatusDto>> Reactivate(CancellationToken ct)
    {
        if (_currentUserService.UserId is not { } userId)
            return Unauthenticated<SubscriptionStatusDto>();

        return HandleResult(await _subscriptionService.ReactivateSubscriptionAsync(userId, ct));
    }

    /// <summary>
    /// Yalnız Development/Testing mühitində: cari istifadəçinin Pro bitmə tarixini 1 dəqiqə əvvələ çəkir (bitmə və yenilənmə testi üçün).
    /// </summary>
    [HttpPost("dev/simulate-expiry")]
    [ProducesResponseType(typeof(SubscriptionStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SubscriptionStatusDto>> SimulateExpiryForDev(CancellationToken ct)
    {
        if (!IsDevOrTesting())
            return NotFound();
        if (_currentUserService.UserId is not { } userId)
            return Unauthenticated<SubscriptionStatusDto>();

        return HandleResult(await _subscriptionService.SimulateExpiryForDevAsync(userId, ct));
    }

    /// <summary>
    /// Yalnız Development/Testing mühitində: vaxtı çatmış və AutoRenew=true olan abunəliklər üçün yenilənmə yoxlamasını dərhal işə salır.
    /// </summary>
    [HttpPost("dev/run-renewal")]
    [ProducesResponseType(typeof(ProRenewalSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProRenewalSummaryDto>> RunRenewalForDev(CancellationToken ct)
    {
        if (!IsDevOrTesting() || _renewalService == null)
            return NotFound();
        if (_currentUserService.UserId is null)
            return Unauthenticated<ProRenewalSummaryDto>();

        return Ok(await _renewalService.ProcessDueRenewalsAsync(ct));
    }

    private bool IsDevOrTesting() =>
        _environment.IsDevelopment() || _environment.IsEnvironment("Testing");

    private ActionResult<T> Unauthenticated<T>() =>
        HandleResult(Result<T>.Failure(Error.Unauthorized("İstifadəçi təsdiqlənməyib.")));

    private ActionResult PaymentsDisabled() =>
        HandleResult(Result.Failure(Error.Forbidden("Subscription.PaymentsDisabled", "Sandbox ödəniş bu mühitdə söndürülüb.")));
}
