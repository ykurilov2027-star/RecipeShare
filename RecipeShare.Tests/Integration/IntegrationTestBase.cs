using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;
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
        Client = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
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
        var author = await SignInTestUserAsync();
        await using var scope = Factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var recipe = new Recipe
        {
            Title = title,
            Description = "A recipe for integration tests.",
            Ingredients = "Flour, water",
            Instructions = "Mix and bake.",
            CookingTimeInMinutes = 30,
            CategoryId = categoryId,
            AuthorId = author.Id
        };
        dbContext.Recipes.Add(recipe);
        await dbContext.SaveChangesAsync();
        return recipe.Id;
    }

    protected async Task<UserDto> SignInTestUserAsync()
    {
        var currentResponse = await Client.GetAsync("/api/registrations/me");
        if (currentResponse.StatusCode == HttpStatusCode.OK)
        {
            return (await currentResponse.Content.ReadFromJsonAsync<UserDto>())!;
        }

        var suffix = Guid.NewGuid().ToString("N");
        var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
        var registrationResponse = await Client.PostAsJsonAsync(
            "/api/registrations",
            new RegisterUserRequest
            {
                Username = $"integration-{suffix[..12]}",
                Email = $"integration-{suffix}@example.test",
                Password = password
            });
        registrationResponse.EnsureSuccessStatusCode();
        var registration = (await registrationResponse.Content
            .ReadFromJsonAsync<CreateRegistrationResponse>())!;

        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            await users.SetRoleAsync(registration.Registration.Id, UserRole.Author, granted: true);
        }

        var loginResponse = await Client.PostAsJsonAsync(
            "/api/registrations/login",
            new SignInRequest
            {
                Login = registration.Registration.Email,
                Password = password
            });
        loginResponse.EnsureSuccessStatusCode();

        return new UserDto(
            registration.Registration.Id,
            registration.Registration.Username,
            registration.Registration.Email);
    }

    protected async Task<int> CountRecipesAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await dbContext.Recipes.CountAsync();
    }

}
