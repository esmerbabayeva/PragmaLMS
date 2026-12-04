namespace Pragma.Admin.Services;

public static class ApiUnavailability
{
    public const string Message =
        "API serverinə qoşulmaq mümkün olmadı. Pragma.API-nin işlədiyindən əmin olun və yenidən cəhd edin.";

    public static bool IsUnreachable(Exception exception, CancellationToken requestAborted) => exception switch
    {
        HttpRequestException { StatusCode: null } => true,
        TaskCanceledException => !requestAborted.IsCancellationRequested,
        _ => false
    };
}
