using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Pragma.Application.Contracts;
using Pragma.Application.DTOs.AiMentor;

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

    public AiMentorController(
        IAiMentorService aiMentorService,
        IMemoryCache memoryCache,
        ICurrentUserService currentUserService)
    {
        _aiMentorService = aiMentorService;
        _memoryCache = memoryCache;
        _currentUserService = currentUserService;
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

        var result = await _aiMentorService.AskGlobalQuestionAsync(dto.Question, cancellationToken);
        return HandleResult(result);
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

        var result = await _aiMentorService.AskLessonQuestionAsync(id, dto.Question, cancellationToken);
        return HandleResult(result);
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
        var result = await _aiMentorService.GetQuizQuestionHintAsync(quizId, questionId, cancellationToken);
        return HandleResult(result);
    }
}
