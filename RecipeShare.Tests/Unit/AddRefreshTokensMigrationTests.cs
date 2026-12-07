using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RecipeShare.Data;
using Xunit;

namespace RecipeShare.Tests.Unit;

public sealed class AddRefreshTokensMigrationTests
{
    [Fact]
    public async Task Migration_CreatesAndRevertsRefreshTokensTableWithoutLosingUsers()
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"RecipeShare.RefreshTokensMigration.{Guid.NewGuid():N}.db");

        try
        {
            await using var connection = new SqliteConnection(
                $"Data Source={databasePath};Pooling=False");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(connection)
                .Options;

            await using var dbContext = new AppDbContext(options);
            await dbContext.Database.MigrateAsync("20261203124826_AddUserRolesAndDisplayName");

            Assert.Equal(1, await dbContext.Users.CountAsync());

            await dbContext.Database.MigrateAsync();

            var columns = await GetColumnsAsync(connection, "RefreshTokens");
            Assert.Equal(
                ["Id", "TokenHash", "UserId", "ExpiresAt", "IsRevoked", "CreatedAt"],
                columns);

            var indexes = await GetIndexesAsync(connection, "RefreshTokens");
            Assert.Contains("IX_RefreshTokens_TokenHash", indexes);
            Assert.Contains("IX_RefreshTokens_UserId", indexes);
            Assert.Equal(1, await dbContext.Users.CountAsync());

            await dbContext.Database.MigrateAsync("20261203124826_AddUserRolesAndDisplayName");
            Assert.Empty(await GetColumnsAsync(connection, "RefreshTokens"));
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

    private static async Task<HashSet<string>> GetIndexesAsync(
        SqliteConnection connection,
        string tableName)
    {
        var indexes = new HashSet<string>(StringComparer.Ordinal);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT name FROM sqlite_master WHERE type = 'index' AND tbl_name = '{tableName}';";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            indexes.Add(reader.GetString(0));
        }

        return indexes;
    }
}
