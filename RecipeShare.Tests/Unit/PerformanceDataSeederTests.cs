using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using RecipeShare.Data;
using RecipeShare.Infrastructure.Persistence;
using RecipeShare.Models;
using Xunit;

namespace RecipeShare.Tests.Unit;

public sealed class PerformanceDataSeederTests
{
    [Fact]
    public async Task SeedAsync_WithInvalidArguments_ThrowsArgumentOutOfRangeException()
    {
        var (dbContext, connection, dbPath) = await CreateDatabaseAsync();
        try
        {
            var seeder = new PerformanceDataSeeder(dbContext, NullLogger<PerformanceDataSeeder>.Instance);

            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => seeder.SeedAsync(0, 10, false));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => seeder.SeedAsync(10, 0, false));
        }
        finally
        {
            await DisposeDatabaseAsync(dbContext, connection, dbPath);
        }
    }

    [Fact]
    public async Task SeedAsync_SeedsInBatchesAndResetOnlyRemovesPerformanceData()
    {
        var (dbContext, connection, dbPath) = await CreateDatabaseAsync();
        try
        {
            var userCategory = new Category { Name = "Homemade" };
            var user = new User
            {
                Username = "chef",
                NormalizedUsername = "CHEF",
                Email = "chef@example.test",
                NormalizedEmail = "CHEF@EXAMPLE.TEST",
                PasswordHash = "hash"
            };
            dbContext.Categories.Add(userCategory);
            dbContext.Users.Add(user);
            await dbContext.SaveChangesAsync();

            var userRecipe = new Recipe
            {
                Title = "User borscht",
                Description = "Traditional recipe",
                Ingredients = "Beetroot, cabbage",
                Instructions = "Cook slowly",
                CookingTimeInMinutes = 90,
                CategoryId = userCategory.Id,
                AuthorId = user.Id
            };
            dbContext.Recipes.Add(userRecipe);
            await dbContext.SaveChangesAsync();
            dbContext.ChangeTracker.Clear();

            var seeder = new PerformanceDataSeeder(dbContext, NullLogger<PerformanceDataSeeder>.Instance);
            await seeder.SeedAsync(recipeCount: 25, batchSize: 10, reset: false);

            Assert.Equal(26, await dbContext.Recipes.CountAsync());
            Assert.Equal(11, await dbContext.Categories.CountAsync());

            // Calling again without reset keeps existing data untouched.
            await seeder.SeedAsync(recipeCount: 5, batchSize: 5, reset: false);
            Assert.Equal(26, await dbContext.Recipes.CountAsync());

            // Calling with reset=true replaces only performance data and preserves user data.
            await seeder.SeedAsync(recipeCount: 7, batchSize: 3, reset: true);
            Assert.Equal(8, await dbContext.Recipes.CountAsync());
            Assert.Equal(11, await dbContext.Categories.CountAsync());
            Assert.True(await dbContext.Recipes.AnyAsync(r => r.Title == "User borscht"));
            Assert.True(await dbContext.Categories.AnyAsync(c => c.Name == "Homemade"));
        }
        finally
        {
            await DisposeDatabaseAsync(dbContext, connection, dbPath);
        }
    }

    private static async Task<(AppDbContext DbContext, SqliteConnection Connection, string DbPath)> CreateDatabaseAsync()
    {
        var dbPath = Path.Combine(
            Path.GetTempPath(),
            $"RecipeShare.SeederTests.{Guid.NewGuid():N}.db");
        var connection = new SqliteConnection($"Data Source={dbPath};Pooling=False");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        var dbContext = new AppDbContext(options);
        await dbContext.Database.MigrateAsync();
        return (dbContext, connection, dbPath);
    }

    private static async Task DisposeDatabaseAsync(
        AppDbContext dbContext,
        SqliteConnection connection,
        string dbPath)
    {
        await dbContext.DisposeAsync();
        await connection.DisposeAsync();
        if (File.Exists(dbPath))
        {
            File.Delete(dbPath);
        }
    }
}
