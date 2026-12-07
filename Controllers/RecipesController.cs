using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RecipeShare.Api.Authorization;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;
using RecipeShare.Application.Services;
using RecipeShare.Models;

namespace RecipeShare.Controllers;

/// <summary>Provides endpoints for searching, retrieving, and managing recipes.</summary>
[ApiController]
[Route("api/recipes")]
public sealed class RecipesController(
    RecipeService recipeService,
    ICoverImageStorage coverImageStorage) : ControllerBase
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
        var result = await recipeService.GetPagedAsync(
            parameters,
            GetCurrentUserId(),
            null,
            null,
            cancellationToken);
        return Ok(result);
    }

    /// <summary>Gets recipes authored by the current user.</summary>
    /// <param name="parameters">Search, category, sort, and pagination options.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="200">Returns the current user's recipes.</response>
    /// <response code="400">The query parameters are invalid.</response>
    /// <response code="401">The user is not signed in.</response>
    /// <response code="403">The user lacks permission to list own recipes.</response>
    [Authorize(Policy = nameof(Authority.RecipesReadOwn))]
    [HttpGet("mine")]
    [ProducesResponseType(typeof(PagedResult<RecipeDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResult<RecipeDto>>> GetMine(
        [FromQuery] RecipeQueryParameters parameters,
        CancellationToken cancellationToken)
    {
        var actor = User.ToActor();
        return Ok(await recipeService.GetPagedAsync(
            parameters,
            actor.UserId,
            actor.UserId,
            null,
            cancellationToken));
    }

    /// <summary>Gets recipes saved by the current user.</summary>
    /// <param name="parameters">Search, category, sort, and pagination options.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="200">Returns the current user's favorites.</response>
    /// <response code="400">The query parameters are invalid.</response>
    /// <response code="401">The user is not signed in.</response>
    /// <response code="403">The user lacks permission to manage favorites.</response>
    [Authorize(Policy = nameof(Authority.FavoritesManageOwn))]
    [HttpGet("favorites")]
    [ProducesResponseType(typeof(PagedResult<RecipeDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResult<RecipeDto>>> GetFavorites(
        [FromQuery] RecipeQueryParameters parameters,
        CancellationToken cancellationToken)
    {
        var actor = User.ToActor();
        return Ok(await recipeService.GetPagedAsync(
            parameters,
            actor.UserId,
            null,
            actor.UserId,
            cancellationToken));
    }

    /// <summary>Gets a recipe with its author and favorite details.</summary>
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
        var recipe = await recipeService.GetByIdAsync(id, GetCurrentUserId(), cancellationToken);
        return Ok(recipe);
    }

    /// <summary>Creates a recipe.</summary>
    /// <param name="request">Recipe data to create.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="201">Returns the created recipe and its location.</response>
    /// <response code="400">The request body is invalid.</response>
    /// <response code="401">The user is not authenticated.</response>
    /// <response code="403">The user lacks permission to create recipes.</response>
    /// <response code="404">The specified category or authenticated account does not exist.</response>
    /// <response code="422">The recipe violates a domain validation rule.</response>
    [Authorize(Policy = nameof(Authority.RecipesCreate))]
    [HttpPost]
    [ProducesResponseType(typeof(RecipeDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<RecipeDto>> Create(
        CreateRecipeRequest request,
        CancellationToken cancellationToken)
    {
        var recipe = await recipeService.CreateRecipeAsync(
            request,
            User.ToActor(),
            cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = recipe.Id }, recipe);
    }

    /// <summary>Replaces an existing recipe's data.</summary>
    /// <param name="id">Recipe identifier.</param>
    /// <param name="request">Updated recipe data.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="200">Returns the updated recipe.</response>
    /// <response code="400">The request body is invalid.</response>
    /// <response code="401">The user is not authenticated.</response>
    /// <response code="403">The user does not own the recipe or lacks update permission.</response>
    /// <response code="404">The recipe or category does not exist.</response>
    [Authorize(Policy = "RecipesUpdate")]
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(RecipeDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RecipeDto>> Update(
        int id,
        UpdateRecipeRequest request,
        CancellationToken cancellationToken)
    {
        var recipe = await recipeService.UpdateRecipeAsync(
            id,
            User.ToActor(),
            request,
            cancellationToken);
        return Ok(recipe);
    }

    /// <summary>Deletes a recipe (administrator permission required).</summary>
    /// <param name="id">Recipe identifier.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="204">The recipe was deleted.</response>
    /// <response code="401">The user is not authenticated.</response>
    /// <response code="403">The user lacks permission to delete recipes.</response>
    /// <response code="404">No recipe has the specified identifier.</response>
    [Authorize(Policy = nameof(Authority.RecipesDeleteAny))]
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        int id,
        CancellationToken cancellationToken)
    {
        await recipeService.DeleteRecipeAsync(id, User.ToActor(), cancellationToken);
        return NoContent();
    }

    /// <summary>Adds the recipe to the current user's favorites.</summary>
    /// <param name="id">Recipe identifier.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="204">The recipe is in the user's favorites.</response>
    /// <response code="401">The user is not signed in.</response>
    /// <response code="403">The user lacks permission to manage favorites.</response>
    /// <response code="404">No recipe or user account has the specified identifier.</response>
    [Authorize(Policy = nameof(Authority.FavoritesManageOwn))]
    [HttpPost("{id:int}/favorite")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AddFavorite(int id, CancellationToken cancellationToken)
    {
        await recipeService.SetFavoriteAsync(
            id,
            User.ToActor(),
            true,
            cancellationToken);
        return NoContent();
    }

    /// <summary>Removes the recipe from the current user's favorites.</summary>
    /// <param name="id">Recipe identifier.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="204">The recipe is not in the user's favorites.</response>
    /// <response code="401">The user is not signed in.</response>
    /// <response code="403">The user lacks permission to manage favorites.</response>
    /// <response code="404">No recipe or user account has the specified identifier.</response>
    [Authorize(Policy = nameof(Authority.FavoritesManageOwn))]
    [HttpDelete("{id:int}/favorite")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveFavorite(int id, CancellationToken cancellationToken)
    {
        await recipeService.SetFavoriteAsync(
            id,
            User.ToActor(),
            false,
            cancellationToken);
        return NoContent();
    }

    /// <summary>Uploads or replaces a recipe cover image.</summary>
    /// <param name="id">Recipe identifier.</param>
    /// <param name="file">A JPEG or PNG image no larger than the configured limit.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="204">The cover image was stored.</response>
    /// <response code="400">The file is empty, too large, or has an unsupported type.</response>
    /// <response code="401">The user is not authenticated.</response>
    /// <response code="403">The user does not own the recipe or lacks cover permission.</response>
    /// <response code="404">No recipe has the specified identifier.</response>
    [Authorize(Policy = "RecipesCover")]
    [HttpPost("{id:int}/cover")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UploadCover(
        int id,
        IFormFile file,
        CancellationToken cancellationToken)
    {
        await recipeService.UploadCoverImageAsync(
            id,
            User.ToActor(),
            file,
            cancellationToken);
        return NoContent();
    }

    /// <summary>Downloads a recipe cover image.</summary>
    /// <param name="id">Recipe identifier.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <response code="200">Returns the recipe's cover image.</response>
    /// <response code="404">The recipe or its cover image does not exist.</response>
    [HttpGet("{id:int}/cover")]
    [Produces("image/jpeg", "image/png")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCover(
        int id,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var storedPath = await recipeService.GetCoverImagePathAsync(id, cancellationToken);
        if (storedPath is null)
        {
            return NotFound();
        }

        var image = coverImageStorage.OpenRead(storedPath);
        if (image is null)
        {
            return NotFound();
        }

        return File(image.Stream, image.ContentType);
    }

    private int? GetCurrentUserId()
    {
        var value = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(value, out var userId) ? userId : null;
    }
}
