using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RecipeShare.Data;
using RecipeShare.Models;
using Xunit;

namespace RecipeShare.Tests.Integration;

public abstract class IntegrationTestBase(
    RecipeShareWebApplicationFactory factory) : IAsyncLifetime
{
    protected RecipeShareWebApplicationFactory Factory { get; } = factory;

    protected HttpClient Client { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Client = Factory.CreateClient();
        await Factory.ResetDatabaseAsync();
    }

    public Task DisposeAsync()
    {
        Client.Dispose();
        return Task.CompletedTask;
    }

    protected async Task<int> SeedCategoryAsync(string name = "Test category")
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var category = new Category { Name = name };
        dbContext.Categories.Add(category);
        await dbContext.SaveChangesAsync();
        return category.Id;
    }

    protected async Task<int> SeedRecipeAsync(int categoryId, string title = "Test recipe")
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var recipe = new Recipe
        {
            Title = title,
            Description = "A recipe for integration tests.",
            Ingredients = "Flour, water",
            Instructions = "Mix and bake.",
            CookingTimeInMinutes = 30,
            CategoryId = categoryId
        };
        dbContext.Recipes.Add(recipe);
        await dbContext.SaveChangesAsync();
        return recipe.Id;
    }

    protected async Task<int> CountRecipesAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await dbContext.Recipes.CountAsync();
    }

    protected async Task<int> CountRegistrationsAsync(int recipeId)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await dbContext.Registrations.CountAsync(registration => registration.RecipeId == recipeId);
    }
}
