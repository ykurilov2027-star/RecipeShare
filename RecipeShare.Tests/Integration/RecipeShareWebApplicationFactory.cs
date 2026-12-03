using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RecipeShare.Application.Interfaces;
using RecipeShare.Data;
using Testcontainers.PostgreSql;
using Xunit;

namespace RecipeShare.Tests.Integration;

public sealed class RecipeShareWebApplicationFactory
    : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres =
        new PostgreSqlBuilder("postgres:16-alpine").Build();
    private readonly string _uploadPath =
        Path.Combine(Path.GetTempPath(), "RecipeShare.Tests", Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:DefaultConnection", _postgres.GetConnectionString());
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
                options.UseNpgsql(_postgres.GetConnectionString()));
        });
    }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        await using var scope = Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await dbContext.Database.MigrateAsync();
    }

    public async Task ResetDatabaseAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await dbContext.Database.ExecuteSqlRawAsync(
            """TRUNCATE TABLE "UserFavoriteRecipes", "Recipes", "Categories", "Users" RESTART IDENTITY CASCADE""",
            cancellationToken);
    }

    Task IAsyncLifetime.DisposeAsync() => DisposeResourcesAsync();

    private async Task DisposeResourcesAsync()
    {
        Dispose();
        await _postgres.DisposeAsync();
        if (Directory.Exists(_uploadPath))
        {
            Directory.Delete(_uploadPath, recursive: true);
        }
    }
}
