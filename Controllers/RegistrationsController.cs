using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RecipeShare.Application.Authorization;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Services;
using RecipeShare.Models;

namespace RecipeShare.Controllers;

/// <summary>Registers website accounts and manages their sessions.</summary>
[ApiController]
[Route("api/registrations")]
public sealed class RegistrationsController(UserService userService) : ControllerBase
{
    /// <summary>Creates a website account and signs it in.</summary>
    /// <param name="request">Account username, email, and password.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="201">The account was created and signed in.</response>
    /// <response code="400">The request body is invalid.</response>
    /// <response code="409">The username or email is already in use.</response>
    [AllowAnonymous]
    [HttpPost]
    [ProducesResponseType(typeof(CreateRegistrationResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CreateRegistrationResponse>> Register(
        RegisterUserRequest request,
        CancellationToken cancellationToken)
    {
        var response = await userService.RegisterAsync(request, cancellationToken);
        var registration = response.Registration;
        await SignInAsync(
            registration.Id,
            registration.Username,
            registration.Email,
            [UserRole.Member]);
        return Created("/api/registrations/me", response);
    }

    /// <summary>Signs in using a username or email and password.</summary>
    /// <param name="request">Login identifier and password.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="200">The account was signed in.</response>
    /// <response code="400">The request body is invalid.</response>
    /// <response code="401">The credentials are invalid.</response>
    [AllowAnonymous]
    [HttpPost("login")]
    [ProducesResponseType(typeof(UserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserDto>> Login(
        SignInRequest request,
        CancellationToken cancellationToken)
    {
        var user = await userService.AuthenticateAsync(request, cancellationToken);
        if (user is null)
        {
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Invalid credentials",
                Detail = "The username, email, or password is incorrect."
            });
        }

        await SignInAsync(
            user.Id,
            user.Username,
            user.Email,
            user.Roles.Select(assignment => assignment.Role));
        return Ok(new UserDto(user.Id, user.Username, user.Email));
    }

    /// <summary>Gets the current website account.</summary>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="200">Returns the current account.</response>
    /// <response code="204">No account is signed in.</response>
    [AllowAnonymous]
    [HttpGet("me")]
    [ProducesResponseType(typeof(UserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult<UserDto>> Me(CancellationToken cancellationToken)
    {
        var userIdValue = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdValue, out var userId))
        {
            return NoContent();
        }

        var user = await userService.GetByIdAsync(userId, cancellationToken);
        return user is null ? NoContent() : Ok(new UserDto(user.Id, user.Username, user.Email));
    }

    /// <summary>Ends the current account session.</summary>
    /// <response code="204">The session was ended.</response>
    /// <response code="401">No account is signed in.</response>
    [Authorize]
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }

    private Task SignInAsync(
        int userId,
        string username,
        string email,
        IEnumerable<UserRole> roles)
    {
        var distinctRoles = roles.Distinct().ToArray();
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new("sub", userId.ToString()),
            new(ClaimTypes.Name, username),
            new(ClaimTypes.Email, email)
        };
        claims.AddRange(distinctRoles.Select(role => new Claim("role", role.ToString())));
        claims.AddRange(
            distinctRoles
                .SelectMany(RoleAuthorities.ForRole)
                .Distinct()
                .Select(authority => new Claim("authority", authority.ToString())));

        var identity = new ClaimsIdentity(
            claims,
            CookieAuthenticationDefaults.AuthenticationScheme);
        return HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity));
    }
}
