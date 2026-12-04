namespace Pragma.API.Middlewares;

public class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;

    public SecurityHeadersMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        context.Response.Headers.Append("X-Content-Type-Options", "nosniff");
        context.Response.Headers.Append("X-Frame-Options", "SAMEORIGIN");
        context.Response.Headers.Append("Referrer-Policy", "strict-origin-when-cross-origin");
        
        var sameOriginWs = BuildSameOriginWebSocketSources(context.Request);

        // CSP icazələri: Google Auth, YouTube iframeləri, Jitsi Meet / JaaS (8x8.vc), SignalR (eyni origin ws/wss) və CDN resursları
        var csp = "default-src 'self'; " +
                  "script-src 'self' 'unsafe-inline' 'unsafe-eval' https://accounts.google.com https://meet.jit.si https://8x8.vc https://www.youtube.com https://cdn.tailwindcss.com https://cdn.jsdelivr.net https://unpkg.com; " +
                  "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com https://accounts.google.com; " +
                  "font-src 'self' https://fonts.gstatic.com; " +
                  "frame-src 'self' https://accounts.google.com https://meet.jit.si https://8x8.vc https://www.youtube.com https://*.daily.co; " +
                  "img-src 'self' data: https:; " +
                  "media-src 'self' https:; " +
                  "connect-src 'self' https://accounts.google.com https://meet.jit.si https://8x8.vc wss://8x8.vc https://unpkg.com https://cdn.jsdelivr.net" + sameOriginWs + ";";

        context.Response.Headers.Append("Content-Security-Policy", csp);

        await _next(context);
    }

    private static string BuildSameOriginWebSocketSources(HttpRequest request)
    {
        if (!request.Host.HasValue)
            return string.Empty;

        var host = request.Host.Value;
        if (string.IsNullOrWhiteSpace(host) || host.IndexOfAny([' ', '\t', '\r', '\n', ';']) >= 0)
            return string.Empty;

        return request.IsHttps
            ? $" wss://{host}"
            : $" ws://{host} wss://{host}";
    }
}
