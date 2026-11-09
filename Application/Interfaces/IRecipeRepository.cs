using RecipeShare.Application.DTOs;

namespace RecipeShare.Application.Interfaces;

public interface IRecipeRepository
{
    Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync(CancellationToken cancellationToken);

    Task<PagedResult<RecipeDto>> GetPagedAsync(
        RecipeQueryParameters parameters,
        int? currentUserId,
        int? authorId,
        int? favoritedByUserId,
        CancellationToken cancellationToken);

    Task<RecipeDetailDto?> GetByIdAsync(
        int id,
        int? currentUserId,
        CancellationToken cancellationToken);

    Task<RecipeDto?> AddRecipeAsync(
        CreateRecipeRequest request,
        int authorId,
        Coordinates? coordinates,
        CancellationToken cancellationToken);

    Task<RecipeDto?> UpdateRecipeAsync(
        int recipeId,
        int authorId,
        UpdateRecipeRequest request,
        Coordinates? coordinates,
        CancellationToken cancellationToken);

    Task<bool> SetFavoriteAsync(
        int recipeId,
        int userId,
        bool isFavorite,
        CancellationToken cancellationToken);

    Task<(bool Updated, string? PreviousPath)> UpdateCoverImagePathAsync(
        int recipeId,
        int authorId,
        string coverImagePath,
        CancellationToken cancellationToken);

    Task<string?> GetCoverImagePathAsync(int recipeId, CancellationToken cancellationToken);
}
