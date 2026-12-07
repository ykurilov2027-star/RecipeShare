using Microsoft.EntityFrameworkCore;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;
using RecipeShare.Data;
using RecipeShare.Models;

namespace RecipeShare.Infrastructure.Persistence.Repositories;

public sealed class RecipeRepository(AppDbContext dbContext) : IRecipeRepository
{
    public async Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync(
        CancellationToken cancellationToken) =>
        await dbContext.Categories
            .AsNoTracking()
            .OrderBy(category => category.Name)
            .Select(category => new CategoryDto(category.Id, category.Name))
            .ToListAsync(cancellationToken);

    public async Task<PagedResult<RecipeDto>> GetPagedAsync(
        RecipeQueryParameters parameters,
        int? currentUserId,
        int? authorId,
        int? favoritedByUserId,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Recipes
            .AsNoTracking()
            .AsQueryable();

        if (authorId is int recipeAuthorId)
        {
            query = query.Where(recipe => recipe.AuthorId == recipeAuthorId);
        }

        if (favoritedByUserId is int favoriteUserId)
        {
            query = query.Where(recipe => recipe.FavoritedBy.Any(favorite =>
                favorite.UserId == favoriteUserId));
        }

        if (!string.IsNullOrWhiteSpace(parameters.Search))
        {
            var search = parameters.Search.Trim();
            query = query.Where(recipe =>
                recipe.Title.Contains(search) || recipe.Description.Contains(search));
        }

        if (parameters.CategoryId is int categoryId)
        {
            query = query.Where(recipe => recipe.CategoryId == categoryId);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var descending = string.Equals(parameters.Order, "desc", StringComparison.OrdinalIgnoreCase);
        var orderedQuery = (parameters.SortBy?.ToLowerInvariant(), descending) switch
        {
            ("categoryname", false) => query.OrderBy(recipe => recipe.Category!.Name).ThenBy(recipe => recipe.Id),
            ("categoryname", true) => query.OrderByDescending(recipe => recipe.Category!.Name).ThenBy(recipe => recipe.Id),
            ("cookingtimeinminutes", false) => query.OrderBy(recipe => recipe.CookingTimeInMinutes).ThenBy(recipe => recipe.Id),
            ("cookingtimeinminutes", true) => query.OrderByDescending(recipe => recipe.CookingTimeInMinutes).ThenBy(recipe => recipe.Id),
            ("title", true) => query.OrderByDescending(recipe => recipe.Title).ThenBy(recipe => recipe.Id),
            _ => query.OrderBy(recipe => recipe.Title).ThenBy(recipe => recipe.Id)
        };

        var skip = (int)Math.Min((long)(parameters.Page - 1) * parameters.PageSize, int.MaxValue);
        var items = await orderedQuery
            .Skip(skip)
            .Take(parameters.PageSize)
            .Select(recipe => new RecipeDto(
                recipe.Id,
                recipe.Title,
                recipe.Description,
                recipe.Ingredients,
                recipe.Instructions,
                recipe.CookingTimeInMinutes,
                recipe.CategoryId,
                recipe.Category!.Name,
                recipe.Author!.Username,
                recipe.FavoritedBy.Count,
                currentUserId.HasValue && recipe.FavoritedBy.Any(favorite =>
                    favorite.UserId == currentUserId.Value),
                recipe.Location,
                recipe.Latitude,
                recipe.Longitude))
            .ToListAsync(cancellationToken);

        return new PagedResult<RecipeDto>(items, parameters.Page, parameters.PageSize, totalCount);
    }

    public Task<RecipeDetailDto?> GetByIdAsync(
        int id,
        int? currentUserId,
        CancellationToken cancellationToken) =>
        dbContext.Recipes
            .AsNoTracking()
            .Where(recipe => recipe.Id == id)
            .Select(recipe => new RecipeDetailDto(
                recipe.Id,
                recipe.Title,
                recipe.Description,
                recipe.Ingredients,
                recipe.Instructions,
                recipe.CookingTimeInMinutes,
                recipe.CategoryId,
                recipe.Category!.Name,
                recipe.Author!.Username,
                recipe.FavoritedBy.Count,
                currentUserId.HasValue && recipe.FavoritedBy.Any(favorite =>
                    favorite.UserId == currentUserId.Value),
                recipe.Location,
                recipe.Latitude,
                recipe.Longitude))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<int?> GetAuthorIdAsync(
        int recipeId,
        CancellationToken cancellationToken) =>
        dbContext.Recipes
            .AsNoTracking()
            .Where(recipe => recipe.Id == recipeId)
            .Select(recipe => (int?)recipe.AuthorId)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<RecipeDto?> AddRecipeAsync(
        CreateRecipeRequest request,
        int authorId,
        Coordinates? coordinates,
        CancellationToken cancellationToken)
    {
        var category = await FindCategoryAsync(request.CategoryId, cancellationToken);
        if (category is null)
        {
            return null;
        }

        var recipe = new Recipe { AuthorId = authorId };
        ApplyRecipeDetails(
            recipe,
            request.Title,
            request.Description,
            request.Ingredients,
            request.Instructions,
            request.CookingTimeInMinutes,
            request.CategoryId,
            request.Location,
            coordinates);

        dbContext.Recipes.Add(recipe);
        await dbContext.SaveChangesAsync(cancellationToken);

        var authorUsername = await GetAuthorUsernameAsync(authorId, cancellationToken);
        return ToRecipeDto(recipe, category.Name, authorUsername, favoriteCount: 0, isFavorite: false);
    }

    public async Task<RecipeDto?> UpdateRecipeAsync(
        int recipeId,
        int currentUserId,
        UpdateRecipeRequest request,
        Coordinates? coordinates,
        CancellationToken cancellationToken)
    {
        var recipe = await dbContext.Recipes
            .FirstOrDefaultAsync(
                recipe => recipe.Id == recipeId,
                cancellationToken);
        if (recipe is null)
        {
            return null;
        }

        var category = await FindCategoryAsync(request.CategoryId, cancellationToken);
        if (category is null)
        {
            return null;
        }

        ApplyRecipeDetails(
            recipe,
            request.Title,
            request.Description,
            request.Ingredients,
            request.Instructions,
            request.CookingTimeInMinutes,
            request.CategoryId,
            request.Location,
            coordinates);
        await dbContext.SaveChangesAsync(cancellationToken);

        var authorUsername = await GetAuthorUsernameAsync(recipe.AuthorId, cancellationToken);
        var favoriteCount = await dbContext.UserFavoriteRecipes.CountAsync(
            favorite => favorite.RecipeId == recipe.Id,
            cancellationToken);
        var isFavorite = await dbContext.UserFavoriteRecipes.AnyAsync(
            favorite => favorite.RecipeId == recipe.Id && favorite.UserId == currentUserId,
            cancellationToken);

        return ToRecipeDto(recipe, category.Name, authorUsername, favoriteCount, isFavorite);
    }

    public async Task<(bool Deleted, string? CoverImagePath)> DeleteRecipeAsync(
        int recipeId,
        CancellationToken cancellationToken)
    {
        var recipe = await dbContext.Recipes
            .FirstOrDefaultAsync(recipe => recipe.Id == recipeId, cancellationToken);
        if (recipe is null)
        {
            return (false, null);
        }

        var coverImagePath = recipe.CoverImagePath;
        dbContext.Recipes.Remove(recipe);
        await dbContext.SaveChangesAsync(cancellationToken);
        return (true, coverImagePath);
    }

    private Task<Category?> FindCategoryAsync(int categoryId, CancellationToken cancellationToken) =>
        dbContext.Categories
            .AsNoTracking()
            .FirstOrDefaultAsync(category => category.Id == categoryId, cancellationToken);

    private Task<string> GetAuthorUsernameAsync(int authorId, CancellationToken cancellationToken) =>
        dbContext.Users
            .AsNoTracking()
            .Where(user => user.Id == authorId)
            .Select(user => user.Username)
            .SingleAsync(cancellationToken);

    private static void ApplyRecipeDetails(
        Recipe recipe,
        string title,
        string description,
        string ingredients,
        string instructions,
        int cookingTimeInMinutes,
        int categoryId,
        string? location,
        Coordinates? coordinates)
    {
        recipe.Title = title.Trim();
        recipe.Description = description.Trim();
        recipe.Ingredients = ingredients.Trim();
        recipe.Instructions = instructions.Trim();
        recipe.CookingTimeInMinutes = cookingTimeInMinutes;
        recipe.CategoryId = categoryId;
        recipe.Location = NormalizeLocation(location);
        recipe.Latitude = coordinates?.Latitude;
        recipe.Longitude = coordinates?.Longitude;
    }

    private static RecipeDto ToRecipeDto(
        Recipe recipe,
        string categoryName,
        string authorUsername,
        int favoriteCount,
        bool isFavorite) =>
        new(
            recipe.Id,
            recipe.Title,
            recipe.Description,
            recipe.Ingredients,
            recipe.Instructions,
            recipe.CookingTimeInMinutes,
            recipe.CategoryId,
            categoryName,
            authorUsername,
            favoriteCount,
            isFavorite,
            recipe.Location,
            recipe.Latitude,
            recipe.Longitude);

    private static string? NormalizeLocation(string? location) =>
        string.IsNullOrWhiteSpace(location) ? null : location.Trim();

    public async Task<bool> SetFavoriteAsync(
        int recipeId,
        int userId,
        bool isFavorite,
        CancellationToken cancellationToken)
    {
        if (!await dbContext.Recipes.AnyAsync(recipe => recipe.Id == recipeId, cancellationToken))
        {
            return false;
        }

        var favorite = await dbContext.UserFavoriteRecipes.FindAsync(
            [userId, recipeId],
            cancellationToken);
        if (isFavorite && favorite is null)
        {
            dbContext.UserFavoriteRecipes.Add(new UserFavoriteRecipe
            {
                UserId = userId,
                RecipeId = recipeId
            });
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        else if (!isFavorite && favorite is not null)
        {
            dbContext.UserFavoriteRecipes.Remove(favorite);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return true;
    }

    public async Task<(bool Updated, string? PreviousPath)> UpdateCoverImagePathAsync(
        int recipeId,
        string coverImagePath,
        CancellationToken cancellationToken)
    {
        var recipe = await dbContext.Recipes
            .FirstOrDefaultAsync(
                recipe => recipe.Id == recipeId,
                cancellationToken);
        if (recipe is null)
        {
            return (false, null);
        }

        var previousPath = recipe.CoverImagePath;
        recipe.CoverImagePath = coverImagePath;
        await dbContext.SaveChangesAsync(cancellationToken);
        return (true, previousPath);
    }

    public Task<string?> GetCoverImagePathAsync(
        int recipeId,
        CancellationToken cancellationToken) =>
        dbContext.Recipes
            .AsNoTracking()
            .Where(recipe => recipe.Id == recipeId)
            .Select(recipe => recipe.CoverImagePath)
            .FirstOrDefaultAsync(cancellationToken);
}
