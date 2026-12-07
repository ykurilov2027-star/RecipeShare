using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Services;

namespace RecipeShare.Controllers;

/// <summary>Registers user accounts, issues JWT access tokens, and inspects current claims.</summary>
[ApiController]
[Route("auth")]
public sealed class AuthController(AuthService authService) : ControllerBase
{
    /// <summary>Creates a new account with the default Member role.</summary>
    /// <param name="request">Username, email, password, and optional display name.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="201">Returns the newly created account profile without secrets.</response>
    /// <response code="400">The request payload failed validation.</response>
    /// <response code="409">An account with the specified email or username already exists.</response>
    [AllowAnonymous]
    [HttpPost("register")]
    [ProducesResponseType(typeof(AuthUserDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AuthUserDto>> Register(
        RegisterRequest request,
        CancellationToken cancellationToken)
    {
        var user = await authService.RegisterAsync(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, user);
    }

    /// <summary>Verifies credentials and issues a JWT access token and single-use refresh token.</summary>
    /// <param name="request">Account email and password.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="200">Credentials are valid; returns access and refresh tokens with expiry in seconds.</response>
    /// <response code="400">The request payload failed validation.</response>
    /// <response code="401">The email or password is incorrect.</response>
    [AllowAnonymous]
    [HttpPost("login")]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<TokenResponse>> Login(
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        var token = await authService.LoginAsync(request, cancellationToken);
        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";
        return Ok(token);
    }

    /// <summary>Rotates a valid refresh token and issues a fresh access/refresh token pair.</summary>
    /// <param name="request">Current single-use opaque refresh token.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="200">Refresh token is valid; returns a new token pair and revokes the previous token.</response>
    /// <response code="400">The request payload failed validation.</response>
    /// <response code="401">The refresh token is unknown, expired, or already revoked.</response>
    [AllowAnonymous]
    [HttpPost("refresh")]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<TokenResponse>> Refresh(
        RefreshTokenRequest request,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";
        return Ok(await authService.RefreshAsync(request, cancellationToken));
    }

    /// <summary>Revokes the supplied refresh token for the authenticated user's session.</summary>
    /// <param name="request">Refresh token belonging to the current session.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="204">The session token is revoked (idempotent).</response>
    /// <response code="400">The request payload failed validation.</response>
    /// <response code="401">The request lacks a valid Bearer token.</response>
    [Authorize]
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Logout(
        RefreshTokenRequest request,
        CancellationToken cancellationToken)
    {
        var subject = User.FindFirst("sub")?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!int.TryParse(subject, out var userId))
        {
            return Unauthorized();
        }

        await authService.LogoutAsync(userId, request, cancellationToken);
        return NoContent();
    }

    /// <summary>Returns the authenticated user's ID, email, roles, and authorities from the token claims.</summary>
    /// <response code="200">Returns the claims of the authenticated user.</response>
    /// <response code="401">The request lacks a valid Bearer token.</response>
    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType(typeof(CurrentUserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public ActionResult<CurrentUserDto> Me()
    {
        var id = User.FindFirst("sub")?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? string.Empty;
        var email = User.FindFirst("email")?.Value
            ?? User.FindFirst(ClaimTypes.Email)?.Value
            ?? string.Empty;
        var roles = User.FindAll("role")
            .Concat(User.FindAll(ClaimTypes.Role))
            .Select(claim => claim.Value)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var authorities = User.FindAll("authority")
            .Select(claim => claim.Value)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return Ok(new CurrentUserDto(id, email, roles, authorities));
    }
}
