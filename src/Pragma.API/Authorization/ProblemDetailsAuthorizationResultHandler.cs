using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc;

namespace Pragma.API.Authorization;

/// <summary>
/// Policy səbəbli 401/403 cavablarına boş gövdə əvəzinə kodlu RFC 7807 ProblemDetails yazır.
/// </summary>
public sealed class ProblemDetailsAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    public const string UnauthenticatedCode = "Auth.Unauthenticated";
    public const string PolicyForbiddenCode = "Auth.PolicyForbidden";

    private readonly AuthorizationMiddlewareResultHandler _defaultHandler = new();

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Forbidden && IsPendingInstructorFailure(authorizeResult.AuthorizationFailure))
        {
            await WriteProblemAsync(context, StatusCodes.Status403Forbidden, InstructorApprovedRequirement.FailureCode, InstructorApprovedRequirement.FailureMessage);
            return;
        }

        await _defaultHandler.HandleAsync(next, context, policy, authorizeResult);

        if (context.Response.HasStarted || (!authorizeResult.Challenged && !authorizeResult.Forbidden))
            return;

        if (context.Response.StatusCode == StatusCodes.Status401Unauthorized)
            await WriteProblemAsync(context, StatusCodes.Status401Unauthorized, UnauthenticatedCode, "Bu əməliyyat üçün sistemə daxil olmalısınız.");
        else if (context.Response.StatusCode == StatusCodes.Status403Forbidden)
            await WriteProblemAsync(context, StatusCodes.Status403Forbidden, PolicyForbiddenCode, "Bu əməliyyat üçün icazəniz yoxdur.");
    }

    private static bool IsPendingInstructorFailure(AuthorizationFailure? failure) =>
        failure?.FailureReasons.Any(r => r.Handler is InstructorApprovedHandler) == true;

    private static Task WriteProblemAsync(HttpContext context, int status, string code, string detail)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = code,
            Detail = detail,
            Instance = context.Request.Path
        };
        problem.Extensions["code"] = code;
        problem.Extensions["traceId"] = context.TraceIdentifier;

        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json");
    }
}
