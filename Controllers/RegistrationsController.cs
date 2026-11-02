using Microsoft.AspNetCore.Mvc;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Services;

namespace RecipeShare.Controllers;

/// <summary>Provides endpoints for managing recipe registrations.</summary>
[ApiController]
[Route("api/recipes/{recipeId:int}/registrations")]
public sealed class RegistrationsController(RecipeService recipeService) : ControllerBase
{
    /// <summary>Gets all registrations for a recipe.</summary>
    /// <param name="recipeId">Recipe identifier.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="200">Returns the recipe registrations.</response>
    /// <response code="404">No recipe has the specified identifier.</response>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<RegistrationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<RegistrationDto>>> GetForRecipe(
        int recipeId,
        CancellationToken cancellationToken)
    {
        var registrations = await recipeService.GetRegistrationsAsync(recipeId, cancellationToken);
        return Ok(registrations);
    }

    /// <summary>Gets a registration belonging to a recipe.</summary>
    /// <param name="recipeId">Recipe identifier.</param>
    /// <param name="registrationId">Registration identifier.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="200">Returns the registration details.</response>
    /// <response code="404">The recipe or registration does not exist.</response>
    [HttpGet("{registrationId:int}")]
    [ProducesResponseType(typeof(RegistrationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RegistrationDto>> GetById(
        int recipeId,
        int registrationId,
        CancellationToken cancellationToken)
    {
        var registration = await recipeService.GetRegistrationByIdAsync(
            recipeId,
            registrationId,
            cancellationToken);

        return Ok(registration);
    }

    /// <summary>Creates a registration for a recipe.</summary>
    /// <param name="recipeId">Recipe identifier.</param>
    /// <param name="request">Attendee name and email address.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="201">Returns the created registration and its location.</response>
    /// <response code="400">The request body is invalid.</response>
    /// <response code="404">No recipe has the specified identifier.</response>
    /// <response code="409">The attendee is already registered for this recipe.</response>
    /// <response code="422">The registration violates a domain validation rule.</response>
    [HttpPost]
    [ProducesResponseType(typeof(RegistrationDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<RegistrationDto>> Create(
        int recipeId,
        CreateRegistrationRequest request,
        CancellationToken cancellationToken)
    {
        var registration = await recipeService.AddRegistrationAsync(recipeId, request, cancellationToken);
        return CreatedAtAction(
            nameof(GetById),
            new { recipeId, registrationId = registration.Id },
            registration);
    }
}
