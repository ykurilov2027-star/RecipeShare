using Microsoft.AspNetCore.Mvc;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Services;

namespace RecipeShare.Controllers;

[ApiController]
[Route("api/recipes/{recipeId:int}/registrations")]
public sealed class RegistrationsController(RecipeService recipeService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<RegistrationDto>>> GetForRecipe(
        int recipeId,
        CancellationToken cancellationToken)
    {
        var registrations = await recipeService.GetRegistrationsAsync(recipeId, cancellationToken);
        return Ok(registrations);
    }

    [HttpGet("{registrationId:int}")]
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

    [HttpPost]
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
