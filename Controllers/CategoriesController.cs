using Microsoft.AspNetCore.Mvc;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Services;

namespace RecipeShare.Controllers;

/// <summary>Provides category data for recipe discovery.</summary>
[ApiController]
[Route("api/categories")]
public sealed class CategoriesController(RecipeService recipeService) : ControllerBase
{
    /// <summary>Gets all recipe categories ordered by name.</summary>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="200">Returns all available recipe categories.</response>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<CategoryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CategoryDto>>> GetAll(
        CancellationToken cancellationToken)
    {
        var categories = await recipeService.GetCategoriesAsync(cancellationToken);
        return Ok(categories);
    }
}
