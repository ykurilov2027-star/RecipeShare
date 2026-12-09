using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace RecipeShare.Controllers;

/// <summary>Issues anti-forgery tokens for browser cookie sessions.</summary>
[ApiController]
[Route("api/security")]
public sealed class SecurityController(
    IAntiforgery antiforgery,
    IHostEnvironment environment) : ControllerBase
{
    /// <summary>Issues an anti-forgery token pair for same-origin cookie-authenticated requests.</summary>
    /// <response code="200">Returns the anti-forgery request token and sets the readable XSRF-TOKEN cookie.</response>
    [AllowAnonymous]
    [HttpGet("csrf")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult GetCsrfToken()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        if (!string.IsNullOrWhiteSpace(tokens.RequestToken))
        {
            Response.Cookies.Append(
                "XSRF-TOKEN",
                tokens.RequestToken,
                new CookieOptions
                {
                    HttpOnly = false,
                    SameSite = SameSiteMode.Strict,
                    Secure = !environment.IsDevelopment(),
                    IsEssential = true
                });
        }

        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";
        return Ok(new { token = tokens.RequestToken });
    }
}
