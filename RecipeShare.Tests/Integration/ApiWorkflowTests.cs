using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;
using RecipeShare.Data;
using RecipeShare.Models;
using Xunit;

namespace RecipeShare.Tests.Integration;

public sealed class ApiWorkflowTests(SqliteApiTestFactory factory)
    : IClassFixture<SqliteApiTestFactory>, IAsyncLifetime
{
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        await factory.ResetDatabaseAsync();
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task AuthenticatedRecipeFavoriteAndCoverWorkflow_WorksEndToEnd()
    {
        var healthResponse = await _client.GetAsync("/api/health");
        var categoriesResponse = await _client.GetAsync("/api/categories");
        Assert.Equal(HttpStatusCode.OK, healthResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, categoriesResponse.StatusCode);

        var suffix = Guid.NewGuid().ToString("N");
        var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
        var registerResponse = await _client.PostAsJsonAsync(
            "/api/registrations",
            new RegisterUserRequest
            {
                Username = $"user-{suffix[..12]}",
                Email = $"{suffix}@example.test",
                Password = password
            });
        Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);
        Assert.EndsWith("/api/registrations/me", registerResponse.Headers.Location?.ToString());
        var duplicateAccountResponse = await _client.PostAsJsonAsync(
            "/api/registrations",
            new RegisterUserRequest
            {
                Username = $"other-{suffix[..12]}",
                Email = $"{suffix}@example.test",
                Password = password
            });
        Assert.Equal(HttpStatusCode.Conflict, duplicateAccountResponse.StatusCode);
        var registration = await registerResponse.Content
            .ReadFromJsonAsync<CreateRegistrationResponse>();
        Assert.NotNull(registration);
        var account = new UserDto(
            registration.Registration.Id,
            registration.Registration.Username,
            registration.Registration.Email);

        var jobStatusResponse = await _client.GetAsync($"/jobs/{registration.JobId}");
        Assert.Equal(HttpStatusCode.OK, jobStatusResponse.StatusCode);
        var jobStatus = await jobStatusResponse.Content.ReadFromJsonAsync<JobStatusDto>();
        Assert.Equal(registration.JobId, jobStatus?.JobId);
        Assert.Contains(
            jobStatus?.Status,
            new[] { "Pending", "Processing", "Done", "Failed", "Cancelled" });
        var missingJobResponse = await _client.GetAsync($"/jobs/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missingJobResponse.StatusCode);
        Assert.Equal(
            "application/problem+json",
            missingJobResponse.Content.Headers.ContentType?.MediaType);

        var categoryId = await SeedCategoryAsync("Dinner");
        var memberCreateResponse = await _client.PostAsJsonAsync(
            "/api/recipes",
            new CreateRecipeRequest
            {
                Title = "Member blocked",
                Description = "Should be forbidden before Author role.",
                Ingredients = "Flour",
                Instructions = "Bake",
                CookingTimeInMinutes = 10,
                CategoryId = categoryId
            });
        Assert.Equal(HttpStatusCode.Forbidden, memberCreateResponse.StatusCode);

        await GrantAuthorAndRefreshCookieAsync(_client, account.Id, account.Email, password);

        var invalidRecipeResponse = await _client.PostAsJsonAsync(
            "/api/recipes",
            new
            {
                title = " ",
                description = "Description",
                ingredients = "Ingredients",
                instructions = "Instructions",
                cookingTimeInMinutes = 35,
                categoryId
            });
        var invalidQueryResponse = await _client.GetAsync("/api/recipes?page=0&pageSize=101");
        Assert.Equal(HttpStatusCode.BadRequest, invalidRecipeResponse.StatusCode);
        Assert.Equal("application/problem+json", invalidRecipeResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.BadRequest, invalidQueryResponse.StatusCode);

        var createResponse = await _client.PostAsJsonAsync(
            "/api/recipes",
            new CreateRecipeRequest
            {
                Title = "Roasted vegetables",
                Description = "Seasonal vegetables with herbs.",
                Ingredients = "Carrots, potatoes, herbs",
                Instructions = "Roast until tender.",
                CookingTimeInMinutes = 35,
                CategoryId = categoryId,
                Location = "Test kitchen"
            });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var recipe = await createResponse.Content.ReadFromJsonAsync<RecipeDto>();
        Assert.NotNull(recipe);
        Assert.Equal(account.Username, recipe.AuthorUsername);
        Assert.Equal("Test kitchen", recipe.Location);
        Assert.Equal(40.7128, recipe.Latitude);
        Assert.Equal(-74.006, recipe.Longitude);

        using var otherClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        var otherSuffix = Guid.NewGuid().ToString("N");
        var otherRegisterResponse = await otherClient.PostAsJsonAsync(
            "/api/registrations",
            new RegisterUserRequest
            {
                Username = $"user-{otherSuffix[..12]}",
                Email = $"{otherSuffix}@example.test",
                Password = password
            });
        Assert.Equal(HttpStatusCode.Created, otherRegisterResponse.StatusCode);
        var otherAccount = (await otherRegisterResponse.Content
            .ReadFromJsonAsync<CreateRegistrationResponse>())!.Registration;
        await GrantAuthorAndRefreshCookieAsync(otherClient, otherAccount.Id, otherAccount.Email, password);

        var nonOwnerUpdateResponse = await otherClient.PutAsJsonAsync(
            $"/api/recipes/{recipe.Id}",
            new UpdateRecipeRequest
            {
                Title = "Unauthorized edit",
                Description = "Not allowed.",
                Ingredients = "None",
                Instructions = "None",
                CookingTimeInMinutes = 40,
                CategoryId = categoryId
            });
        Assert.Equal(HttpStatusCode.Forbidden, nonOwnerUpdateResponse.StatusCode);

        var updateResponse = await _client.PutAsJsonAsync(
            $"/api/recipes/{recipe.Id}",
            new UpdateRecipeRequest
            {
                Title = "Updated vegetables",
                Description = "Updated description.",
                Ingredients = "Carrots, potatoes, thyme",
                Instructions = "Roast and serve.",
                CookingTimeInMinutes = 40,
                CategoryId = categoryId
            });
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var favoriteResponse = await _client.PostAsync($"/api/recipes/{recipe.Id}/favorite", null);
        var otherFavoriteResponse = await otherClient.PostAsync(
            $"/api/recipes/{recipe.Id}/favorite",
            null);
        Assert.Equal(HttpStatusCode.NoContent, favoriteResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, otherFavoriteResponse.StatusCode);
        var detailResponse = await _client.GetAsync($"/api/recipes/{recipe.Id}");
        using var detail = await JsonDocument.ParseAsync(await detailResponse.Content.ReadAsStreamAsync());
        Assert.Equal(2, detail.RootElement.GetProperty("favoriteCount").GetInt32());
        Assert.True(detail.RootElement.GetProperty("isFavorite").GetBoolean());

        var mineResponse = await _client.GetAsync("/api/recipes/mine");
        var favoritesResponse = await _client.GetAsync("/api/recipes/favorites");
        var mine = await mineResponse.Content.ReadFromJsonAsync<PagedResult<RecipeDto>>();
        var favorites = await favoritesResponse.Content.ReadFromJsonAsync<PagedResult<RecipeDto>>();
        Assert.Equal(HttpStatusCode.OK, mineResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, favoritesResponse.StatusCode);
        Assert.Contains(mine!.Items, item => item.Id == recipe.Id);
        Assert.Contains(favorites!.Items, item => item.Id == recipe.Id);

        using var cover = new MultipartFormDataContent();
        var image = new ByteArrayContent([137, 80, 78, 71, 13, 10, 26, 10]);
        image.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        cover.Add(image, "file", "cover.png");
        var uploadResponse = await _client.PostAsync($"/api/recipes/{recipe.Id}/cover", cover);
        Assert.Equal(HttpStatusCode.NoContent, uploadResponse.StatusCode);
        var coverResponse = await _client.GetAsync($"/api/recipes/{recipe.Id}/cover");
        Assert.Equal(HttpStatusCode.OK, coverResponse.StatusCode);
        Assert.Equal("image/png", coverResponse.Content.Headers.ContentType?.MediaType);

        var logoutResponse = await _client.PostAsync("/api/registrations/logout", null);
        var anonymousFavoriteResponse = await _client.PostAsync(
            $"/api/recipes/{recipe.Id}/favorite",
            null);
        var anonymousSessionResponse = await _client.GetAsync("/api/registrations/me");
        Assert.Equal(HttpStatusCode.NoContent, logoutResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousFavoriteResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, anonymousSessionResponse.StatusCode);

        var wrongPassword = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
        var invalidLoginResponse = await _client.PostAsJsonAsync(
            "/api/registrations/login",
            new SignInRequest { Login = account.Username, Password = wrongPassword });
        Assert.Equal(HttpStatusCode.Unauthorized, invalidLoginResponse.StatusCode);

        var loginResponse = await _client.PostAsJsonAsync(
            "/api/registrations/login",
            new SignInRequest { Login = account.Email, Password = password });
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        var sortedByTimeResponse = await _client.GetAsync(
            $"/api/recipes?categoryId={categoryId}&sortBy=cookingTimeInMinutes&order=asc&page=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, sortedByTimeResponse.StatusCode);
        var sortedByTime = await sortedByTimeResponse.Content.ReadFromJsonAsync<PagedResult<RecipeDto>>();
        Assert.NotNull(sortedByTime);
        Assert.Single(sortedByTime.Items);
        Assert.Equal(2, sortedByTime.Items[0].FavoriteCount);
    }

    [Fact]
    public void PerformanceSeed_OutsideDevelopment_ThrowsInvalidOperationException()
    {
        using var nonDevFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("PerformanceSeed:Enabled", "true");
        });

        Assert.Throws<InvalidOperationException>(() => nonDevFactory.CreateClient());
    }

    [Fact]
    public async Task Swagger_IsAvailableInDevelopmentWithXmlComments_AndDisabledInProduction()
    {
        using var devFactory = factory.WithWebHostBuilder(builder =>
            builder.UseEnvironment("Development"));
        using var devClient = devFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        var devSwaggerResponse = await devClient.GetAsync("/swagger/v1/swagger.json");
        Assert.Equal(HttpStatusCode.OK, devSwaggerResponse.StatusCode);
        var swaggerJson = await devSwaggerResponse.Content.ReadAsStringAsync();
        using var swaggerDoc = JsonDocument.Parse(swaggerJson);
        Assert.Equal(
            "RecipeShare API",
            swaggerDoc.RootElement.GetProperty("info").GetProperty("title").GetString());
        Assert.Equal(
            "v1",
            swaggerDoc.RootElement.GetProperty("info").GetProperty("version").GetString());
        Assert.Contains(
            "Gets a filtered and paginated list of recipes.",
            swaggerJson,
            StringComparison.Ordinal);

        using var prodFactory = factory.WithWebHostBuilder(builder =>
            builder.UseEnvironment("Production"));
        using var prodClient = prodFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        var prodSwaggerResponse = await prodClient.GetAsync("/swagger/v1/swagger.json");
        Assert.NotEqual(
            "application/json",
            prodSwaggerResponse.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task MissingRecipeAndUnknownApiRoute_ReturnProblemDetailsNotFound()
    {
        var missingRecipeResponse = await _client.GetAsync("/api/recipes/2147483647");
        Assert.Equal(HttpStatusCode.NotFound, missingRecipeResponse.StatusCode);
        Assert.Equal(
            "application/problem+json",
            missingRecipeResponse.Content.Headers.ContentType?.MediaType);
        using var problemDoc = await JsonDocument.ParseAsync(
            await missingRecipeResponse.Content.ReadAsStreamAsync());
        Assert.Equal(404, problemDoc.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(
            "Recipe 2147483647 was not found.",
            problemDoc.RootElement.GetProperty("detail").GetString());

        var unknownRouteResponse = await _client.GetAsync("/api/nonexistent-endpoint");
        Assert.Equal(HttpStatusCode.NotFound, unknownRouteResponse.StatusCode);
        Assert.Equal(
            "application/problem+json",
            unknownRouteResponse.Content.Headers.ContentType?.MediaType);
    }

    private async Task GrantAuthorAndRefreshCookieAsync(
        HttpClient client,
        int userId,
        string email,
        string password)
    {
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            await users.SetRoleAsync(userId, UserRole.Author, granted: true);
        }

        var loginResponse = await client.PostAsJsonAsync(
            "/api/registrations/login",
            new SignInRequest { Login = email, Password = password });
        loginResponse.EnsureSuccessStatusCode();
    }

    private async Task<int> SeedCategoryAsync(string name)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var category = new RecipeShare.Models.Category { Name = name };
        dbContext.Categories.Add(category);
        await dbContext.SaveChangesAsync();
        return category.Id;
    }
}