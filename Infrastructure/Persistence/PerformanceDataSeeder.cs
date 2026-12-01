using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RecipeShare.Data;
using RecipeShare.Models;

namespace RecipeShare.Infrastructure.Persistence;

public sealed class PerformanceDataSeeder(
    AppDbContext dbContext,
    ILogger<PerformanceDataSeeder> logger)
{
    public const string CategoryPrefix = "Performance data ";
    private const int CategoryCount = 10;
    private const string SeedAuthorUsername = "perf-seed-author";
    private const string SeedAuthorNormalizedUsername = "PERF-SEED-AUTHOR";
    private const string SeedAuthorEmail = "perf-seed@recipeshare.local";
    private const string SeedAuthorNormalizedEmail = "PERF-SEED@RECIPESHARE.LOCAL";

    public async Task SeedAsync(
        int recipeCount,
        int batchSize,
        bool reset,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(recipeCount, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);

        var existingCategoryIds = await dbContext.Categories
            .Where(category => category.Name.StartsWith(CategoryPrefix))
            .Select(category => category.Id)
            .ToListAsync(cancellationToken);

        if (existingCategoryIds.Count > 0 && !reset)
        {
            logger.LogInformation(
                "Performance data already exists. Run with PerformanceSeed:Reset=true to replace it.");
            return;
        }

        if (existingCategoryIds.Count > 0)
        {
            await dbContext.UserFavoriteRecipes
                .Where(favorite => dbContext.Recipes
                    .Where(recipe => existingCategoryIds.Contains(recipe.CategoryId))
                    .Select(recipe => recipe.Id)
                    .Contains(favorite.RecipeId))
                .ExecuteDeleteAsync(cancellationToken);

            await dbContext.Recipes
                .Where(recipe => existingCategoryIds.Contains(recipe.CategoryId))
                .ExecuteDeleteAsync(cancellationToken);

            await dbContext.Categories
                .Where(category => existingCategoryIds.Contains(category.Id))
                .ExecuteDeleteAsync(cancellationToken);
        }

        var authorId = await GetOrCreateSeedAuthorIdAsync(cancellationToken);

        var categories = Enumerable.Range(1, CategoryCount)
            .Select(number => new Category
            {
                Name = $"{CategoryPrefix}{number:D2}"
            })
            .ToList();

        dbContext.Categories.AddRange(categories);
        await dbContext.SaveChangesAsync(cancellationToken);
        var categoryIds = categories.Select(category => category.Id).ToArray();
        dbContext.ChangeTracker.Clear();

        for (var offset = 0; offset < recipeCount; offset += batchSize)
        {
            var currentBatchSize = Math.Min(batchSize, recipeCount - offset);
            var recipes = Enumerable.Range(offset, currentBatchSize)
                .Select(index => CreateRecipe(index, recipeCount, categoryIds, authorId))
                .ToList();

            dbContext.Recipes.AddRange(recipes);
            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();

            logger.LogInformation(
                "Seeded {SeededCount} of {RecipeCount} performance recipes.",
                offset + currentBatchSize,
                recipeCount);
        }

        if (dbContext.Database.IsRelational())
        {
            await dbContext.Database.ExecuteSqlRawAsync(
                """ANALYZE "Recipes";""",
                cancellationToken);
            logger.LogInformation("Updated table statistics with ANALYZE \"Recipes\".");
        }
    }

    private async Task<int> GetOrCreateSeedAuthorIdAsync(CancellationToken cancellationToken)
    {
        var existingAuthorId = await dbContext.Users
            .Where(user => user.NormalizedUsername == SeedAuthorNormalizedUsername)
            .Select(user => (int?)user.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (existingAuthorId is int authorId)
        {
            return authorId;
        }

        var author = new User
        {
            Username = SeedAuthorUsername,
            NormalizedUsername = SeedAuthorNormalizedUsername,
            Email = SeedAuthorEmail,
            NormalizedEmail = SeedAuthorNormalizedEmail,
            PasswordHash = string.Empty
        };

        dbContext.Users.Add(author);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        return author.Id;
    }

    private static Recipe CreateRecipe(
        int index,
        int totalCount,
        IReadOnlyList<int> categoryIds,
        int authorId)
    {
        // Scatter titles and cooking times relative to insertion order so sorting requires real work without indexes.
        var scattered = (int)((index * 7919L + 104729L) % Math.Max(totalCount, 1));
        var cookingTime = 5 + (int)((index * 37L) % 236);

        return new Recipe
        {
            Title = $"Performance recipe {scattered:D6} #{index + 1:D6}",
            Description = "Generated data for measuring RecipeShare database queries.",
            Ingredients = $"Ingredient A{(index % 50) + 1:D2}, Ingredient B{(index % 30) + 1:D2}, olive oil, salt",
            Instructions = "Prepare ingredients, cook until tender, and serve warm.",
            CookingTimeInMinutes = cookingTime,
            CategoryId = categoryIds[index % categoryIds.Count],
            AuthorId = authorId,
            Location = $"Test kitchen {(index % 100) + 1:D3}"
        };
    }
}
