using Microsoft.AspNetCore.Mvc;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Services;

namespace RecipeShare.Controllers;

[ApiController]
[Route("api/recipes")]
public sealed class RecipesController(RecipeService recipeService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<RecipeDto>>> GetAll(
        [FromQuery] RecipeQueryParameters parameters,
        CancellationToken cancellationToken)
    {
        var result = await recipeService.GetPagedAsync(parameters, cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<RecipeDetailDto>> GetById(
        int id,
        CancellationToken cancellationToken)
    {
        var recipe = await recipeService.GetByIdAsync(id, cancellationToken);
        return Ok(recipe);
    }

    [HttpPost]
    public async Task<ActionResult<RecipeDto>> Create(
        CreateRecipeRequest request,
        CancellationToken cancellationToken)
    {
        var recipe = await recipeService.CreateRecipeAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = recipe.Id }, recipe);
    }
}
