using System.Net;
using System.Net.Http.Json;
using RecipeShare.Application.DTOs;
using Xunit;

namespace RecipeShare.Tests.Integration;

[Collection("RecipeShare integration tests")]
public sealed class RecipeEndpointsTests(RecipeShareWebApplicationFactory factory)
    : IntegrationTestBase(factory)
{
    [Fact]
    public async Task GetCategories_ReturnsAvailableCategoriesInNameOrder()
    {
        await SeedCategoryAsync("Zest");
        await SeedCategoryAsync("Basil");

        var response = await Client.GetAsync("/api/categories");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var categories = await response.Content.ReadFromJsonAsync<List<CategoryDto>>();
        Assert.NotNull(categories);
        Assert.Equal(["Basil", "Zest"], categories.Select(category => category.Name));
    }

    [Fact]
    public async Task CreateRecipe_ReturnsCreatedAndPersistsRecipe()
    {
        var author = await SignInTestUserAsync();
        var categoryId = await SeedCategoryAsync();
        var request = new CreateRecipeRequest
        {
            Title = "Sourdough bread",
            Description = "A simple loaf.",
            Ingredients = "Flour, water, salt",
            Instructions = "Mix, proof, and bake.",
            CookingTimeInMinutes = 90,
            CategoryId = categoryId,
            Location = "Test kitchen"
        };

        var response = await Client.PostAsJsonAsync("/api/recipes", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        var recipe = await response.Content.ReadFromJsonAsync<RecipeDto>();
        Assert.NotNull(recipe);
        Assert.Equal("Sourdough bread", recipe.Title);
        Assert.Equal(author.Username, recipe.AuthorUsername);
        Assert.Equal("Test kitchen", recipe.Location);
        Assert.Equal(40.7128, recipe.Latitude);
        Assert.Equal(-74.006, recipe.Longitude);
        Assert.Equal(0, recipe.FavoriteCount);
        Assert.Equal(1, await CountRecipesAsync());
    }

    [Fact]
    public async Task UpdateRecipe_ChangesRecipeAndReturnsUpdatedData()
    {
        var categoryId = await SeedCategoryAsync();
        var recipeId = await SeedRecipeAsync(categoryId);
        var request = new UpdateRecipeRequest
        {
            Title = "Updated recipe",
            Description = "A refreshed description.",
            Ingredients = "Herbs and vegetables",
            Instructions = "Prepare and serve.",
            CookingTimeInMinutes = 45,
            CategoryId = categoryId,
            Location = "Updated test kitchen"
        };

        var response = await Client.PutAsJsonAsync($"/api/recipes/{recipeId}", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var recipe = await response.Content.ReadFromJsonAsync<RecipeDto>();
        Assert.NotNull(recipe);
        Assert.Equal("Updated recipe", recipe.Title);
        Assert.Equal(45, recipe.CookingTimeInMinutes);
        Assert.Equal(51.5074, recipe.Latitude);
        Assert.Equal(-0.1278, recipe.Longitude);
    }

    [Fact]
    public async Task CreateRecipe_WithInvalidRequest_ReturnsBadRequest()
    {
        await SignInTestUserAsync();
        var response = await Client.PostAsJsonAsync("/api/recipes", new
        {
            title = " ",
            description = "Description",
            ingredients = "Flour",
            instructions = "Bake",
            cookingTimeInMinutes = 30,
            categoryId = 1
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await CountRecipesAsync());
    }

    [Fact]
    public async Task CreateRecipe_WithMissingCategory_ReturnsNotFound()
    {
        await SignInTestUserAsync();
        var request = new CreateRecipeRequest
        {
            Title = "Sourdough bread",
            Description = "A simple loaf.",
            Ingredients = "Flour, water, salt",
            Instructions = "Mix, proof, and bake.",
            CookingTimeInMinutes = 90,
            CategoryId = 999
        };

        var response = await Client.PostAsJsonAsync("/api/recipes", request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, await CountRecipesAsync());
    }

    [Fact]
    public async Task GetMissingRecipe_ReturnsNotFound()
    {
        var response = await Client.GetAsync("/api/recipes/999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Favorites_UpdateRecipeCountAndCurrentUserState()
    {
        var categoryId = await SeedCategoryAsync();
        var recipeId = await SeedRecipeAsync(categoryId);

        var addResponse = await Client.PostAsync($"/api/recipes/{recipeId}/favorite", null);
        var duplicateResponse = await Client.PostAsync($"/api/recipes/{recipeId}/favorite", null);
        var recipeResponse = await Client.GetAsync($"/api/recipes/{recipeId}");
        var favoritesResponse = await Client.GetAsync("/api/recipes/favorites");

        Assert.Equal(HttpStatusCode.NoContent, addResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, duplicateResponse.StatusCode);
        var recipe = await recipeResponse.Content.ReadFromJsonAsync<RecipeDetailDto>();
        var favorites = await favoritesResponse.Content.ReadFromJsonAsync<PagedResult<RecipeDto>>();
        Assert.NotNull(recipe);
        Assert.Equal(1, recipe.FavoriteCount);
        Assert.True(recipe.IsFavorite);
        Assert.NotNull(favorites);
        Assert.Contains(favorites.Items, item => item.Id == recipeId);

        var removeResponse = await Client.DeleteAsync($"/api/recipes/{recipeId}/favorite");
        recipeResponse = await Client.GetAsync($"/api/recipes/{recipeId}");
        recipe = await recipeResponse.Content.ReadFromJsonAsync<RecipeDetailDto>();

        Assert.Equal(HttpStatusCode.NoContent, removeResponse.StatusCode);
        Assert.NotNull(recipe);
        Assert.Equal(0, recipe.FavoriteCount);
        Assert.False(recipe.IsFavorite);
    }
}
