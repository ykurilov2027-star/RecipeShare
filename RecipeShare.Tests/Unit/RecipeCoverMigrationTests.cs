using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RecipeShare.Data;
using Xunit;

namespace RecipeShare.Tests.Unit;

public sealed class RecipeCoverMigrationTests
{
    [Fact]
    public async Task Migration_AddsNullableCoverPath()
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"RecipeShare.Migrations.{Guid.NewGuid():N}.db");
        try
        {
            await using var connection = new SqliteConnection(
                $"Data Source={databasePath};Pooling=False");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(connection)
                .Options;

            await using var dbContext = new AppDbContext(options);
            await dbContext.Database.MigrateAsync("20261102135649_AddRecipeCoverImage");
            await dbContext.Database.ExecuteSqlRawAsync(
                """INSERT INTO "Categories" ("Name") VALUES ('Legacy category')""");
            await dbContext.Database.ExecuteSqlRawAsync(
                """INSERT INTO "Recipes" ("Title", "Description", "Ingredients", "Instructions", "CookingTimeInMinutes", "CategoryId") VALUES ('Legacy recipe', 'Description', 'Ingredients', 'Instructions', 30, 1)""");
            await dbContext.Database.MigrateAsync();

            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA table_info('Recipes')";
            await using var reader = await command.ExecuteReaderAsync();
            var coverColumnFound = false;
            while (await reader.ReadAsync())
            {
                if (reader.GetString(1) == "CoverImagePath")
                {
                    coverColumnFound = true;
                    Assert.Equal(0, reader.GetInt32(3));
                    Assert.Equal("TEXT", reader.GetString(2));
                }
            }

            Assert.True(coverColumnFound);
            Assert.Equal(
                1,
                await dbContext.Database.SqlQueryRaw<int>(
                    "SELECT \"AuthorId\" AS \"Value\" FROM \"Recipes\"").SingleAsync());
            Assert.Equal(
                "RecipeShare",
                await dbContext.Database.SqlQueryRaw<string>(
                    "SELECT \"Username\" AS \"Value\" FROM \"Users\"").SingleAsync());
        }
        finally
        {
            if (File.Exists(databasePath))
            {
                File.Delete(databasePath);
            }
        }
    }
}
