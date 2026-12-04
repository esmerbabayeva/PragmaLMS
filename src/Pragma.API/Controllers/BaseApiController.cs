using Microsoft.AspNetCore.Mvc;
using Pragma.Application.Common;

namespace Pragma.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public abstract class BaseApiController : ControllerBase
{
    protected ActionResult HandleResult(Result result)
    {
        if (result.IsSuccess)
        {
            return Ok();
        }

        return HandleError(result.Error);
    }

    protected ActionResult HandleResult<T>(Result<T> result)
    {
        if (result.IsSuccess)
        {
            return Ok(result.Value);
        }

        return HandleError(result.Error);
    }

    private ActionResult HandleError(Error error)
    {
        var problemDetails = new ProblemDetails
        {
            Title = error.Code,
            Detail = error.Message,
            Instance = HttpContext?.Request?.Path
        };
        if (HttpContext != null)
            problemDetails.Extensions["traceId"] = HttpContext.TraceIdentifier;
        foreach (var (key, value) in error.Metadata)
            problemDetails.Extensions[key] = value;

        if (error.Type == ErrorType.TooManyRequests && HttpContext != null &&
            error.Metadata.TryGetValue("retryAfterSeconds", out var retryAfter) && retryAfter != null)
            HttpContext.Response.Headers.RetryAfter = retryAfter.ToString();

        return error.Type switch
        {
            ErrorType.NotFound => NotFound(problemDetails),
            ErrorType.Validation => BadRequest(problemDetails),
            ErrorType.Conflict => Conflict(problemDetails),
            ErrorType.Unauthorized => Unauthorized(problemDetails),
            ErrorType.Forbidden => StatusCode(StatusCodes.Status403Forbidden, problemDetails),
            ErrorType.TooManyRequests => StatusCode(StatusCodes.Status429TooManyRequests, problemDetails),
            ErrorType.PaymentRequired => StatusCode(StatusCodes.Status402PaymentRequired, problemDetails),
            ErrorType.ServiceUnavailable => StatusCode(StatusCodes.Status503ServiceUnavailable, problemDetails),
            _ => BadRequest(problemDetails)
        };
    }
}
