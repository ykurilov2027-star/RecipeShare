using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Services;

namespace RecipeShare.Controllers;

/// <summary>Authenticates users via external OAuth 2.0 providers using Authorization Code Flow with PKCE.</summary>
[ApiController]
[Route("auth/external")]
public sealed class ExternalAuthController(ExternalAuthService externalAuthService) : ControllerBase
{
    /// <summary>Redirects the caller to the configured external OAuth 2.0 authorization endpoint.</summary>
    /// <param name="provider">Provider identifier (for example, GitHub or Google).</param>
    /// <response code="302">Redirects to the external provider authorization page.</response>
    /// <response code="404">The requested provider is not configured or enabled.</response>
    [AllowAnonymous]
    [HttpGet("{provider}/login")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public IActionResult Login(string provider)
    {
        var redirectUri = BuildCallbackUri(provider);
        var authorizationUrl = externalAuthService.BeginAuthorization(provider, redirectUri);
        return Redirect(authorizationUrl);
    }

    /// <summary>Completes the OAuth 2.0 authorization code callback and issues RecipeShare JWT tokens.</summary>
    /// <param name="provider">Provider identifier.</param>
    /// <param name="code">Authorization code returned by the provider.</param>
    /// <param name="state">Single-use CSRF state token.</param>
    /// <param name="error">Optional error returned by the provider.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="200">Returns access and refresh tokens for the authenticated user.</response>
    /// <response code="401">State validation or external token exchange failed.</response>
    /// <response code="404">The requested provider is not configured or enabled.</response>
    [AllowAnonymous]
    [HttpGet("{provider}/callback")]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TokenResponse>> Callback(
        string provider,
        [FromQuery] string? code,
        [FromQuery] string? state,
        [FromQuery] string? error,
        CancellationToken cancellationToken)
    {
        var redirectUri = BuildCallbackUri(provider);
        var tokens = await externalAuthService.CompleteCallbackAsync(
            provider,
            code,
            state,
            error,
            redirectUri,
            cancellationToken);

        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";
        return Ok(tokens);
    }

    private string BuildCallbackUri(string provider) =>
        Url.Action(nameof(Callback), controller: null, values: new { provider }, protocol: Request.Scheme)
        ?? $"{Request.Scheme}://{Request.Host}/auth/external/{Uri.EscapeDataString(provider)}/callback";
}
