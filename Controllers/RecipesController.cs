using Microsoft.AspNetCore.Mvc;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Services;

namespace RecipeShare.Controllers;

/// <summary>Provides endpoints for searching, retrieving, and creating recipes.</summary>
[ApiController]
[Route("api/recipes")]
public sealed class RecipesController(RecipeService recipeService) : ControllerBase
{
    /// <summary>Gets a filtered and paginated list of recipes.</summary>
    /// <param name="parameters">Search, category, sort, and pagination options.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="200">Returns the requested page of recipes.</response>
    /// <response code="400">The query parameters are invalid.</response>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<RecipeDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<RecipeDto>>> GetAll(
        [FromQuery] RecipeQueryParameters parameters,
        CancellationToken cancellationToken)
    {
        var result = await recipeService.GetPagedAsync(parameters, cancellationToken);
        return Ok(result);
    }

    /// <summary>Gets a recipe with its registrations.</summary>
    /// <param name="id">Recipe identifier.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="200">Returns the recipe details.</response>
    /// <response code="404">No recipe has the specified identifier.</response>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(RecipeDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RecipeDetailDto>> GetById(
        int id,
        CancellationToken cancellationToken)
    {
        var recipe = await recipeService.GetByIdAsync(id, cancellationToken);
        return Ok(recipe);
    }

    /// <summary>Creates a recipe.</summary>
    /// <param name="request">Recipe data to create.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="201">Returns the created recipe and its location.</response>
    /// <response code="400">The request body is invalid.</response>
    /// <response code="404">The specified category does not exist.</response>
    /// <response code="422">The recipe violates a domain validation rule.</response>
    [HttpPost]
    [ProducesResponseType(typeof(RecipeDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<RecipeDto>> Create(
        CreateRecipeRequest request,
        CancellationToken cancellationToken)
    {
        var recipe = await recipeService.CreateRecipeAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = recipe.Id }, recipe);
    }
}
