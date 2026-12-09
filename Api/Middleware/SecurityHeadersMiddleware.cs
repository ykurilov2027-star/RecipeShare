namespace RecipeShare.Api.Middleware;

public sealed class SecurityHeadersMiddleware(
    RequestDelegate next,
    IHostEnvironment environment)
{
    private const string ApiCsp =
        "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";

    private const string SpaCsp =
        "default-src 'self'; " +
        "script-src 'self'; " +
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
        "font-src 'self' https://fonts.gstatic.com; " +
        "img-src 'self' data: blob:; " +
        "connect-src 'self'; " +
        "object-src 'none'; " +
        "frame-ancestors 'none'; " +
        "base-uri 'self'; " +
        "form-action 'self'";

    private const string SwaggerCsp =
        "default-src 'self'; " +
        "script-src 'self' 'unsafe-inline'; " +
        "style-src 'self' 'unsafe-inline'; " +
        "img-src 'self' data:; " +
        "object-src 'none'; " +
        "frame-ancestors 'none'; " +
        "base-uri 'self'";

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.TryAdd("X-Content-Type-Options", "nosniff");
            headers.TryAdd("X-Frame-Options", "DENY");
            headers.TryAdd("Referrer-Policy", "no-referrer");
            headers.TryAdd("X-Permitted-Cross-Domain-Policies", "none");
            headers.TryAdd("Permissions-Policy", "geolocation=(), camera=(), microphone=()");
            headers.TryAdd("Content-Security-Policy", SelectCsp(context));
            return Task.CompletedTask;
        });

        return next(context);
    }

    private string SelectCsp(HttpContext context)
    {
        var path = context.Request.Path;

        if (environment.IsDevelopment() &&
            path.StartsWithSegments("/swagger", StringComparison.OrdinalIgnoreCase))
        {
            return SwaggerCsp;
        }

        if (path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWithSegments("/auth", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWithSegments("/users", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWithSegments("/jobs", StringComparison.OrdinalIgnoreCase))
        {
            return ApiCsp;
        }

        return SpaCsp;
    }
}
