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
    public async Task CreateRecipe_ReturnsCreatedAndPersistsRecipe()
    {
        var categoryId = await SeedCategoryAsync();
        var request = new CreateRecipeRequest
        {
            Title = "Sourdough bread",
            Description = "A simple loaf.",
            Ingredients = "Flour, water, salt",
            Instructions = "Mix, proof, and bake.",
            CookingTimeInMinutes = 90,
            CategoryId = categoryId
        };

        var response = await Client.PostAsJsonAsync("/api/recipes", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        var recipe = await response.Content.ReadFromJsonAsync<RecipeDto>();
        Assert.NotNull(recipe);
        Assert.Equal("Sourdough bread", recipe.Title);
        Assert.Equal(1, await CountRecipesAsync());
    }

    [Fact]
    public async Task CreateRecipe_WithInvalidRequest_ReturnsBadRequest()
    {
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
    public async Task CreateRegistration_TwiceForSameEmail_ReturnsConflict()
    {
        var categoryId = await SeedCategoryAsync();
        var recipeId = await SeedRecipeAsync(categoryId);
        var request = new CreateRegistrationRequest
        {
            AttendeeName = "Test attendee",
            AttendeeEmail = "attendee@example.test"
        };

        var firstResponse = await Client.PostAsJsonAsync(
            $"/api/recipes/{recipeId}/registrations",
            request);
        var duplicateResponse = await Client.PostAsJsonAsync(
            $"/api/recipes/{recipeId}/registrations",
            request with { AttendeeEmail = "ATTENDEE@example.test" });

        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicateResponse.StatusCode);
        Assert.Equal(1, await CountRegistrationsAsync(recipeId));
    }

    [Fact]
    public async Task GetMissingRecipe_ReturnsNotFound()
    {
        var response = await Client.GetAsync("/api/recipes/999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
