using Microsoft.AspNetCore.Http;
using RecipeShare.Application.Authorization;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;
using RecipeShare.Domain.Exceptions;
using RecipeShare.Models;

namespace RecipeShare.Application.Services;

public sealed class RecipeService(
    IRecipeRepository recipeRepository,
    IUserRepository userRepository,
    IGeocodingService geocodingService,
    ICoverImageStorage coverImageStorage,
    CoverImageUploadValidator coverImageUploadValidator)
{
    public Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync(CancellationToken cancellationToken) =>
        recipeRepository.GetCategoriesAsync(cancellationToken);

    public async Task UploadCoverImageAsync(
        int recipeId,
        CurrentActor actor,
        IFormFile file,
        CancellationToken cancellationToken)
    {
        await coverImageUploadValidator.ValidateAsync(file, cancellationToken);

        var ownerId = await recipeRepository.GetAuthorIdAsync(recipeId, cancellationToken)
            ?? throw new NotFoundException($"Recipe {recipeId} was not found.");
        actor.RequireOwnerOrAny(ownerId, Authority.RecipesCoverOwn, Authority.RecipesCoverAny);

        var storedPath = await coverImageStorage.SaveAsync(file, cancellationToken);
        (bool Updated, string? PreviousPath) update;

        try
        {
            update = await recipeRepository.UpdateCoverImagePathAsync(
                recipeId,
                storedPath,
                cancellationToken);
            if (!update.Updated)
            {
                throw new NotFoundException($"Recipe {recipeId} was not found.");
            }
        }
        catch (Exception updateException)
        {
            await RollbackUploadedCoverAsync(storedPath, updateException);
            throw;
        }

        if (update.PreviousPath is not null)
        {
            await coverImageStorage.DeleteAsync(update.PreviousPath, CancellationToken.None);
        }
    }

    private async Task RollbackUploadedCoverAsync(string storedPath, Exception updateException)
    {
        try
        {
            await coverImageStorage.DeleteAsync(storedPath, CancellationToken.None);
        }
        catch (Exception cleanupException)
        {
            throw new AggregateException(
                "Updating the recipe cover failed and the uploaded file could not be removed.",
                updateException,
                cleanupException);
        }
    }

    public Task<string?> GetCoverImagePathAsync(int recipeId, CancellationToken cancellationToken) =>
        recipeRepository.GetCoverImagePathAsync(recipeId, cancellationToken);

    public Task<PagedResult<RecipeDto>> GetPagedAsync(
        RecipeQueryParameters parameters,
        int? currentUserId,
        int? authorId,
        int? favoritedByUserId,
        CancellationToken cancellationToken) =>
        recipeRepository.GetPagedAsync(
            parameters,
            currentUserId,
            authorId,
            favoritedByUserId,
            cancellationToken);

    public async Task<RecipeDetailDto> GetByIdAsync(
        int id,
        int? currentUserId,
        CancellationToken cancellationToken) =>
        await recipeRepository.GetByIdAsync(id, currentUserId, cancellationToken)
        ?? throw new NotFoundException($"Recipe {id} was not found.");

    public async Task<RecipeDto> CreateRecipeAsync(
        CreateRecipeRequest request,
        CurrentActor actor,
        CancellationToken cancellationToken)
    {
        actor.Require(Authority.RecipesCreate);
        if (await userRepository.GetByIdAsync(actor.UserId, cancellationToken) is null)
        {
            throw new NotFoundException("The authenticated account no longer exists.");
        }

        var coordinates = await ValidateAndGeocodeAsync(
            request.Title,
            request.Description,
            request.Ingredients,
            request.Instructions,
            request.CookingTimeInMinutes,
            request.CategoryId,
            request.Location,
            cancellationToken);
        return await recipeRepository.AddRecipeAsync(
            request,
            actor.UserId,
            coordinates,
            cancellationToken)
            ?? throw new NotFoundException($"Category {request.CategoryId} was not found.");
    }

    public async Task<RecipeDto> UpdateRecipeAsync(
        int recipeId,
        CurrentActor actor,
        UpdateRecipeRequest request,
        CancellationToken cancellationToken)
    {
        var ownerId = await recipeRepository.GetAuthorIdAsync(recipeId, cancellationToken)
            ?? throw new NotFoundException($"Recipe {recipeId} was not found.");
        actor.RequireOwnerOrAny(ownerId, Authority.RecipesUpdateOwn, Authority.RecipesUpdateAny);

        var coordinates = await ValidateAndGeocodeAsync(
            request.Title,
            request.Description,
            request.Ingredients,
            request.Instructions,
            request.CookingTimeInMinutes,
            request.CategoryId,
            request.Location,
            cancellationToken);
        return await recipeRepository.UpdateRecipeAsync(
            recipeId,
            actor.UserId,
            request,
            coordinates,
            cancellationToken)
            ?? throw new NotFoundException(
                $"Recipe {recipeId} or category {request.CategoryId} was not found.");
    }

    public async Task DeleteRecipeAsync(
        int recipeId,
        CurrentActor actor,
        CancellationToken cancellationToken)
    {
        actor.Require(Authority.RecipesDeleteAny);
        var result = await recipeRepository.DeleteRecipeAsync(recipeId, cancellationToken);
        if (!result.Deleted)
        {
            throw new NotFoundException($"Recipe {recipeId} was not found.");
        }

        if (result.CoverImagePath is not null)
        {
            await coverImageStorage.DeleteAsync(result.CoverImagePath, CancellationToken.None);
        }
    }

    private Task<Coordinates?> ValidateAndGeocodeAsync(
        string title,
        string description,
        string ingredients,
        string instructions,
        int cookingTimeInMinutes,
        int categoryId,
        string? location,
        CancellationToken cancellationToken)
    {
        ValidateRecipeRequest(
            title,
            description,
            ingredients,
            instructions,
            cookingTimeInMinutes,
            categoryId);
        return GeocodeLocationAsync(location, cancellationToken);
    }

    private Task<Coordinates?> GeocodeLocationAsync(
        string? location,
        CancellationToken cancellationToken) =>
        string.IsNullOrWhiteSpace(location)
            ? Task.FromResult<Coordinates?>(null)
            : geocodingService.GeocodeAsync(location.Trim(), cancellationToken);

    public async Task SetFavoriteAsync(
        int recipeId,
        CurrentActor actor,
        bool isFavorite,
        CancellationToken cancellationToken)
    {
        actor.Require(Authority.FavoritesManageOwn);
        if (await userRepository.GetByIdAsync(actor.UserId, cancellationToken) is null)
        {
            throw new NotFoundException("The authenticated account no longer exists.");
        }

        if (!await recipeRepository.SetFavoriteAsync(
            recipeId,
            actor.UserId,
            isFavorite,
            cancellationToken))
        {
            throw new NotFoundException($"Recipe {recipeId} was not found.");
        }
    }

    private static void ValidateRecipeRequest(
        string title,
        string description,
        string ingredients,
        string instructions,
        int cookingTimeInMinutes,
        int categoryId)
    {
        var errors = new Dictionary<string, string[]>();
        AddRequiredError(errors, nameof(CreateRecipeRequest.Title), title);
        AddRequiredError(errors, nameof(CreateRecipeRequest.Description), description);
        AddRequiredError(errors, nameof(CreateRecipeRequest.Ingredients), ingredients);
        AddRequiredError(errors, nameof(CreateRecipeRequest.Instructions), instructions);

        if (cookingTimeInMinutes is < 1 or > 1440)
        {
            errors[nameof(CreateRecipeRequest.CookingTimeInMinutes)] =
                ["Cooking time must be between 1 and 1440 minutes."];
        }

        if (categoryId < 1)
        {
            errors[nameof(CreateRecipeRequest.CategoryId)] = ["Category ID must be positive."];
        }

        ThrowIfInvalid(errors);
    }

    private static void AddRequiredError(
        IDictionary<string, string[]> errors,
        string field,
        string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors[field] = [$"{field} must not be blank."];
        }
    }

    private static void ThrowIfInvalid(Dictionary<string, string[]> errors)
    {
        if (errors.Count > 0)
        {
            throw new ValidationException("One or more domain validation errors occurred.", errors);
        }
    }
}
