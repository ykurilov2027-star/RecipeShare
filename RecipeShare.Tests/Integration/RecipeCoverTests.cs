using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RecipeShare.Data;
using RecipeShare.Application.Interfaces;
using Xunit;

namespace RecipeShare.Tests.Integration;

[Collection("RecipeShare integration tests")]
public sealed class RecipeCoverTests(RecipeShareWebApplicationFactory factory)
    : IntegrationTestBase(factory)
{
    [Fact]
    public async Task UploadCover_StoresImageAndGetCoverReturnsIt()
    {
        var categoryId = await SeedCategoryAsync();
        var recipeId = await SeedRecipeAsync(categoryId);
        var imageBytes = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3 };

        using var form = CreateImageForm(imageBytes);
        var uploadResponse = await Client.PostAsync(
            $"/api/recipes/{recipeId}/cover",
            form);

        Assert.Equal(HttpStatusCode.NoContent, uploadResponse.StatusCode);

        await using var scope = Factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var storedPath = await dbContext.Recipes
            .Where(recipe => recipe.Id == recipeId)
            .Select(recipe => recipe.CoverImagePath)
            .SingleAsync();
        Assert.False(string.IsNullOrWhiteSpace(storedPath));

        using var downloadResponse = await Client.GetAsync($"/api/recipes/{recipeId}/cover");

        Assert.Equal(HttpStatusCode.OK, downloadResponse.StatusCode);
        Assert.Equal("image/png", downloadResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal(imageBytes, await downloadResponse.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task UploadCover_WithUnsupportedFileType_ReturnsBadRequest()
    {
        var categoryId = await SeedCategoryAsync();
        var recipeId = await SeedRecipeAsync(categoryId);
        using var form = CreateImageForm([1, 2, 3], "cover.gif", "image/gif");

        var response = await Client.PostAsync($"/api/recipes/{recipeId}/cover", form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task UploadCover_ForMissingRecipe_ReturnsNotFound()
    {
        await SignInTestUserAsync();
        using var form = CreateImageForm([137, 80, 78, 71], "cover.png", "image/png");

        var response = await Client.PostAsync("/api/recipes/999/cover", form);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetCover_WhenRecipeHasNoCover_ReturnsNotFound()
    {
        var categoryId = await SeedCategoryAsync();
        var recipeId = await SeedRecipeAsync(categoryId);

        var response = await Client.GetAsync($"/api/recipes/{recipeId}/cover");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task UploadCover_WhenReplacingImage_RemovesPreviousFile()
    {
        var categoryId = await SeedCategoryAsync();
        var recipeId = await SeedRecipeAsync(categoryId);
        using var firstForm = CreateImageForm([137, 80, 78, 71]);
        using var firstResponse = await Client.PostAsync(
            $"/api/recipes/{recipeId}/cover",
            firstForm);
        Assert.Equal(HttpStatusCode.NoContent, firstResponse.StatusCode);

        string previousPath;
        using (var scope = Factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            previousPath = (await dbContext.Recipes
                .Where(recipe => recipe.Id == recipeId)
                .Select(recipe => recipe.CoverImagePath)
                .SingleAsync())!;
            var storage = scope.ServiceProvider.GetRequiredService<ICoverImageStorage>();
            var previousImage = storage.OpenRead(previousPath);
            Assert.NotNull(previousImage);
            previousImage.Stream.Dispose();
        }

        using var replacementForm = CreateImageForm([137, 80, 78, 71, 5]);
        using var replacementResponse = await Client.PostAsync(
            $"/api/recipes/{recipeId}/cover",
            replacementForm);

        Assert.Equal(HttpStatusCode.NoContent, replacementResponse.StatusCode);
        using var finalScope = Factory.Services.CreateScope();
        var finalStorage = finalScope.ServiceProvider.GetRequiredService<ICoverImageStorage>();
        Assert.Null(finalStorage.OpenRead(previousPath));
    }

    private static MultipartFormDataContent CreateImageForm(
        byte[] imageBytes,
        string fileName = "cover.png",
        string contentType = "image/png")
    {
        var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(imageBytes);
        fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "file", fileName);
        return form;
    }
}
