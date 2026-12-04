using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Caching.Memory;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.AiMentor;

namespace Pragma.API.Controllers;

/// <summary>
/// Google Gemini AI əsaslı dərs mentoru, ümumi platforma köməkçisi və Sokratik kviz ipucları.
/// </summary>
[Authorize]
[EnableRateLimiting("ai")]
[ApiController]
[Route("api")]
public class AiMentorController : BaseApiController
{
    private readonly IAiMentorService _aiMentorService;
    private readonly IMemoryCache _memoryCache;
    private readonly ICurrentUserService _currentUserService;
    private readonly IAiQuotaService _quota;
    private readonly AiSettings _aiSettings;
    private readonly TimeProvider _time;

    private sealed record RateLimitBucket(int Count, DateTimeOffset ResetAtUtc);

    public AiMentorController(
        IAiMentorService aiMentorService,
        IMemoryCache memoryCache,
        ICurrentUserService currentUserService,
        IAiQuotaService quota,
        AiSettings? aiSettings = null,
        TimeProvider? time = null)
    {
        _aiMentorService = aiMentorService;
        _memoryCache = memoryCache;
        _currentUserService = currentUserService;
        _quota = quota;
        _aiSettings = aiSettings ?? new AiSettings();
        _time = time ?? TimeProvider.System;
    }

    private async Task<ActionResult?> ConsumeDailyQuotaAsync(CancellationToken ct)
    {
        if (await _quota.TryConsumeAsync(ct))
            return null;

        var problemDetails = new ProblemDetails
        {
            Title = "Ai.DailyQuotaExceeded",
            Detail = $"Gündəlik pulsuz AI Mentor limitiniz ({_quota.DailyLimit} sual) bitib. Limitsiz istifadə üçün Pro plana keçin.",
            Status = StatusCodes.Status429TooManyRequests,
            Instance = HttpContext.Request.Path
        };
        problemDetails.Extensions["traceId"] = HttpContext.TraceIdentifier;
        return StatusCode(StatusCodes.Status429TooManyRequests, problemDetails);
    }

    private ActionResult HandleQuotaResult<T>(Result<T> result)
    {
        if (result.IsFailure)
            _quota.Refund();
        return HandleResult(result);
    }

    /// <summary>
    /// Cari istifadəçinin gündəlik AI Mentor kvotasını (Free vs Pro) qaytarır.
    /// </summary>
    [HttpGet("ai/quota")]
    [ProducesResponseType(typeof(AiQuotaDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AiQuotaDto>> GetQuota(CancellationToken cancellationToken)
    {
        if (!_currentUserService.UserId.HasValue) return Unauthorized();
        return Ok(await _quota.GetQuotaAsync(cancellationToken));
    }

    private bool CheckRateLimit(out ActionResult? errorResult)
    {
        errorResult = null;
        var limit = _aiSettings.RateLimitPerMinute > 0 ? _aiSettings.RateLimitPerMinute : 15;
        var userId = _currentUserService.UserId?.ToString() ?? HttpContext.User.Identity?.Name ?? "anon";
        var cacheKey = $"ai_rate_{userId}";
        var now = _time.GetUtcNow();

        var bucket = _memoryCache.Get<RateLimitBucket>(cacheKey);
        if (bucket == null || bucket.ResetAtUtc <= now)
        {
            bucket = new RateLimitBucket(0, now.AddMinutes(1));
        }

        if (bucket.Count >= limit)
        {
            var retryAfterSeconds = Math.Max(1, (int)Math.Ceiling((bucket.ResetAtUtc - now).TotalSeconds));
            HttpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);

            var problemDetails = new ProblemDetails
            {
                Title = "RateLimit.Exceeded",
                Detail = "Dəqiqəlik AI sorğu limiti aşıldı. Zəhmət olmasa bir qədər gözləyin.",
                Status = StatusCodes.Status429TooManyRequests,
                Instance = HttpContext.Request.Path
            };
            problemDetails.Extensions["traceId"] = HttpContext.TraceIdentifier;

            errorResult = StatusCode(StatusCodes.Status429TooManyRequests, problemDetails);
            return false;
        }

        _memoryCache.Set(cacheKey, bucket with { Count = bucket.Count + 1 }, bucket.ResetAtUtc);
        return true;
    }

    /// <summary>
    /// Ekranın sol alt küncündəki qlobal AI köməkçi: platforma, dərs cədvəli, qayıblar (qb), ballar və qaydalar haqqında sualları cavablandırır.
    /// </summary>
    [HttpPost("ai/ask")]
    [ProducesResponseType(typeof(AiAskResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AiAskResponseDto>> AskGlobalQuestion(
        [FromBody] AiAskRequestDto dto,
        CancellationToken cancellationToken)
    {
        if (!CheckRateLimit(out var rateError))
            return rateError!;

        var quotaError = await ConsumeDailyQuotaAsync(cancellationToken);
        if (quotaError != null)
            return quotaError;

        var result = await _aiMentorService.AskGlobalQuestionAsync(dto.Question, cancellationToken);
        return HandleQuotaResult(result);
    }

    /// <summary>
    /// Dərs mövzusuna uyğun AI mentordan sual soruşur və izah alır.
    /// </summary>
    [HttpPost("lessons/{id:guid}/ai-ask")]
    [ProducesResponseType(typeof(AiAskResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AiAskResponseDto>> AskLessonQuestion(
        Guid id,
        [FromBody] AiAskRequestDto dto,
        CancellationToken cancellationToken)
    {
        if (!CheckRateLimit(out var rateError))
            return rateError!;

        var quotaError = await ConsumeDailyQuotaAsync(cancellationToken);
        if (quotaError != null)
            return quotaError;

        var result = await _aiMentorService.AskLessonQuestionAsync(id, dto.Question, dto.History, cancellationToken);
        return HandleQuotaResult(result);
    }

    /// <summary>
    /// Kviz sualına dair cavabı bildirmədən yönləndirici Sokratik ipucu verir.
    /// </summary>
    [HttpGet("quizzes/{quizId:guid}/questions/{questionId:guid}/hint")]
    public async Task<ActionResult<AiQuizHintResponseDto>> GetQuizQuestionHint(
        Guid quizId,
        Guid questionId,
        CancellationToken cancellationToken)
    {
        var quotaError = await ConsumeDailyQuotaAsync(cancellationToken);
        if (quotaError != null)
            return quotaError;

        var result = await _aiMentorService.GetQuizQuestionHintAsync(quizId, questionId, cancellationToken);
        return HandleQuotaResult(result);
    }
}
