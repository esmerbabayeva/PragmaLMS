using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Pragma.Application.Common;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.AiMentor;
using Pragma.Domain.Enums;

namespace Pragma.API.Controllers;

/// <summary>
/// Google Gemini AI əsaslı dərs mentoru, ümumi platforma köməkçisi və Sokratik kviz ipucları.
/// </summary>
[Authorize]
[ApiController]
[Route("api")]
public class AiMentorController : BaseApiController
{
    private readonly IAiMentorService _aiMentorService;
    private readonly IMemoryCache _memoryCache;
    private readonly ICurrentUserService _currentUserService;
    private readonly IAiQuotaService _quota;

    public AiMentorController(
        IAiMentorService aiMentorService,
        IMemoryCache memoryCache,
        ICurrentUserService currentUserService,
        IAiQuotaService quota)
    {
        _aiMentorService = aiMentorService;
        _memoryCache = memoryCache;
        _currentUserService = currentUserService;
        _quota = quota;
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
        var userId = _currentUserService.UserId?.ToString() ?? HttpContext.User.Identity?.Name ?? "anon";
        var cacheKey = $"ai_rate_{userId}";

        var currentCount = _memoryCache.GetOrCreate(cacheKey, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            return 0;
        });

        if (currentCount >= 15)
        {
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

        _memoryCache.Set(cacheKey, currentCount + 1, TimeSpan.FromMinutes(1));
        return true;
    }

    /// <summary>
    /// Ekranın sol alt küncündəki qlobal AI köməkçi: platforma, dərs cədvəli, qayıblar (qb), ballar və qaydalar haqqında sualları cavablandırır.
    /// </summary>
    [HttpPost("ai/ask")]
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

        var result = await _aiMentorService.AskLessonQuestionAsync(id, dto.Question, cancellationToken);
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
