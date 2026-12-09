using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Extensions.Options;
using RecipeShare.Options;

namespace RecipeShare.Api.Middleware;

public sealed class CsrfProtectionMiddleware(
    RequestDelegate next,
    IAntiforgery antiforgery,
    IOptions<CorsOptions> corsOptions)
{
    private const string AuthCookieName = "RecipeShare.Auth";
    private const string CsrfHeaderName = "X-XSRF-TOKEN";

    public async Task InvokeAsync(HttpContext context)
    {
        if (!HttpMethods.IsPost(context.Request.Method) &&
            !HttpMethods.IsPut(context.Request.Method) &&
            !HttpMethods.IsPatch(context.Request.Method) &&
            !HttpMethods.IsDelete(context.Request.Method))
        {
            await next(context);
            return;
        }

        // Stateless Authorization: Bearer requests are immune to ambient-credential CSRF.
        if (HasBearerAuthorization(context.Request))
        {
            await next(context);
            return;
        }

        // Unauthenticated requests without the session cookie carry no ambient credentials.
        if (!context.Request.Cookies.ContainsKey(AuthCookieName))
        {
            await next(context);
            return;
        }

        var secFetchSite = context.Request.Headers["Sec-Fetch-Site"].FirstOrDefault();
        if (string.Equals(secFetchSite, "cross-site", StringComparison.OrdinalIgnoreCase))
        {
            await WriteForbiddenAsync(context, "Cross-site cookie requests are rejected by CSRF policy.");
            return;
        }

        var originHeader = context.Request.Headers.Origin.FirstOrDefault();
        var hasOrigin = !string.IsNullOrWhiteSpace(originHeader);
        if (hasOrigin && !IsAllowedOrigin(originHeader!, context.Request, corsOptions.Value.AllowedOrigins))
        {
            await WriteForbiddenAsync(context, "Untrusted Origin header on cookie-authenticated request.");
            return;
        }

        var refererHeader = context.Request.Headers.Referer.FirstOrDefault();
        if (!hasOrigin &&
            !string.IsNullOrWhiteSpace(refererHeader) &&
            !IsAllowedOrigin(refererHeader!, context.Request, corsOptions.Value.AllowedOrigins))
        {
            await WriteForbiddenAsync(context, "Untrusted Referer header on cookie-authenticated request.");
            return;
        }

        // Validate antiforgery double-submit token for browser-originated requests or when explicitly supplied.
        var hasAntiforgeryInput = context.Request.Headers.ContainsKey(CsrfHeaderName) ||
            context.Request.Cookies.ContainsKey("RecipeShare.Antiforgery");
        if (hasOrigin || hasAntiforgeryInput)
        {
            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException)
            {
                await WriteForbiddenAsync(context, "Missing or invalid anti-forgery token.");
                return;
            }
        }

        await next(context);
    }

    private static bool HasBearerAuthorization(HttpRequest request)
    {
        var authorization = request.Headers.Authorization.FirstOrDefault();
        return !string.IsNullOrWhiteSpace(authorization) &&
            authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsAllowedOrigin(string headerValue, HttpRequest request, string[] configuredOrigins)
    {
        if (!Uri.TryCreate(headerValue, UriKind.Absolute, out var sourceUri))
        {
            return false;
        }

        var requestScheme = request.Scheme;
        var requestHost = request.Host;
        var requestPort = requestHost.Port ?? (string.Equals(requestScheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ? 443 : 80);
        var sourcePort = sourceUri.IsDefaultPort
            ? (string.Equals(sourceUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ? 443 : 80)
            : sourceUri.Port;

        if (string.Equals(sourceUri.Scheme, requestScheme, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(sourceUri.Host, requestHost.Host, StringComparison.OrdinalIgnoreCase) &&
            sourcePort == requestPort)
        {
            return true;
        }

        var sourceOrigin = sourceUri.GetLeftPart(UriPartial.Authority);
        return configuredOrigins.Any(origin =>
            string.Equals(origin.TrimEnd('/'), sourceOrigin, StringComparison.OrdinalIgnoreCase));
    }

    private static Task WriteForbiddenAsync(HttpContext context, string detail) =>
        ProblemDetailsWriter.WriteAsync(
            context,
            StatusCodes.Status403Forbidden,
            "CSRF validation failed",
            detail,
            cancellationToken: context.RequestAborted);
}
