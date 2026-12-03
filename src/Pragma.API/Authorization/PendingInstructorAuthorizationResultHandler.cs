using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc;

namespace Pragma.API.Authorization;

/// <summary>
/// Təsdiqlənməmiş Instructor üçün standart boş 403 əvəzinə kodlu RFC 7807 ProblemDetails qaytarır.
/// </summary>
public sealed class PendingInstructorAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _defaultHandler = new();

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Forbidden && IsPendingInstructorFailure(authorizeResult.AuthorizationFailure))
        {
            await WritePendingInstructorProblemAsync(context);
            return;
        }

        await _defaultHandler.HandleAsync(next, context, policy, authorizeResult);
    }

    private static bool IsPendingInstructorFailure(AuthorizationFailure? failure) =>
        failure?.FailureReasons.Any(r => r.Handler is InstructorApprovedHandler) == true;

    private static Task WritePendingInstructorProblemAsync(HttpContext context)
    {
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status403Forbidden,
            Title = "Instructor.PendingApproval",
            Detail = InstructorApprovedRequirement.FailureMessage,
            Instance = context.Request.Path
        };
        problem.Extensions["code"] = InstructorApprovedRequirement.FailureCode;
        problem.Extensions["traceId"] = context.TraceIdentifier;

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json");
    }
}
