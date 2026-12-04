using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace Pragma.Admin.Services;

public sealed class ApiUnavailableExceptionFilter : IExceptionFilter
{
    private readonly ILogger<ApiUnavailableExceptionFilter> _logger;

    public ApiUnavailableExceptionFilter(ILogger<ApiUnavailableExceptionFilter> logger)
    {
        _logger = logger;
    }

    public void OnException(ExceptionContext context)
    {
        if (!ApiUnavailability.IsUnreachable(context.Exception, context.HttpContext.RequestAborted))
            return;

        _logger.LogWarning("Pragma API is unreachable while handling {Path}", context.HttpContext.Request.Path);

        context.Result = new ViewResult
        {
            ViewName = "ApiUnavailable",
            StatusCode = StatusCodes.Status503ServiceUnavailable,
            ViewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), context.ModelState)
        };
        context.ExceptionHandled = true;
    }
}
