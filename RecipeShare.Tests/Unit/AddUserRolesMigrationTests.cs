using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RecipeShare.Data;
using Xunit;

namespace RecipeShare.Tests.Unit;

public sealed class AddUserRolesMigrationTests
{
    [Fact]
    public async Task Migration_CreatesUserRolesAndDisplayNameWithoutLosingExistingUsers()
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"RecipeShare.UserRolesMigration.{Guid.NewGuid():N}.db");

        try
        {
            await using var connection = new SqliteConnection(
                $"Data Source={databasePath};Pooling=False");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(connection)
                .Options;

            await using var dbContext = new AppDbContext(options);
            await dbContext.Database.MigrateAsync("20261201161226_AddRecipeQueryIndexes");

            Assert.Equal(1, await dbContext.Users.CountAsync());

            await dbContext.Database.MigrateAsync();

            var userColumns = await GetColumnsAsync(connection, "Users");
            Assert.Contains("DisplayName", userColumns);
            Assert.Contains("CreatedAt", userColumns);

            var userRolesColumns = await GetColumnsAsync(connection, "UserRoles");
            Assert.Equal(["UserId", "Role"], userRolesColumns);
            Assert.Equal(1, await dbContext.Users.CountAsync());
        }
        finally
        {
            if (File.Exists(databasePath))
            {
                File.Delete(databasePath);
            }
        }
    }

    private static async Task<List<string>> GetColumnsAsync(
        SqliteConnection connection,
        string tableName)
    {
        var columns = new List<string>();
        await using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info('{tableName}');";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            columns.Add(reader.GetString(1));
        }

        return columns;
    }
}
