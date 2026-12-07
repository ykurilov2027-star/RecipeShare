using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RecipeShare.Api.Authorization;
using RecipeShare.Application.Services;
using RecipeShare.Models;

namespace RecipeShare.Controllers;

/// <summary>Manages assignable Author role membership for user accounts.</summary>
[ApiController]
[Route("users/{userId:int}/roles")]
[Authorize(Policy = nameof(Authority.UsersRolesManage))]
public sealed class UserRolesController(UserRoleService roles) : ControllerBase
{
    /// <summary>Grants the Author role to a user account (idempotent).</summary>
    /// <param name="userId">Target user identifier.</param>
    /// <param name="role">Role name; only Author is supported.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="204">The role is granted.</response>
    /// <response code="400">The requested role cannot be managed through this endpoint.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller lacks permission to manage user roles.</response>
    /// <response code="404">The target user does not exist.</response>
    [HttpPut("{role}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public Task<IActionResult> Grant(
        int userId,
        string role,
        CancellationToken cancellationToken) =>
        Set(userId, role, granted: true, cancellationToken);

    /// <summary>Revokes the Author role from a user account (idempotent).</summary>
    /// <param name="userId">Target user identifier.</param>
    /// <param name="role">Role name; only Author is supported.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="204">The role is revoked.</response>
    /// <response code="400">The requested role cannot be managed through this endpoint.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller lacks permission to manage user roles.</response>
    /// <response code="404">The target user does not exist.</response>
    [HttpDelete("{role}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public Task<IActionResult> Revoke(
        int userId,
        string role,
        CancellationToken cancellationToken) =>
        Set(userId, role, granted: false, cancellationToken);

    private async Task<IActionResult> Set(
        int userId,
        string role,
        bool granted,
        CancellationToken cancellationToken)
    {
        if (role != nameof(UserRole.Author))
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Only Author membership can be managed through this API.");
        }

        await roles.SetAuthorAsync(userId, granted, User.ToActor(), cancellationToken);
        return NoContent();
    }
}
