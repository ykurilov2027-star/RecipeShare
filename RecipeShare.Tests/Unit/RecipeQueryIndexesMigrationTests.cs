using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RecipeShare.Data;
using Xunit;

namespace RecipeShare.Tests.Unit;

public sealed class RecipeQueryIndexesMigrationTests
{
    [Fact]
    public async Task Migration_CreatesAndRevertsCompositeIndexesWithoutDataLoss()
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"RecipeShare.IndexMigration.{Guid.NewGuid():N}.db");

        try
        {
            await using var connection = new SqliteConnection(
                $"Data Source={databasePath};Pooling=False");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(connection)
                .Options;

            await using var dbContext = new AppDbContext(options);
            await dbContext.Database.MigrateAsync("20261109194944_AddRecipeCoordinates");

            await dbContext.Database.ExecuteSqlRawAsync(
                """INSERT INTO "Categories" ("Name") VALUES ('Dinner')""");
            await dbContext.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO "Recipes" ("Title", "Description", "Ingredients", "Instructions", "CookingTimeInMinutes", "CategoryId", "AuthorId")
                VALUES ('Soup', 'Warm soup', 'Water, carrots', 'Boil', 25, 1, 1)
                """);

            await dbContext.Database.MigrateAsync();

            var indexesAfterUp = await GetRecipeIndexesAsync(connection);
            Assert.DoesNotContain("IX_Recipes_CategoryId", indexesAfterUp);
            Assert.Contains("IX_Recipes_CategoryId_Title_Id", indexesAfterUp);
            Assert.Contains("IX_Recipes_CategoryId_CookingTimeInMinutes_Id", indexesAfterUp);
            Assert.Contains("IX_Recipes_Title_Id", indexesAfterUp);
            Assert.Contains("IX_Recipes_CookingTimeInMinutes_Id", indexesAfterUp);

            await dbContext.Database.ExecuteSqlRawAsync("""ANALYZE "Recipes";""");

            AssertUsesIndexWithoutTempSort(
                await GetExplainPlanAsync(
                    connection,
                    """
                    SELECT "Id", "Title" FROM "Recipes"
                    WHERE "CategoryId" = 1
                    ORDER BY "Title", "Id"
                    LIMIT 20
                    """),
                "IX_Recipes_CategoryId_Title_Id");

            AssertUsesIndexWithoutTempSort(
                await GetExplainPlanAsync(
                    connection,
                    """
                    SELECT "Id", "CookingTimeInMinutes" FROM "Recipes"
                    WHERE "CategoryId" = 1
                    ORDER BY "CookingTimeInMinutes", "Id"
                    LIMIT 20
                    """),
                "IX_Recipes_CategoryId_CookingTimeInMinutes_Id");

            AssertUsesIndexWithoutTempSort(
                await GetExplainPlanAsync(
                    connection,
                    """
                    SELECT "Id", "Title" FROM "Recipes"
                    ORDER BY "Title", "Id"
                    LIMIT 20
                    """),
                "IX_Recipes_Title_Id");

            AssertUsesIndexWithoutTempSort(
                await GetExplainPlanAsync(
                    connection,
                    """
                    SELECT "Id", "CookingTimeInMinutes" FROM "Recipes"
                    ORDER BY "CookingTimeInMinutes", "Id"
                    LIMIT 20
                    """),
                "IX_Recipes_CookingTimeInMinutes_Id");

            await dbContext.Database.MigrateAsync("20261109194944_AddRecipeCoordinates");

            var indexesAfterDown = await GetRecipeIndexesAsync(connection);
            Assert.Contains("IX_Recipes_CategoryId", indexesAfterDown);
            Assert.DoesNotContain("IX_Recipes_CategoryId_Title_Id", indexesAfterDown);
            Assert.DoesNotContain("IX_Recipes_CategoryId_CookingTimeInMinutes_Id", indexesAfterDown);
            Assert.DoesNotContain("IX_Recipes_Title_Id", indexesAfterDown);
            Assert.DoesNotContain("IX_Recipes_CookingTimeInMinutes_Id", indexesAfterDown);

            Assert.Equal(1, await dbContext.Recipes.CountAsync());
        }
        finally
        {
            if (File.Exists(databasePath))
            {
                File.Delete(databasePath);
            }
        }
    }

    private static async Task<HashSet<string>> GetRecipeIndexesAsync(SqliteConnection connection)
    {
        var indexes = new HashSet<string>(StringComparer.Ordinal);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'index' AND tbl_name = 'Recipes';";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            indexes.Add(reader.GetString(0));
        }

        return indexes;
    }

    private static async Task<List<string>> GetExplainPlanAsync(
        SqliteConnection connection,
        string sql)
    {
        var details = new List<string>();
        await using var command = connection.CreateCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + sql;
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            details.Add(reader.GetString(3));
        }

        return details;
    }

    private static void AssertUsesIndexWithoutTempSort(
        IReadOnlyList<string> planSteps,
        string expectedIndexName)
    {
        Assert.Contains(planSteps, step => step.Contains(expectedIndexName, StringComparison.Ordinal));
        Assert.DoesNotContain(planSteps, step => step.Contains("USE TEMP B-TREE FOR ORDER BY", StringComparison.Ordinal));
    }
}
