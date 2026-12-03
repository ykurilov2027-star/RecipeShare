using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RecipeShare.Application.Interfaces;
using RecipeShare.Data;
using Xunit;

namespace RecipeShare.Tests.Integration;

public sealed class SqliteApiTestFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"RecipeShare.ApiTests.{Guid.NewGuid():N}.db");
    private readonly string _uploadPath = Path.Combine(
        Path.GetTempPath(),
        "RecipeShare.ApiTests",
        Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_databasePath};Pooling=False");
        builder.UseSetting("FileStorage:UploadPath", _uploadPath);
        builder.UseSetting("FileStorage:MaxFileSizeMb", "5");
        builder.UseSetting("Geoapify:ApiKey", "integration-test-key");
        builder.UseSetting("Jwt:Issuer", "recipeshare");
        builder.UseSetting("Jwt:ExpiryMinutes", "15");
        builder.UseSetting("Jwt:Secret", "test-only-signing-secret-with-at-least-64-bytes-for-hs256-and-hs512-tests");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IRegistrationConfirmationSender>();
            services.AddSingleton<IRegistrationConfirmationSender, ImmediateRegistrationConfirmationSender>();
            services.RemoveAll<IGeocodingService>();
            services.AddSingleton<IGeocodingService, TestGeocodingService>();
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<AppDbContext>();
            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlite($"Data Source={_databasePath};Pooling=False"));
        });
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task ResetDatabaseAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await dbContext.Database.EnsureDeletedAsync();
        await dbContext.Database.MigrateAsync();
    }

    Task IAsyncLifetime.DisposeAsync()
    {
        Dispose();
        if (File.Exists(_databasePath))
        {
            File.Delete(_databasePath);
        }

        if (Directory.Exists(_uploadPath))
        {
            Directory.Delete(_uploadPath, recursive: true);
        }

        return Task.CompletedTask;
    }
}